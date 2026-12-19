using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Entities;
using DeepPace.Domain.Enums;

namespace DeepPace.Infrastructure.Services;

public class AccountSessionAuthority : IAccountSessionAuthority
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(45);

    private readonly IDeepPaceDbContext _dbContext;
    private readonly IHotPathCache? _cache;

    public AccountSessionAuthority(IDeepPaceDbContext dbContext, IHotPathCache? cache = null)
    {
        _dbContext = dbContext;
        _cache = cache;
    }

    public async Task<AccountAuthorityResult> ValidateSessionAsync(Guid userId, int sessionVersion, CancellationToken ct = default)
    {
        if (userId == Guid.Empty || sessionVersion <= 0)
        {
            return new AccountAuthorityResult(AccountAuthorityStatus.UserNotFound);
        }

        var cacheKey = BuildCacheKey(userId);
        if (_cache != null && _cache.TryGetValue<CachedSessionSnapshot>(cacheKey, out var cached) && cached != null)
        {
            return EvaluateSnapshot(cached, sessionVersion);
        }

        try
        {
            // Narrow projection avoids loading PasswordHash, profile metadata, and navigation graphs.
            var snapshot = await _dbContext.Users.AsNoTracking()
                .Where(u => u.Id == userId && !u.IsDeleted)
                .Select(u => new CachedSessionSnapshot(u.Id, u.Status, u.AuthenticationVersion, u.RoleId))
                .FirstOrDefaultAsync(ct);

            if (snapshot == null)
            {
                return new AccountAuthorityResult(AccountAuthorityStatus.UserNotFound);
            }

            // Never cache Unavailable; cache only active/suspended DB snapshots with short TTL
            // and immediate invalidation on security-relevant mutations.
            _cache?.Set(cacheKey, snapshot, CacheTtl, size: 1);

            return EvaluateSnapshot(snapshot, sessionVersion);
        }
        catch (Exception)
        {
            // Database outage maps to Unavailable (503) and is never cached.
            return new AccountAuthorityResult(AccountAuthorityStatus.Unavailable);
        }
    }

    public void InvalidateUser(Guid userId)
    {
        if (userId == Guid.Empty) return;
        _cache?.Remove(BuildCacheKey(userId));
    }

    private static string BuildCacheKey(Guid userId) => $"session:{userId:N}";

    private static AccountAuthorityResult EvaluateSnapshot(CachedSessionSnapshot snapshot, int sessionVersion)
    {
        var lightweightUser = new User
        {
            Id = snapshot.Id,
            Status = snapshot.Status,
            AuthenticationVersion = snapshot.AuthenticationVersion,
            RoleId = snapshot.RoleId
        };

        if (snapshot.Status == AccountStatus.Suspended)
        {
            return new AccountAuthorityResult(AccountAuthorityStatus.Suspended, lightweightUser);
        }

        if (snapshot.AuthenticationVersion != sessionVersion)
        {
            return new AccountAuthorityResult(AccountAuthorityStatus.StaleVersion, lightweightUser);
        }

        return new AccountAuthorityResult(AccountAuthorityStatus.Valid, lightweightUser);
    }

    private sealed record CachedSessionSnapshot(
        Guid Id,
        AccountStatus Status,
        int AuthenticationVersion,
        Guid RoleId);
}
