using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Features.Catalog.Admin.GetDocumentById;
using DeepPace.Application.Features.Catalog.Learner.GetDocumentById;
using DeepPace.Application.Features.InterviewQuiz.DTOs;
using DeepPace.Application.Features.InterviewQuiz.GetQuizStats;
using DeepPace.Application.Features.Review.GetReviewCards;
using DeepPace.Application.Features.Review.GetReviewDeck;
using DeepPace.Domain.Entities;
using DeepPace.Domain.Enums;
using DeepPace.Infrastructure.Persistence;
using FluentValidation;
using Xunit;

namespace DeepPace.Tests.Infrastructure;

public class Phase3ProjectionTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DeepPaceDbContext _db;

    public Phase3ProjectionTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<DeepPaceDbContext>().UseSqlite(_connection).Options;
        _db = new DeepPaceDbContext(options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private sealed class PassValidator<T> : AbstractValidator<T> { }

    [Fact]
    public async Task GetPublishedCatalogDocumentByIdHandler_ReturnsFullTocAndSlice1Only()
    {
        var category = DocumentCategory.Create("p3-cat", "Systems", "Hệ thống", 1, true);
        var user = new User { Id = Guid.NewGuid(), Email = "p3u@example.com", Name = "U", RoleId = RoleDefaults.LearnerRoleId };
        var doc = new CatalogDocument
        {
            Id = Guid.NewGuid(),
            Title = "Multi Slice Guide",
            Description = "Desc",
            CategoryId = category.Id,
            Category = category,
            Language = "en",
            SourceType = SourceType.MarkdownSeries,
            AuthorOrSourceUrl = "https://example.com",
            AttributionText = "Example",
            ProcessingStatus = ProcessingStatus.Ready,
            Visibility = CatalogVisibility.Published,
            PublishedAt = DateTimeOffset.UtcNow,
            TotalSlices = 3
        };
        var slice1 = new CatalogSlice { Id = Guid.NewGuid(), CatalogDocumentId = doc.Id, SliceOrder = 1, ChapterTitle = "Intro", OriginalTextMarkdown = "First slice body", SummaryMarkdown = "Summary 1", EstimatedReadMinutes = 4, IsAiFormatted = true };
        var slice2 = new CatalogSlice { Id = Guid.NewGuid(), CatalogDocumentId = doc.Id, SliceOrder = 2, ChapterTitle = "Deep Dive", OriginalTextMarkdown = "Massive body 2", EstimatedReadMinutes = 9, IsAiFormatted = true };
        var slice3 = new CatalogSlice { Id = Guid.NewGuid(), CatalogDocumentId = doc.Id, SliceOrder = 3, ChapterTitle = "Closing", OriginalTextMarkdown = "Massive body 3", EstimatedReadMinutes = 5, IsAiFormatted = true };
        var adopted = new DocumentBook { Id = Guid.NewGuid(), Title = "Multi Slice Guide", Slug = "msg-p3", CategoryId = category.Id, CreatedByUserId = user.Id, SourceCatalogDocumentId = doc.Id, Status = ProcessingStatus.Ready, IsPublished = true };

        await _db.DocumentCategories.AddAsync(category);
        await _db.Users.AddAsync(user);
        await _db.CatalogDocuments.AddAsync(doc);
        await _db.CatalogSlices.AddRangeAsync(slice1, slice2, slice3);
        await _db.DocumentBooks.AddAsync(adopted);
        await _db.SaveChangesAsync();

        var handler = new GetPublishedCatalogDocumentByIdHandler(_db);
        var result = await handler.ExecuteAsync(new GetPublishedCatalogDocumentByIdRequest(doc.Id, user.Id));

        result.IsSuccess.Should().BeTrue();
        result.Value.TableOfContents.Should().HaveCount(3);
        result.Value.TableOfContents.Select(t => t.ChapterTitle).Should().ContainInOrder("Intro", "Deep Dive", "Closing");
        result.Value.FirstSlicePreview.Should().NotBeNull();
        result.Value.FirstSlicePreview!.OriginalTextMarkdown.Should().Be("First slice body");
        result.Value.ExistingBookId.Should().Be(adopted.Id);
    }

    [Fact]
    public async Task AdminGetCatalogDocumentByIdHandler_ComputesEligibilityInSql()
    {
        var category = DocumentCategory.Create("p3-admin", "Core", "Lõi", 1, true);
        var doc = new CatalogDocument
        {
            Id = Guid.NewGuid(),
            Title = "Unformatted Admin Doc",
            Description = "Desc",
            CategoryId = category.Id,
            Category = category,
            Language = "en",
            SourceType = SourceType.MarkdownSeries,
            AuthorOrSourceUrl = "https://example.com",
            AttributionText = "Example",
            ProcessingStatus = ProcessingStatus.Ready,
            Visibility = CatalogVisibility.Hidden,
            TotalSlices = 1
        };
        await _db.DocumentCategories.AddAsync(category);
        await _db.CatalogDocuments.AddAsync(doc);
        await _db.CatalogSlices.AddAsync(new CatalogSlice { Id = Guid.NewGuid(), CatalogDocumentId = doc.Id, SliceOrder = 1, ChapterTitle = "Ch 1", OriginalTextMarkdown = "Content", IsAiFormatted = false });
        await _db.SaveChangesAsync();

        var handler = new AdminGetCatalogDocumentByIdHandler(_db);
        var result = await handler.ExecuteAsync(new AdminGetCatalogDocumentByIdRequest(doc.Id));

        result.IsSuccess.Should().BeTrue();
        result.Value.IsEligibleForPublication.Should().BeFalse();
        result.Value.UnmetPublicationRequirements.Should().ContainMatch("*initial slices*");
    }

    [Fact]
    public async Task ReviewHandlers_ProjectSourcesWithOwnershipIsolationAndGroupedStats()
    {
        var category = DocumentCategory.Create("p3-rev", "Runtime", "Runtime", 1, true);
        var owner = new User { Id = Guid.NewGuid(), Email = "owner@example.com", Name = "Owner", RoleId = RoleDefaults.LearnerRoleId };
        var stranger = new User { Id = Guid.NewGuid(), Email = "stranger@example.com", Name = "Stranger", RoleId = RoleDefaults.LearnerRoleId };
        var ownerBook = new DocumentBook { Id = Guid.NewGuid(), Title = "Owner Book", Slug = "owner-b", CategoryId = category.Id, CreatedByUserId = owner.Id, Status = ProcessingStatus.Ready, IsPublished = true };
        var strangerBook = new DocumentBook { Id = Guid.NewGuid(), Title = "Stranger Book", Slug = "stranger-b", CategoryId = category.Id, CreatedByUserId = stranger.Id, Status = ProcessingStatus.Ready, IsPublished = true };
        var ownerChunk = new DocumentChunk { Id = Guid.NewGuid(), DocumentBookId = ownerBook.Id, ChunkOrder = 1, ChapterTitle = "GC Internals", OriginalTextMarkdown = "Big body" };
        var strangerChunk = new DocumentChunk { Id = Guid.NewGuid(), DocumentBookId = strangerBook.Id, ChunkOrder = 1, ChapterTitle = "Secret Chapter", OriginalTextMarkdown = "Private" };
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var ownedCard = SpacedRepetitionCard.CreateFromDrillMistake(owner.Id, ownerChunk.Id, "Q1", "A1", today);
        var unownedSourceCard = SpacedRepetitionCard.CreateFromDrillMistake(owner.Id, strangerChunk.Id, "Q2", "A2", today);
        unownedSourceCard.ApplyReview(5, today.AddDays(-1)); // Reviewing (interval 1d, still due today)

        await _db.DocumentCategories.AddAsync(category);
        await _db.Users.AddRangeAsync(owner, stranger);
        await _db.DocumentBooks.AddRangeAsync(ownerBook, strangerBook);
        await _db.DocumentChunks.AddRangeAsync(ownerChunk, strangerChunk);
        await _db.SpacedRepetitionCards.AddRangeAsync(ownedCard, unownedSourceCard);
        await _db.SaveChangesAsync();

        var deckHandler = new GetReviewDeckHandler(_db);
        var deck = await deckHandler.ExecuteAsync(new GetReviewDeckRequest(owner.Id, today));
        deck.Value.DueCards.Should().HaveCount(2);
        var ownedDto = deck.Value.DueCards.Single(c => c.Id == ownedCard.Id);
        ownedDto.TopicTitle.Should().Be("GC Internals");
        ownedDto.CategoryId.Should().Be(category.Id);

        var leakedDto = deck.Value.DueCards.Single(c => c.Id == unownedSourceCard.Id);
        leakedDto.TopicTitle.Should().Be("Q2");
        leakedDto.CategoryId.Should().BeNull();

        var cardsHandler = new GetReviewCardsHandler(_db);
        var list = await cardsHandler.ExecuteAsync(new GetReviewCardsRequest(owner.Id, Page: 1, PageSize: 20));
        list.Value.Statistics.TotalCards.Should().Be(2);
        list.Value.Statistics.LearningCount.Should().Be(1);
        list.Value.Statistics.ReviewingCount.Should().Be(1);
        list.Value.Statistics.MasteredCount.Should().Be(0);
    }

    [Fact]
    public async Task GetQuizStatsHandler_AggregatesAccuratelyFromProjection()
    {
        var category = DocumentCategory.Create("p3-quiz", "Perf", "Hiệu năng", 1, true);
        var user = new User { Id = Guid.NewGuid(), Email = "p3q@example.com", Name = "Q", RoleId = RoleDefaults.LearnerRoleId };
        var question = new QuizQuestion
        {
            Id = Guid.NewGuid(),
            CategoryId = category.Id,
            Topic = "Caching",
            Level = QuizLevel.Advanced,
            QuestionText = "Long prompt",
            Options = ["A", "B"],
            ExplanationMarkdown = "Long explanation"
        };
        var progress = new UserQuizProgress
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            QuestionId = question.Id,
            CorrectCount = 3,
            IncorrectCount = 1,
            IsMastered = true
        };
        await _db.DocumentCategories.AddAsync(category);
        await _db.Users.AddAsync(user);
        await _db.QuizQuestions.AddAsync(question);
        await _db.UserQuizProgresses.AddAsync(progress);
        await _db.SaveChangesAsync();

        var handler = new GetQuizStatsHandler(_db, new PassValidator<GetQuizStatsRequest>());
        var result = await handler.ExecuteAsync(new GetQuizStatsRequest(user.Id));

        result.IsSuccess.Should().BeTrue();
        result.Value.TotalAnswered.Should().Be(1);
        result.Value.MasteredCount.Should().Be(1);
        result.Value.AccuracyRate.Should().Be(75.0m);
        result.Value.TopicBreakdown.Single().Topic.Should().Be("Caching");
        result.Value.CategoryBreakdown.Single().CategoryId.Should().Be(category.Id);
    }
}
