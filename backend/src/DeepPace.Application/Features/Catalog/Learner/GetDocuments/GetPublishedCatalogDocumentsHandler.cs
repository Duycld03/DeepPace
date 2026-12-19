using DeepPace.Domain.Entities;

using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Common;
using DeepPace.Application.Features.Catalog.DTOs;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Enums;

namespace DeepPace.Application.Features.Catalog.Learner.GetDocuments;

public record GetPublishedCatalogDocumentsRequest(
    string? Search = null,
    Guid? CategoryId = null,
    string? Language = null,
    SourceType? SourceType = null,
    int Page = 1,
    int PageSize = 12,
    Guid? UserId = null);

public record GetPublishedCatalogDocumentsResponse(
    IReadOnlyList<LearnerCatalogDocumentDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

public class GetPublishedCatalogDocumentsHandler : IUseCase<GetPublishedCatalogDocumentsRequest, GetPublishedCatalogDocumentsResponse>
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private readonly IDeepPaceDbContext _dbContext;
    private readonly IHotPathCache? _cache;

    public GetPublishedCatalogDocumentsHandler(IDeepPaceDbContext dbContext, IHotPathCache? cache = null)
    {
        _dbContext = dbContext;
        _cache = cache;
    }

    public async Task<Result<GetPublishedCatalogDocumentsResponse>> ExecuteAsync(
        GetPublishedCatalogDocumentsRequest request,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var isCacheable = _cache != null && string.IsNullOrWhiteSpace(request.Search);
        var cacheKey = $"p={page}|ps={pageSize}|cat={request.CategoryId}|lang={request.Language}|src={request.SourceType}";

        CachedCatalogPage? pageData = null;
        if (isCacheable && _cache!.TryGetValue<CachedCatalogPage>(cacheKey, out var cachedPage, HotPathCacheGroups.CatalogPublished) && cachedPage != null)
        {
            pageData = cachedPage;
        }
        else
        {
            var query = _dbContext.CatalogDocuments
                .AsNoTracking()
                .Include(d => d.Category)
                .Where(d => d.Visibility == CatalogVisibility.Published && !d.IsDeleted);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var trimmed = request.Search.Trim();
                var isNpgsql = (_dbContext as DbContext)?.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
                if (isNpgsql)
                {
                    var pattern = $"%{EscapeLikePattern(trimmed)}%";
                    query = query.Where(d => EF.Functions.ILike(d.Title, pattern) || EF.Functions.ILike(d.Description, pattern));
                }
                else
                {
                    var search = trimmed.ToLower();
                    query = query.Where(d => d.Title.ToLower().Contains(search) || d.Description.ToLower().Contains(search));
                }
            }

            if (request.CategoryId.HasValue)
            {
                query = query.Where(d => d.CategoryId == request.CategoryId.Value);
            }

            if (!string.IsNullOrWhiteSpace(request.Language))
            {
                query = query.Where(d => d.Language == request.Language);
            }

            if (request.SourceType.HasValue)
            {
                query = query.Where(d => d.SourceType == request.SourceType.Value);
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var docs = await query
                .OrderByDescending(d => d.PublishedAt)
                .ThenBy(d => d.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            pageData = new CachedCatalogPage(
                docs.Select(d => d.ToLearnerDto(null)).ToList(),
                totalCount);

            if (isCacheable)
            {
                _cache!.Set(cacheKey, pageData, CacheTtl, size: Math.Max(1, pageData.Items.Count), group: HotPathCacheGroups.CatalogPublished);
            }
        }

        // Overlay per-user ExistingBookId without leaking adoption state across users.
        Dictionary<Guid, Guid> existingAdoptions = new();
        if (request.UserId.HasValue && pageData.Items.Count > 0)
        {
            var docIds = pageData.Items.Select(d => d.Id).ToList();
            var adoptedBooks = await _dbContext.DocumentBooks
                .AsNoTracking()
                .Where(b => b.CreatedByUserId == request.UserId.Value
                    && b.SourceCatalogDocumentId.HasValue
                    && docIds.Contains(b.SourceCatalogDocumentId.Value)
                    && !b.IsDeleted)
                .Select(b => new { CatalogId = b.SourceCatalogDocumentId!.Value, BookId = b.Id })
                .ToListAsync(cancellationToken);

            existingAdoptions = adoptedBooks.ToDictionary(a => a.CatalogId, a => a.BookId);
        }

        var dtos = pageData.Items
            .Select(d => existingAdoptions.TryGetValue(d.Id, out var bId) ? d with { ExistingBookId = bId } : d)
            .ToList();

        return new GetPublishedCatalogDocumentsResponse(
            Items: dtos,
            TotalCount: pageData.TotalCount,
            Page: page,
            PageSize: pageSize);
    }

    private static string EscapeLikePattern(string input) =>
        input.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private sealed record CachedCatalogPage(
        IReadOnlyList<LearnerCatalogDocumentDto> Items,
        int TotalCount);
}
