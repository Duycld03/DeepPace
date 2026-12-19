using DeepPace.Domain.Entities;

using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Common;
using DeepPace.Application.Features.Review.DTOs;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Enums;

namespace DeepPace.Application.Features.Review.GetReviewCards;

public record GetReviewCardsRequest(
    Guid UserId,
    string? Search = null,
    CardStatus? Status = null,
    CardSourceType? SourceType = null,
    int Page = 1,
    int PageSize = 20);

public class DeckStatisticsDto
{
    public int TotalCards { get; set; }
    public int LearningCount { get; set; }
    public int ReviewingCount { get; set; }
    public int MasteredCount { get; set; }

    // Compatibility aliases for frontend serialization
    public int LearningCards => LearningCount;
    public int ReviewingCards => ReviewingCount;
    public int MasteredCards => MasteredCount;

    public DeckStatisticsDto() { }

    public DeckStatisticsDto(int totalCards, int learningCount, int reviewingCount, int masteredCount)
    {
        TotalCards = totalCards;
        LearningCount = learningCount;
        ReviewingCount = reviewingCount;
        MasteredCount = masteredCount;
    }
}

public class GetReviewCardsResponse
{
    public List<ReviewCardDto> Cards { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling((double)TotalCount / (PageSize > 0 ? PageSize : 20));
    public DeckStatisticsDto Statistics { get; set; } = new();

    public GetReviewCardsResponse() { }

    public GetReviewCardsResponse(
        List<ReviewCardDto> cards,
        int totalCount,
        int page,
        int pageSize,
        DeckStatisticsDto statistics)
    {
        Cards = cards;
        TotalCount = totalCount;
        Page = page;
        PageSize = pageSize;
        Statistics = statistics;
    }
}

public class GetReviewCardsHandler : IUseCase<GetReviewCardsRequest, GetReviewCardsResponse>
{
    private readonly IDeepPaceDbContext _dbContext;

    public GetReviewCardsHandler(IDeepPaceDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<GetReviewCardsResponse>> ExecuteAsync(
        GetReviewCardsRequest request,
        CancellationToken cancellationToken = default)
    {
        var activeCardsQuery = _dbContext.SpacedRepetitionCards
            .Where(c => c.UserId == request.UserId && !c.IsDeleted);

        // Compute deck statistics in a single grouped query (instead of 4 separate COUNT round-trips)
        var statusCounts = await activeCardsQuery
            .AsNoTracking()
            .GroupBy(c => c.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var learningCount = statusCounts.FirstOrDefault(x => x.Status == CardStatus.Learning)?.Count ?? 0;
        var reviewingCount = statusCounts.FirstOrDefault(x => x.Status == CardStatus.Reviewing)?.Count ?? 0;
        var masteredCount = statusCounts.FirstOrDefault(x => x.Status == CardStatus.Mastered)?.Count ?? 0;
        var totalCards = statusCounts.Sum(x => x.Count);

        var statistics = new DeckStatisticsDto(totalCards, learningCount, reviewingCount, masteredCount);

        // Apply filters
        var query = activeCardsQuery
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(c =>
                (c.FrontMarkdown != null && c.FrontMarkdown.ToLower().Contains(search)) ||
                (c.BackMarkdown != null && c.BackMarkdown.ToLower().Contains(search)));
        }

        if (request.Status.HasValue)
        {
            query = query.Where(c => c.Status == request.Status.Value);
        }

        if (request.SourceType.HasValue)
        {
            query = query.Where(c => c.SourceType == request.SourceType.Value);
        }

        var filteredCount = await query.CountAsync(cancellationToken);

        var page = request.Page > 0 ? request.Page : 1;
        var pageSize = request.PageSize > 0 ? request.PageSize : 20;

        var cards = await query
            .OrderBy(c => c.NextReviewDate)
            .ThenByDescending(c => c.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToProjectedReviewCardDtosAsync(cancellationToken);

        return new GetReviewCardsResponse(cards, filteredCount, page, pageSize, statistics);
    }
}
