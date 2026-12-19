using DeepPace.Domain.Entities;

namespace DeepPace.Application.Interfaces;

public enum AccountAuthorityStatus
{
    Valid,
    Suspended,
    StaleVersion,
    UserNotFound,
    Unavailable
}

public record AccountAuthorityResult(AccountAuthorityStatus Status, User? User = null);

public interface IAccountSessionAuthority
{
    Task<AccountAuthorityResult> ValidateSessionAsync(Guid userId, int sessionVersion, CancellationToken ct = default);

    /// <summary>
    /// Immediately evicts cached session authority state for the specified user.
    /// Safe no-op for non-caching implementations.
    /// </summary>
    void InvalidateUser(Guid userId) { }
}
