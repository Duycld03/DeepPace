using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Features.Admin.Categories;
using DeepPace.Application.Features.Admin.Categories.DTOs;
using DeepPace.Application.Features.Catalog.Learner.GetDocuments;
using DeepPace.Application.Features.Insights.DTOs;
using DeepPace.Application.Features.Insights.GetInsightsFeed;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Entities;
using DeepPace.Domain.Enums;
using DeepPace.Infrastructure.Persistence;
using DeepPace.Infrastructure.Services;
using Xunit;

namespace DeepPace.Tests.Infrastructure;

public class HotPathCacheTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DeepPaceDbContext _db;
    private readonly HotPathCache _cache;

    public HotPathCacheTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<DeepPaceDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db = new DeepPaceDbContext(options);
        _db.Database.EnsureCreated();
        _cache = new HotPathCache(sizeLimit: 32);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _db.Dispose();
        _connection.Dispose();
    }

    private async Task SeedProtectedRolesAsync(DeepPaceDbContext db, bool withReceipt = true)
    {
        if (!await db.Roles.AnyAsync(r => r.Id == RoleDefaults.LearnerRoleId))
        {
            db.Roles.Add(Role.Create("learner", "Learner", "Học viên", isProtected: true, id: RoleDefaults.LearnerRoleId));
        }
        if (!await db.Roles.AnyAsync(r => r.Id == RoleDefaults.AdminRoleId))
        {
            db.Roles.Add(Role.Create("admin", "Administrator", "Quản trị viên", isProtected: true, id: RoleDefaults.AdminRoleId));
        }
        foreach (var grant in RoleDefaults.ProtectedAdminGrants)
        {
            if (!await db.RolePermissions.AnyAsync(p => p.RoleId == RoleDefaults.AdminRoleId && p.PermissionKey == grant))
            {
                db.RolePermissions.Add(RolePermission.Create(RoleDefaults.AdminRoleId, grant));
            }
        }
        if (withReceipt && !await db.AuthorizationInitializations.AnyAsync(i => i.Scope == AuthorizationInitialization.DefaultScope))
        {
            db.AuthorizationInitializations.Add(AuthorizationInitialization.Create([Guid.NewGuid()]));
        }
        await db.SaveChangesAsync();
    }

    [Fact]
    public void HotPathCache_GroupInvalidation_ShouldImmediatelyEvictGroupOnly()
    {
        _cache.Set("a", "val-a", TimeSpan.FromMinutes(5), size: 1, group: HotPathCacheGroups.CatalogPublished);
        _cache.Set("b", "val-b", TimeSpan.FromMinutes(5), size: 1, group: HotPathCacheGroups.CategoriesPublic);

        _cache.TryGetValue<string>("a", out var a1, HotPathCacheGroups.CatalogPublished).Should().BeTrue();
        a1.Should().Be("val-a");

        _cache.InvalidateGroup(HotPathCacheGroups.CatalogPublished);

        _cache.TryGetValue<string>("a", out _, HotPathCacheGroups.CatalogPublished).Should().BeFalse();
        _cache.TryGetValue<string>("b", out var b1, HotPathCacheGroups.CategoriesPublic).Should().BeTrue();
        b1.Should().Be("val-b");
    }

    [Fact]
    public async Task HotPathCache_TtlExpiration_ShouldExpireEntries()
    {
        _cache.Set("ephemeral", 42, TimeSpan.FromMilliseconds(50), size: 1);
        _cache.TryGetValue<int>("ephemeral", out var before).Should().BeTrue();
        before.Should().Be(42);

        await Task.Delay(80);
        _cache.TryGetValue<int>("ephemeral", out _).Should().BeFalse();
    }

    [Fact]
    public void HotPathCache_SizeLimit_ShouldRemainBounded()
    {
        using var tiny = new HotPathCache(sizeLimit: 3);
        for (var i = 0; i < 20; i++)
        {
            tiny.Set($"k{i}", i, TimeSpan.FromMinutes(5), size: 1);
        }

        var surviving = 0;
        for (var i = 0; i < 20; i++)
        {
            if (tiny.TryGetValue<int>($"k{i}", out _)) surviving++;
        }

        surviving.Should().BeLessThanOrEqualTo(3);
    }

    [Fact]
    public async Task AccountSessionAuthority_CacheHitAndImmediateInvalidation_ShouldWork()
    {
        await SeedProtectedRolesAsync(_db);
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = "cached@example.com",
            Name = "Cached User",
            Status = AccountStatus.Active,
            AuthenticationVersion = 1,
            RoleId = RoleDefaults.LearnerRoleId
        };
        await _db.Users.AddAsync(user);
        await _db.SaveChangesAsync();

        var authority = new AccountSessionAuthority(_db, _cache);

        // Prime cache
        var first = await authority.ValidateSessionAsync(user.Id, 1);
        first.Status.Should().Be(AccountAuthorityStatus.Valid);
        first.User.Should().NotBeNull();

        // Simulate out-of-band update without invalidation -> served from cache within TTL
        user.Status = AccountStatus.Suspended;
        user.AuthenticationVersion = 2;
        await _db.SaveChangesAsync();

        var cachedHit = await authority.ValidateSessionAsync(user.Id, 1);
        cachedHit.Status.Should().Be(AccountAuthorityStatus.Valid);

        // Immediate invalidation forces fresh DB read
        authority.InvalidateUser(user.Id);
        var afterInvalidation = await authority.ValidateSessionAsync(user.Id, 1);
        afterInvalidation.Status.Should().Be(AccountAuthorityStatus.Suspended);
    }

    [Fact]
    public async Task AccountSessionAuthority_UnavailableStatus_ShouldNeverBeCached()
    {
        await SeedProtectedRolesAsync(_db);
        var userId = Guid.NewGuid();

        using var brokenConn = new SqliteConnection("DataSource=:memory:");
        brokenConn.Open();
        var brokenOptions = new DbContextOptionsBuilder<DeepPaceDbContext>().UseSqlite(brokenConn).Options;
        var disposedDb = new DeepPaceDbContext(brokenOptions);
        disposedDb.Dispose();

        var brokenAuthority = new AccountSessionAuthority(disposedDb, _cache);
        var result = await brokenAuthority.ValidateSessionAsync(userId, 1);
        result.Status.Should().Be(AccountAuthorityStatus.Unavailable);

        // Subsequent check with healthy DB must succeed immediately without invalidation
        await _db.Users.AddAsync(new User
        {
            Id = userId,
            Email = "recovered@example.com",
            Name = "Recovered",
            Status = AccountStatus.Active,
            AuthenticationVersion = 1,
            RoleId = RoleDefaults.LearnerRoleId
        });
        await _db.SaveChangesAsync();

        var healthyAuthority = new AccountSessionAuthority(_db, _cache);
        var recovered = await healthyAuthority.ValidateSessionAsync(userId, 1);
        recovered.Status.Should().Be(AccountAuthorityStatus.Valid);
    }

    [Fact]
    public async Task AuthorizationReadinessService_CachesHealthyAndSkipsFailure()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var options = new DbContextOptionsBuilder<DeepPaceDbContext>().UseSqlite(conn).Options;
        using var db = new DeepPaceDbContext(options);
        db.Database.EnsureCreated();

        // Unready DB (missing protected roles) should never be cached
        db.RolePermissions.RemoveRange(db.RolePermissions);
        db.Roles.RemoveRange(db.Roles);
        await db.SaveChangesAsync();

        var service = new AuthorizationReadinessService(db, _cache);
        var unready = await service.GetReadinessAsync();
        unready.IsReady.Should().BeFalse();
        _cache.TryGetValue<AuthorizationReadinessStatus>(AuthorizationReadinessService.CacheKey, out _).Should().BeFalse();

        // Seed valid protected roles + grants + receipt
        await SeedProtectedRolesAsync(db, withReceipt: true);

        var ready = await service.GetReadinessAsync();
        ready.IsReady.Should().BeTrue();
        ready.IsInitialized.Should().BeTrue();

        // Remove receipt out-of-band; cached healthy status remains until Invalidated
        db.AuthorizationInitializations.RemoveRange(db.AuthorizationInitializations);
        await db.SaveChangesAsync();
        (await service.GetReadinessAsync()).IsInitialized.Should().BeTrue();

        service.Invalidate();
        (await service.GetReadinessAsync()).IsInitialized.Should().BeFalse();
    }

    [Fact]
    public async Task GetInsightsFeedHandler_CachesBaseFeedWithoutLeakingPerUserBookmarks()
    {
        await SeedProtectedRolesAsync(_db);
        var category = DocumentCategory.Create("perf", "Performance", "Hiệu năng", 1, true);
        var insight = new TechInsight
        {
            Id = Guid.NewGuid(),
            Slug = "zero-alloc",
            Title = "Zero-Alloc Hot Paths",
            CategoryId = category.Id,
            Category = category,
            SummaryMarkdown = "Summary",
            ProblemSnippet = "Problem",
            SolutionSnippet = "Solution",
            UnderTheHoodMarkdown = "Details",
            IsPublished = true,
            Tags = ["dotnet"]
        };
        var userA = new User { Id = Guid.NewGuid(), Email = "a@example.com", Name = "A", RoleId = RoleDefaults.LearnerRoleId };
        var userB = new User { Id = Guid.NewGuid(), Email = "b@example.com", Name = "B", RoleId = RoleDefaults.LearnerRoleId };
        await _db.DocumentCategories.AddAsync(category);
        await _db.Users.AddRangeAsync(userA, userB);
        await _db.TechInsights.AddAsync(insight);
        await _db.UserInsightBookmarks.AddAsync(new UserInsightBookmark
        {
            Id = Guid.NewGuid(),
            UserId = userA.Id,
            InsightId = insight.Id
        });
        await _db.SaveChangesAsync();

        var handler = new GetInsightsFeedHandler(_db, _cache);
        var resA = await handler.ExecuteAsync(new GetInsightsFeedRequest(UserId: userA.Id, Page: 1, PageSize: 10));
        var resB = await handler.ExecuteAsync(new GetInsightsFeedRequest(UserId: userB.Id, Page: 1, PageSize: 10));

        resA.Value.Insights.Single().IsBookmarkedByUser.Should().BeTrue();
        resB.Value.Insights.Single().IsBookmarkedByUser.Should().BeFalse();
    }

    [Fact]
    public async Task GetCategoriesHandler_CachesAndInvalidatesOnGroupBump()
    {
        var baselineCount = await _db.DocumentCategories.CountAsync();
        var category = DocumentCategory.Create("arch-cache-test", "Architecture", "Kiến trúc", 99, true);
        await _db.DocumentCategories.AddAsync(category);
        await _db.SaveChangesAsync();

        var handler = new GetCategoriesHandler(_db, _cache);
        var first = await handler.ExecuteAsync(new GetCategoriesRequest());
        first.Value.Should().HaveCount(baselineCount + 1);

        await _db.DocumentCategories.AddAsync(DocumentCategory.Create("db-cache-test", "Databases", "CSDL", 100, true));
        await _db.SaveChangesAsync();

        // Still cached
        (await handler.ExecuteAsync(new GetCategoriesRequest())).Value.Should().HaveCount(baselineCount + 1);

        // Invalidated
        _cache.InvalidateGroup(HotPathCacheGroups.CategoriesPublic);
        (await handler.ExecuteAsync(new GetCategoriesRequest())).Value.Should().HaveCount(baselineCount + 2);
    }

    [Fact]
    public async Task GetPublishedCatalogDocumentsHandler_CachesPublicPageWithoutLeakingAdoptions()
    {
        await SeedProtectedRolesAsync(_db);
        var category = DocumentCategory.Create("systems", "Systems", "Hệ thống", 1, true);
        var userA = new User { Id = Guid.NewGuid(), Email = "ca@example.com", Name = "A", RoleId = RoleDefaults.LearnerRoleId };
        var userB = new User { Id = Guid.NewGuid(), Email = "cb@example.com", Name = "B", RoleId = RoleDefaults.LearnerRoleId };
        var adminId = Guid.NewGuid();
        var doc = new CatalogDocument
        {
            Id = Guid.NewGuid(),
            Title = "Distributed Systems",
            Description = "Notes",
            CategoryId = category.Id,
            Category = category,
            Language = "en",
            SourceType = SourceType.MarkdownSeries,
            AuthorOrSourceUrl = "https://example.com",
            AttributionText = "Example",
            ProcessingStatus = ProcessingStatus.Ready,
            Visibility = CatalogVisibility.Published,
            PublishedAt = DateTimeOffset.UtcNow,
            PublishedByUserId = adminId
        };
        var adoptedBook = new DocumentBook
        {
            Id = Guid.NewGuid(),
            Title = "Distributed Systems",
            Slug = "ds-user-a",
            CategoryId = category.Id,
            CreatedByUserId = userA.Id,
            SourceCatalogDocumentId = doc.Id,
            IsPublished = true,
            Status = ProcessingStatus.Ready
        };

        await _db.DocumentCategories.AddAsync(category);
        await _db.Users.AddRangeAsync(userA, userB);
        await _db.CatalogDocuments.AddAsync(doc);
        await _db.DocumentBooks.AddAsync(adoptedBook);
        await _db.SaveChangesAsync();

        var handler = new GetPublishedCatalogDocumentsHandler(_db, _cache);
        var resA = await handler.ExecuteAsync(new GetPublishedCatalogDocumentsRequest(UserId: userA.Id, Page: 1, PageSize: 12));
        var resB = await handler.ExecuteAsync(new GetPublishedCatalogDocumentsRequest(UserId: userB.Id, Page: 1, PageSize: 12));

        resA.Value.Items.Single().ExistingBookId.Should().Be(adoptedBook.Id);
        resB.Value.Items.Single().ExistingBookId.Should().BeNull();
    }
}
