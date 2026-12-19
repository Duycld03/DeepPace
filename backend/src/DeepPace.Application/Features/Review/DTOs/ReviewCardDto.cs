using DeepPace.Application.Features.Admin.Categories.DTOs;
using Microsoft.EntityFrameworkCore;
using DeepPace.Domain.Entities;

using DeepPace.Domain.Enums;

namespace DeepPace.Application.Features.Review.DTOs;

public class ReviewCardDto
{
    public Guid Id { get; set; }
    public CardSourceType SourceType { get; set; } = CardSourceType.DocumentChunk;
    public string? FrontMarkdown { get; set; }
    public string? BackMarkdown { get; set; }
    public Guid? SourceHighlightId { get; set; }
    public Guid? SourceQuizQuestionId { get; set; }
    public Guid? SourceDocumentChunkId { get; set; }
    public string TopicTitle { get; set; } = string.Empty;
    public CategoryDescriptorDto? Category { get; set; }
    public Guid? CategoryId { get; set; }
    public Difficulty? Difficulty { get; set; }
    public string TopicSummary { get; set; } = string.Empty;
    public string TopicDeepDiveMarkdown { get; set; } = string.Empty;
    public int RepetitionCount { get; set; }
    public decimal EaseFactor { get; set; }
    public int IntervalDays { get; set; }
    public DateOnly NextReviewDate { get; set; }
    public CardStatus Status { get; set; }

    public static ReviewCardDto FromEntity(Domain.Entities.SpacedRepetitionCard card)
    {
        var question = card.SourceQuizQuestion is { IsDeleted: false } sourceQuestion
            && (!sourceQuestion.CreatedByUserId.HasValue || sourceQuestion.CreatedByUserId == card.UserId)
                ? sourceQuestion : null;
        var chunk = IsOwnedSurvivingChunk(card.SourceDocumentChunk, card.UserId)
            ? card.SourceDocumentChunk
            : card.SourceHighlight is { IsDeleted: false } highlight && highlight.UserId == card.UserId
                && IsOwnedSurvivingChunk(highlight.DocumentChunk, card.UserId)
                    ? highlight.DocumentChunk : null;
        var categoryId = question?.CategoryId ?? chunk?.DocumentBook?.CategoryId;
        var category = question != null ? question.Category : chunk?.DocumentBook?.Category;
        return new ReviewCardDto
        {
            Id = card.Id,
            SourceType = card.SourceType,
            SourceHighlightId = card.SourceHighlightId,
            SourceQuizQuestionId = card.SourceQuizQuestionId,
            SourceDocumentChunkId = card.SourceDocumentChunkId,
            FrontMarkdown = card.FrontMarkdown ?? string.Empty,
            BackMarkdown = card.BackMarkdown ?? string.Empty,
            TopicTitle = question?.Topic ?? chunk?.ChapterTitle ?? card.FrontMarkdown ?? string.Empty,
            Category = category?.ToDescriptor(),
            CategoryId = categoryId,
            Difficulty = question == null ? null : question.Level switch
            {
                QuizLevel.Mastery => Domain.Enums.Difficulty.Lead,
                QuizLevel.Advanced => Domain.Enums.Difficulty.Senior,
                _ => Domain.Enums.Difficulty.Intermediate
            },
            TopicSummary = card.BackMarkdown ?? string.Empty,
            TopicDeepDiveMarkdown = card.BackMarkdown ?? string.Empty,
            RepetitionCount = card.RepetitionCount,
            EaseFactor = card.EaseFactor,
            IntervalDays = card.IntervalDays,
            NextReviewDate = card.NextReviewDate,
            Status = card.Status
        };
    }

    private static bool IsOwnedSurvivingChunk(DocumentChunk? chunk, Guid userId)
    {
        return chunk is { IsDeleted: false, DocumentBook: { IsDeleted: false } book }
            && book.CreatedByUserId == userId;
    }
}

internal static class ReviewCardSourceQuery
{
    internal static IQueryable<SpacedRepetitionCard> WithReviewSources(this IQueryable<SpacedRepetitionCard> query)
    {
        return query
            .Include(c => c.SourceQuizQuestion).ThenInclude(q => q!.Category)
            .Include(c => c.SourceDocumentChunk).ThenInclude(c => c!.DocumentBook).ThenInclude(b => b.Category)
            .Include(c => c.SourceHighlight).ThenInclude(h => h!.DocumentChunk)
                .ThenInclude(c => c!.DocumentBook).ThenInclude(b => b.Category);
    }

