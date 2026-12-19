using DeepPace.Application.Features.Admin.Categories.DTOs;

using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Common;
using DeepPace.Application.Features.Insights.DTOs;
using DeepPace.Application.Interfaces;

namespace DeepPace.Application.Features.Insights.GetInsightsFeed;

public class GetInsightsFeedHandler : IUseCase<GetInsightsFeedRequest, GetInsightsFeedResponse>
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private readonly IDeepPaceDbContext _dbContext;
    private readonly IHotPathCache? _cache;

    public GetInsightsFeedHandler(IDeepPaceDbContext dbContext, IHotPathCache? cache = null)
    {
        _dbContext = dbContext;
        _cache = cache;
    }

    public async Task<Result<GetInsightsFeedResponse>> ExecuteAsync(
        GetInsightsFeedRequest request,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = request.CategoryId.HasValue ? $"cat={request.CategoryId.Value:N}" : "cat=all";
        IReadOnlyList<TechInsightDto>? baseInsights = null;

        if (_cache != null && _cache.TryGetValue<IReadOnlyList<TechInsightDto>>(cacheKey, out var cached, HotPathCacheGroups.InsightsPublic) && cached != null)
        {
            baseInsights = cached;
        }
        else
        {
            var query = _dbContext.TechInsights
                .AsNoTracking()
                .Include(i => i.Category)
                .Where(i => i.IsPublished && !i.IsDeleted);

            if (request.CategoryId.HasValue)
            {
                query = query.Where(i => i.CategoryId == request.CategoryId.Value);
            }

            var rawInsights = await query.ToListAsync(cancellationToken);
            baseInsights = rawInsights
                .OrderByDescending(i => i.CreatedAt)
                .Select(i => new TechInsightDto(
                    i.Id,
                    i.Slug,
                    i.Title,
                    i.CategoryId,
                    i.Category!.ToDescriptor(),
                    i.Tags,
                    i.SummaryMarkdown,
                    i.ProblemSnippet,
                    i.SolutionSnippet,
                    i.UnderTheHoodMarkdown,
                    i.BenchmarkStats,
                    i.SourceUrl,
                    i.BookmarksCount,
                    false
                ))
                .ToList();

            _cache?.Set(
                cacheKey,
                baseInsights,
                CacheTtl,
                size: Math.Max(1, baseInsights.Count),
                group: HotPathCacheGroups.InsightsPublic);
        }

        IEnumerable<TechInsightDto> insights = baseInsights;

        // Tag filtering in memory since Tags is serialized JSON list
        if (!string.IsNullOrWhiteSpace(request.Tag))
        {
            var normalizedTag = request.Tag.Trim().ToLowerInvariant();
            insights = insights.Where(i => i.Tags.Any(t => t.ToLowerInvariant().Contains(normalizedTag)));
        }

        // Fetch User's bookmarked insight IDs if authenticated (never shared across users)
        HashSet<Guid> bookmarkedSet = new();
        if (request.UserId.HasValue)
        {
            var bookmarkedIds = await _dbContext.UserInsightBookmarks
                .AsNoTracking()
                .Where(b => b.UserId == request.UserId.Value)
                .Select(b => b.InsightId)
                .ToListAsync(cancellationToken);
            bookmarkedSet = bookmarkedIds.ToHashSet();
        }

        if (request.OnlyBookmarked)
        {
            insights = insights.Where(i => bookmarkedSet.Contains(i.Id));
        }

        var filteredList = insights.ToList();
        var totalCount = filteredList.Count;

        if (request.Randomize && !request.OnlyBookmarked)
        {
            var rng = new Random();
            filteredList = filteredList.OrderBy(_ => rng.Next()).ToList();
        }

        int pageSize = request.PageSize > 0 ? Math.Min(request.PageSize, 50) : 10;
        int page = Math.Max(request.Page, 1);
        var pagedItems = filteredList
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(i => bookmarkedSet.Contains(i.Id) ? i with { IsBookmarkedByUser = true } : i)
            .ToList();

        var response = new GetInsightsFeedResponse(
            pagedItems,
            totalCount,
            page,
            pageSize,
            (page * pageSize) < totalCount
        );

        return response;
    }
}
