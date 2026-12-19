using DeepPace.Application.Features.Admin.Categories.DTOs;

using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Common;
using DeepPace.Application.Features.Insights.DTOs;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Enums;

namespace DeepPace.Application.Features.Insights.GetInsightsMeta;

public class GetInsightsMetaHandler : IUseCase<GetInsightsMetaRequest, GetInsightsMetaResponse>
{
    public const string PublicMetaCacheKey = "meta:public";
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private readonly IDeepPaceDbContext _dbContext;
    private readonly IHotPathCache? _cache;

    private static readonly Regex NoisePrefixRegex = new(
        @"^(chương\s+\d+[:\-\s]*|chapter\s+\d+[:\-\s]*|tóm\s+tắt\s+chương[:\-\s]*|\(section\s+\d+\)[:\-\s]*|qui\s+luật\s+số\s+\d+[:\-\s]*)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string CleanTopicTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        var cleaned = NoisePrefixRegex.Replace(title.Trim(), string.Empty).Trim();
        cleaned = Regex.Replace(cleaned, @"\s*\(section\s+\d+\)\s*$", string.Empty, RegexOptions.IgnoreCase).Trim();
        return cleaned.Length >= 3 ? cleaned : string.Empty;
    }

    public GetInsightsMetaHandler(IDeepPaceDbContext dbContext, IHotPathCache? cache = null)
    {
        _dbContext = dbContext;
        _cache = cache;
    }

    public async Task<Result<GetInsightsMetaResponse>> ExecuteAsync(
        GetInsightsMetaRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.UserId == Guid.Empty)
            return Error.Custom("Unauthorized", "An authenticated user is required.");

        List<InsightCategoryMetaDto> categoryMeta;
        if (_cache != null && _cache.TryGetValue<List<InsightCategoryMetaDto>>(PublicMetaCacheKey, out var cachedMeta, HotPathCacheGroups.InsightsPublic) && cachedMeta != null)
        {
            categoryMeta = cachedMeta;
        }
        else
        {
            var catalog = await _dbContext.DocumentCategories
                .AsNoTracking()
                .Where(c => !c.IsDeleted)
                .OrderBy(c => c.SortOrder)
                .ThenBy(c => c.Slug)
                .Select(c => new CategoryDescriptorDto(
                    c.Id,
                    c.Slug,
                    c.NameEn,
                    c.NameVi,
                    c.SortOrder,
                    c.IsActive,
                    c.ConcurrencyVersion))
                .ToListAsync(cancellationToken);

            var insightCounts = await _dbContext.TechInsights
                .AsNoTracking()
                .Where(i => i.IsPublished && !i.IsDeleted)
                .GroupBy(i => i.CategoryId)
                .Select(g => new { CategoryId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.CategoryId, g => g.Count, cancellationToken);

            categoryMeta = catalog
                .Select(c => new InsightCategoryMetaDto(c.Id, c, insightCounts.GetValueOrDefault(c.Id)))
                .ToList();

            _cache?.Set(
                PublicMetaCacheKey,
                categoryMeta,
                CacheTtl,
                size: Math.Max(1, categoryMeta.Count),
                group: HotPathCacheGroups.InsightsPublic);
        }

        // Per-user library topics are never cached globally to guarantee strict isolation.
        var books = await _dbContext.DocumentBooks
            .AsNoTracking()
            .Where(b => !b.IsDeleted && b.CreatedByUserId == request.UserId && b.Status == ProcessingStatus.Ready)
            .OrderBy(b => b.Title)
            .ThenBy(b => b.Id)
            .Select(b => new { b.Id, b.CategoryId, b.Title })
            .ToListAsync(cancellationToken);

        var bookIds = books.Select(b => b.Id).ToList();
        var chapters = bookIds.Count > 0
            ? await _dbContext.DocumentChunks
                .AsNoTracking()
                .Where(c => !c.IsDeleted && bookIds.Contains(c.DocumentBookId))
                .OrderBy(c => c.DocumentBookId)
                .ThenBy(c => c.ChunkOrder)
                .Select(c => new { c.DocumentBook.CategoryId, Title = c.ChapterTitle })
                .ToListAsync(cancellationToken)
            : [];

        var topics = books.Select(b => (b.CategoryId, b.Title))
            .Concat(chapters.Select(c => (c.CategoryId, c.Title)))
            .GroupBy(t => t.CategoryId)
            .ToDictionary(g => g.Key, g => g.Select(t => CleanTopicTitle(t.Title))
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(8)
                .ToList());

        return new GetInsightsMetaResponse(
            categoryMeta,
            categoryMeta.ToDictionary(c => c.CategoryId, c => topics.GetValueOrDefault(c.CategoryId, [])));
    }
}
