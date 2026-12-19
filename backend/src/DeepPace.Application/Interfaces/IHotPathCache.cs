namespace DeepPace.Application.Interfaces;

/// <summary>
/// Size-bounded in-process cache abstraction for hot read paths and short-TTL
/// security verification metadata. Supports explicit key and prefix invalidation
/// without requiring an external cache container.
/// </summary>
public interface IHotPathCache
{
    bool TryGetValue<T>(string key, out T? value, string? group = null);

    void Set<T>(string key, T value, TimeSpan absoluteExpiration, long size = 1, string? group = null);

    void Remove(string key, string? group = null);

    void InvalidateGroup(string group);
}

public static class HotPathCacheGroups
{
    public const string CatalogPublished = "catalog:published";
    public const string CategoriesPublic = "categories:public";
    public const string InsightsPublic = "insights:public";
    public const string TermExplanations = "terms:explained";
    public const string Embeddings = "embeddings:query";
}
