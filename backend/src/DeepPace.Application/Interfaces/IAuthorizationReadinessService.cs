namespace DeepPace.Application.Interfaces;

public interface IAuthorizationReadinessService
{
    Task<AuthorizationReadinessStatus> GetReadinessAsync(CancellationToken ct = default);

    /// <summary>
    /// Immediately evicts cached readiness state after initialization or schema changes.
    /// Safe no-op for non-caching implementations.
    /// </summary>
    void Invalidate() { }

    /// <summary>
    /// Performs an uncached live readiness check (used by /health probes and startup checks).
    /// </summary>
    Task<AuthorizationReadinessStatus> GetReadinessUncachedAsync(CancellationToken ct = default) => GetReadinessAsync(ct);
}

public record AuthorizationReadinessStatus(
    bool IsReady,
    bool IsDatabaseConnected,
    bool HasRequiredSchemaAndRoles,
    bool IsInitialized,
    string? FailureReason = null);
