using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using DeepPace.Application.Interfaces;

namespace DeepPace.Infrastructure.Services;

/// <summary>
/// Thread-safe, size-bounded in-process cache backed by <see cref="IMemoryCache"/>.
/// Uses lock-free monotonic generation counters per logical group so group invalidation
/// is O(1) with zero CancellationTokenSource allocations or disposal churn.
/// </summary>
public sealed class HotPathCache : IHotPathCache, IDisposable
{
    public const long DefaultSizeLimit = 2048;

    private readonly MemoryCache _cache;
    private readonly ConcurrentDictionary<string, long> _groupVersions = new(StringComparer.Ordinal);
    private bool _disposed;

    public HotPathCache(long sizeLimit = DefaultSizeLimit)
    {
        _cache = new MemoryCache(new MemoryCacheOptions
        {
            SizeLimit = sizeLimit,
            CompactionPercentage = 0.25,
            ExpirationScanFrequency = TimeSpan.FromMinutes(1)
        });
    }

    public bool TryGetValue<T>(string key, out T? value, string? group = null)
    {
        var effectiveKey = BuildKey(key, group);
        return _cache.TryGetValue(effectiveKey, out value);
    }

    public void Set<T>(string key, T value, TimeSpan absoluteExpiration, long size = 1, string? group = null)
    {
        var effectiveKey = BuildKey(key, group);
        var options = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = absoluteExpiration,
            Size = Math.Max(1, size)
        };
        _cache.Set(effectiveKey, value, options);
    }

    public void Remove(string key, string? group = null)
    {
        var effectiveKey = BuildKey(key, group);
        _cache.Remove(effectiveKey);
    }

    public void InvalidateGroup(string group)
    {
        if (string.IsNullOrEmpty(group)) return;
        _groupVersions.AddOrUpdate(group, 1, static (_, current) => current + 1);
    }

    private string BuildKey(string key, string? group)
    {
        if (string.IsNullOrEmpty(group)) return key;
        var version = _groupVersions.GetOrAdd(group, 0);
        return $"{group}:v{version}:{key}";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cache.Dispose();
    }
}
