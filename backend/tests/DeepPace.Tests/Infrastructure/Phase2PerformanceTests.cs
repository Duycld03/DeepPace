using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Pgvector;
using DeepPace.Application.Common;
using DeepPace.Application.Features.Catalog.Admin.GetDocuments;
using DeepPace.Application.Features.Insights.DTOs;
using DeepPace.Application.Features.Insights.GetInsightsMeta;
using DeepPace.Application.Features.Notes.DTOs;
using DeepPace.Application.Features.Notes.GetHighlights;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Entities;
using DeepPace.Domain.Enums;
using DeepPace.Infrastructure.Persistence;
using DeepPace.Infrastructure.Services;
using Xunit;

namespace DeepPace.Tests.Infrastructure;

public class Phase2PerformanceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DeepPaceDbContext _db;
    private readonly HotPathCache _cache;

    public Phase2PerformanceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<DeepPaceDbContext>().UseSqlite(_connection).Options;
        _db = new DeepPaceDbContext(options);
        _db.Database.EnsureCreated();
        _cache = new HotPathCache(sizeLimit: 64);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _db.Dispose();
        _connection.Dispose();
    }

    private sealed class CountingGeminiHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responseFactory;
        private readonly int _delayMs;
        public int CallCount;

        public CountingGeminiHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory, int delayMs = 0)
        {
            _responseFactory = responseFactory;
            _delayMs = delayMs;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref CallCount);
            if (_delayMs > 0)
            {
                await Task.Delay(_delayMs, cancellationToken);
            }
            return _responseFactory(request);
        }
    }

    private sealed class CountingEmbeddingService : IEmbeddingService
    {
        public int CallCount;
        public Task<Result<Vector>> GenerateEmbeddingAsync(string text, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref CallCount);
            return Task.FromResult(Result<Vector>.Success(new Vector(new float[768])));
        }

        public Task<Result<List<Vector>>> GenerateBatchEmbeddingsAsync(List<string> texts, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<List<Vector>>.Success(texts.Select(_ => new Vector(new float[768])).ToList()));
    }

    private static HttpResponseMessage CreateGeminiTextResponse(string text)
    {
        var payload = JsonSerializer.Serialize(new
        {
            candidates = new[]
            {
                new { content = new { parts = new[] { new { text } } } }
            }
        });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
    }

    private static HttpResponseMessage CreateGeminiEmbeddingResponse()
    {
        var values = Enumerable.Repeat(0.01f, 768).ToArray();
        var payload = JsonSerializer.Serialize(new { embedding = new { values } });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
    }

    [Fact]
    public async Task TermExplanationService_Tier0Cache_ShouldServeRepeatedRequestWithoutDbOrAi()
    {
        await _db.TermExplanationCaches.AddAsync(new TermExplanationCache
        {
            Id = Guid.NewGuid(),
            Term = "singleflight",
            ContextLabel = "Concurrency",
            Locale = "en",
            ExplanationText = "Coalesces duplicate concurrent requests into one upstream call.",
            HitCount = 1
        });
        await _db.SaveChangesAsync();

        var handler = new CountingGeminiHandler(_ => CreateGeminiTextResponse("should-not-be-called"));
        var emb = new CountingEmbeddingService();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:ApiKey"] = "test-key",
            ["Gemini:Model"] = "gemini-test"
        }).Build();

        var service = new TermExplanationService(_db, emb, new HttpClient(handler), config, NullLogger<TermExplanationService>.Instance, _cache);

        // First call warms Tier 0 from Tier 1 exact DB cache and increments DB HitCount to 2.
        var first = await service.ExplainTermAsync("SingleFlight", "Concurrency", "ctx", "en");
        first.IsSuccess.Should().BeTrue();
        first.Value.IsFromCache.Should().BeTrue();
        (await _db.TermExplanationCaches.AsNoTracking().SingleAsync()).HitCount.Should().Be(2);

        // Second call hits Tier 0 in-memory cache -> zero DB HitCount write, zero embedding/LLM calls.
        var second = await service.ExplainTermAsync("SingleFlight", "Concurrency", "ctx", "en");
        second.IsSuccess.Should().BeTrue();
        second.Value.Explanation.Should().Be(first.Value.Explanation);
        (await _db.TermExplanationCaches.AsNoTracking().SingleAsync()).HitCount.Should().Be(2);
        handler.CallCount.Should().Be(0);
        emb.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task TermExplanationService_Singleflight_ShouldCoalesceConcurrentMisses()
    {
        var handler = new CountingGeminiHandler(_ => CreateGeminiTextResponse("Zero-allocation span abstraction."), delayMs: 60);
        var emb = new CountingEmbeddingService();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:ApiKey"] = "test-key",
            ["Gemini:Model"] = "gemini-test"
        }).Build();

        var service = new TermExplanationService(_db, emb, new HttpClient(handler), config, NullLogger<TermExplanationService>.Instance, _cache);

        var tasks = Enumerable.Range(0, 4)
            .Select(_ => service.ExplainTermAsync("Span<T>", ".NET", "memory", "en"))
            .ToArray();
        var results = await Task.WhenAll(tasks);

        results.Should().OnlyContain(r => r.IsSuccess && r.Value.Explanation == "Zero-allocation span abstraction.");
        handler.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task GeminiEmbeddingService_CachesShortQueryAndBypassesLongText()
    {
        var handler = new CountingGeminiHandler(_ => CreateGeminiEmbeddingResponse());
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:ApiKey"] = "test-key",
            ["Gemini:EmbeddingModel"] = "gemini-embedding-001"
        }).Build();

        var service = new GeminiEmbeddingService(new HttpClient(handler), config, NullLogger<GeminiEmbeddingService>.Instance, _cache);

        // Short query: cached on second call
        var short1 = await service.GenerateEmbeddingAsync("pgvector hnsw index");
        var short2 = await service.GenerateEmbeddingAsync("pgvector hnsw index");
        short1.IsSuccess.Should().BeTrue();
        short2.IsSuccess.Should().BeTrue();
        handler.CallCount.Should().Be(1);

        // Long ingestion text (>512 chars): bypasses cache
        var longText = new string('x', GeminiEmbeddingService.MaxCachedTextLength + 50);
        await service.GenerateEmbeddingAsync(longText);
        await service.GenerateEmbeddingAsync(longText);
        handler.CallCount.Should().Be(3);
    }

    [Fact]
    public async Task GetInsightsMetaHandler_CachesPublicCountsWithoutLeakingUserTopics()
    {
        var category = DocumentCategory.Create("phase2-cat", "Systems", "Hệ thống", 1, true);
        var userA = new User { Id = Guid.NewGuid(), Email = "p2a@example.com", Name = "A", RoleId = RoleDefaults.LearnerRoleId };
        var userB = new User { Id = Guid.NewGuid(), Email = "p2b@example.com", Name = "B", RoleId = RoleDefaults.LearnerRoleId };
        var bookA = new DocumentBook
        {
            Id = Guid.NewGuid(), Title = "Alpha Architecture", Slug = "alpha-arch",
            CategoryId = category.Id, CreatedByUserId = userA.Id, Status = ProcessingStatus.Ready, IsPublished = true
        };
        var bookB = new DocumentBook
        {
            Id = Guid.NewGuid(), Title = "Beta Storage", Slug = "beta-storage",
            CategoryId = category.Id, CreatedByUserId = userB.Id, Status = ProcessingStatus.Ready, IsPublished = true
        };
        var insight = new TechInsight
        {
            Id = Guid.NewGuid(), Slug = "p2-insight", Title = "Insight 1",
            CategoryId = category.Id, SummaryMarkdown = "S", ProblemSnippet = "P",
            SolutionSnippet = "Sol", UnderTheHoodMarkdown = "U", IsPublished = true
        };

        await _db.DocumentCategories.AddAsync(category);
        await _db.Users.AddRangeAsync(userA, userB);
        await _db.DocumentBooks.AddRangeAsync(bookA, bookB);
        await _db.TechInsights.AddAsync(insight);
        await _db.SaveChangesAsync();

        var handler = new GetInsightsMetaHandler(_db, _cache);
        var resA = await handler.ExecuteAsync(new GetInsightsMetaRequest(userA.Id));
        var resB = await handler.ExecuteAsync(new GetInsightsMetaRequest(userB.Id));

        resA.Value.SuggestedTopics[category.Id].Should().Contain("Alpha Architecture").And.NotContain("Beta Storage");
        resB.Value.SuggestedTopics[category.Id].Should().Contain("Beta Storage").And.NotContain("Alpha Architecture");
        resB.Value.Categories.Single(c => c.CategoryId == category.Id).Count.Should().Be(1);
    }

    [Fact]
    public async Task GeminiEmbeddingService_Singleflight_ShouldCoalesceConcurrentShortQueries()
    {
        var handler = new CountingGeminiHandler(_ => CreateGeminiEmbeddingResponse(), delayMs: 60);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:ApiKey"] = "test-key",
            ["Gemini:EmbeddingModel"] = "gemini-embedding-001"
        }).Build();

        var service = new GeminiEmbeddingService(new HttpClient(handler), config, NullLogger<GeminiEmbeddingService>.Instance, _cache);
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => service.GenerateEmbeddingAsync("concurrent hnsw query")));

        results.Should().OnlyContain(r => r.IsSuccess);
        handler.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task AdminGetCatalogDocumentsHandler_ProjectsEligibilityWithoutLoadingSliceContent()
    {
        var category = DocumentCategory.Create("cat-proj", "Systems", "Hệ thống", 1, true);
        var readyDoc = new CatalogDocument
        {
            Id = Guid.NewGuid(),
            Title = "Ready Doc",
            Description = "Desc",
            CategoryId = category.Id,
            Category = category,
            Language = "en",
            SourceType = SourceType.MarkdownSeries,
            AuthorOrSourceUrl = "https://example.com/ready",
            AttributionText = "Example",
            ProcessingStatus = ProcessingStatus.Ready,
            Visibility = CatalogVisibility.Hidden,
            TotalSlices = 1
        };
        var unformattedDoc = new CatalogDocument
        {
            Id = Guid.NewGuid(),
            Title = "Unformatted Doc",
            Description = "Desc",
            CategoryId = category.Id,
            Category = category,
            Language = "en",
            SourceType = SourceType.MarkdownSeries,
            AuthorOrSourceUrl = "https://example.com/draft",
            AttributionText = "Example",
            ProcessingStatus = ProcessingStatus.Ready,
            Visibility = CatalogVisibility.Hidden,
            TotalSlices = 1
        };
        await _db.DocumentCategories.AddAsync(category);
        await _db.CatalogDocuments.AddRangeAsync(readyDoc, unformattedDoc);
        await _db.CatalogSlices.AddRangeAsync(
            new CatalogSlice { Id = Guid.NewGuid(), CatalogDocumentId = readyDoc.Id, SliceOrder = 1, ChapterTitle = "Ch 1", OriginalTextMarkdown = "Real content", IsAiFormatted = true },
            new CatalogSlice { Id = Guid.NewGuid(), CatalogDocumentId = unformattedDoc.Id, SliceOrder = 1, ChapterTitle = "Ch 1", OriginalTextMarkdown = "Real content", IsAiFormatted = false });
        await _db.SaveChangesAsync();

        var handler = new AdminGetCatalogDocumentsHandler(_db);
        var result = await handler.ExecuteAsync(new AdminGetCatalogDocumentsRequest(Page: 1, PageSize: 20));
        result.IsSuccess.Should().BeTrue();
        result.Value.Items.Single(d => d.Id == readyDoc.Id).IsEligibleForPublication.Should().BeTrue();
        result.Value.Items.Single(d => d.Id == unformattedDoc.Id).IsEligibleForPublication.Should().BeFalse();
        result.Value.Items.Single(d => d.Id == unformattedDoc.Id).UnmetPublicationRequirements.Should().ContainMatch("*initial slices*");
    }

    [Fact]
    public async Task GetHighlightsHandler_ProjectsBookAndChapterTitlesAccurately()
    {
        var category = DocumentCategory.Create("notes-proj", "Architecture", "Kiến trúc", 1, true);
        var user = new User { Id = Guid.NewGuid(), Email = "hproj@example.com", Name = "H", RoleId = RoleDefaults.LearnerRoleId };
        var book = new DocumentBook { Id = Guid.NewGuid(), Title = "DDIA", Slug = "ddia-proj", CategoryId = category.Id, CreatedByUserId = user.Id, Status = ProcessingStatus.Ready, IsPublished = true };
        var chunk = new DocumentChunk { Id = Guid.NewGuid(), DocumentBookId = book.Id, ChunkOrder = 1, ChapterTitle = "Replication", OriginalTextMarkdown = "Huge markdown body..." };
        var highlight = new UserHighlight { Id = Guid.NewGuid(), UserId = user.Id, DocumentChunkId = chunk.Id, SelectedText = "Leader-follower replication", Tags = ["storage"] };

        await _db.DocumentCategories.AddAsync(category);
        await _db.Users.AddAsync(user);
        await _db.DocumentBooks.AddAsync(book);
        await _db.DocumentChunks.AddAsync(chunk);
        await _db.UserHighlights.AddAsync(highlight);
        await _db.SaveChangesAsync();

        var handler = new GetHighlightsHandler(_db);
        var result = await handler.ExecuteAsync(new GetHighlightsRequest(user.Id, Page: 1, PageSize: 10));
        result.IsSuccess.Should().BeTrue();
        var item = result.Value.Highlights.Single();
        item.BookTitle.Should().Be("DDIA");
        item.ChapterTitle.Should().Be("Replication");
        item.SelectedText.Should().Be("Leader-follower replication");
    }
}