    /// <summary>
    /// Projects only metadata needed by <see cref="ReviewCardDto"/> so read-only deck/list queries
    /// never load full chunk markdown, highlight bodies, quiz prompts, or vector(768) embeddings.
    /// </summary>
    internal static async Task<List<ReviewCardDto>> ToProjectedReviewCardDtosAsync(
        this IQueryable<SpacedRepetitionCard> query,
        CancellationToken cancellationToken = default)
    {
        var rows = await query
            .Select(c => new
            {
                c.Id,
                c.UserId,
                c.SourceType,
                c.SourceHighlightId,
                c.SourceQuizQuestionId,
                c.SourceDocumentChunkId,
                c.FrontMarkdown,
                c.BackMarkdown,
                c.RepetitionCount,
                c.EaseFactor,
                c.IntervalDays,
                c.NextReviewDate,
                c.Status,
                Question = c.SourceQuizQuestion != null
                    ? new
                    {
                        c.SourceQuizQuestion.IsDeleted,
                        c.SourceQuizQuestion.CreatedByUserId,
                        c.SourceQuizQuestion.CategoryId,
                        c.SourceQuizQuestion.Category,
                        c.SourceQuizQuestion.Topic,
                        c.SourceQuizQuestion.Level
                    }
                    : null,
                DirectChunk = c.SourceDocumentChunk != null
                    ? new
                    {
                        c.SourceDocumentChunk.IsDeleted,
                        c.SourceDocumentChunk.ChapterTitle,
                        BookIsDeleted = c.SourceDocumentChunk.DocumentBook != null && c.SourceDocumentChunk.DocumentBook.IsDeleted,
                        HasBook = c.SourceDocumentChunk.DocumentBook != null,
                        BookOwnerId = c.SourceDocumentChunk.DocumentBook != null ? c.SourceDocumentChunk.DocumentBook.CreatedByUserId : (Guid?)null,
                        BookCategoryId = c.SourceDocumentChunk.DocumentBook != null ? c.SourceDocumentChunk.DocumentBook.CategoryId : (Guid?)null,
                        BookCategory = c.SourceDocumentChunk.DocumentBook != null ? c.SourceDocumentChunk.DocumentBook.Category : null
                    }
                    : null,
                HighlightSource = c.SourceHighlight != null
                    ? new
                    {
                        c.SourceHighlight.IsDeleted,
                        c.SourceHighlight.UserId,
                        HasChunk = c.SourceHighlight.DocumentChunk != null,
                        ChunkIsDeleted = c.SourceHighlight.DocumentChunk != null && c.SourceHighlight.DocumentChunk.IsDeleted,
                        ChapterTitle = c.SourceHighlight.DocumentChunk != null ? c.SourceHighlight.DocumentChunk.ChapterTitle : null,
                        HasBook = c.SourceHighlight.DocumentChunk != null && c.SourceHighlight.DocumentChunk.DocumentBook != null,
                        BookIsDeleted = c.SourceHighlight.DocumentChunk != null && c.SourceHighlight.DocumentChunk.DocumentBook != null && c.SourceHighlight.DocumentChunk.DocumentBook.IsDeleted,
                        BookOwnerId = c.SourceHighlight.DocumentChunk != null && c.SourceHighlight.DocumentChunk.DocumentBook != null ? c.SourceHighlight.DocumentChunk.DocumentBook.CreatedByUserId : (Guid?)null,
                        BookCategoryId = c.SourceHighlight.DocumentChunk != null && c.SourceHighlight.DocumentChunk.DocumentBook != null ? c.SourceHighlight.DocumentChunk.DocumentBook.CategoryId : (Guid?)null,
                        BookCategory = c.SourceHighlight.DocumentChunk != null && c.SourceHighlight.DocumentChunk.DocumentBook != null ? c.SourceHighlight.DocumentChunk.DocumentBook.Category : null
                    }
                    : null
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row =>
        {
            var question = row.Question is { IsDeleted: false } q
                && (!q.CreatedByUserId.HasValue || q.CreatedByUserId == row.UserId)
                ? q
                : null;

            string? chunkTitle = null;
            Guid? chunkCategoryId = null;
            DocumentCategory? chunkCategory = null;

            if (row.DirectChunk is { IsDeleted: false, HasBook: true, BookIsDeleted: false } dc
                && dc.BookOwnerId == row.UserId)
            {
                chunkTitle = dc.ChapterTitle;
                chunkCategoryId = dc.BookCategoryId;
                chunkCategory = dc.BookCategory;
            }
            else if (row.HighlightSource is { IsDeleted: false, HasChunk: true, ChunkIsDeleted: false, HasBook: true, BookIsDeleted: false } hs
                && hs.UserId == row.UserId
                && hs.BookOwnerId == row.UserId)
            {
                chunkTitle = hs.ChapterTitle;
                chunkCategoryId = hs.BookCategoryId;
                chunkCategory = hs.BookCategory;
            }

            var categoryId = question?.CategoryId ?? chunkCategoryId;
            var category = question != null ? question.Category : chunkCategory;

            return new ReviewCardDto
            {
                Id = row.Id,
                SourceType = row.SourceType,
                SourceHighlightId = row.SourceHighlightId,
                SourceQuizQuestionId = row.SourceQuizQuestionId,
                SourceDocumentChunkId = row.SourceDocumentChunkId,
                FrontMarkdown = row.FrontMarkdown ?? string.Empty,
                BackMarkdown = row.BackMarkdown ?? string.Empty,
                TopicTitle = question?.Topic ?? chunkTitle ?? row.FrontMarkdown ?? string.Empty,
                Category = category?.ToDescriptor(),
                CategoryId = categoryId,
                Difficulty = question == null ? null : question.Level switch
                {
                    QuizLevel.Mastery => Domain.Enums.Difficulty.Lead,
                    QuizLevel.Advanced => Domain.Enums.Difficulty.Senior,
                    _ => Domain.Enums.Difficulty.Intermediate
                },
                TopicSummary = row.BackMarkdown ?? string.Empty,
                TopicDeepDiveMarkdown = row.BackMarkdown ?? string.Empty,
                RepetitionCount = row.RepetitionCount,
                EaseFactor = row.EaseFactor,
                IntervalDays = row.IntervalDays,
                NextReviewDate = row.NextReviewDate,
                Status = row.Status
            };
        }).ToList();
    }
}
