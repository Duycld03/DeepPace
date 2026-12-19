using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pgvector.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using DeepPace.Application.Common;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Entities;

namespace DeepPace.Infrastructure.Services;

public class TermExplanationService : ITermExplanationService
{
    public static readonly TimeSpan Tier0CacheTtl = TimeSpan.FromMinutes(30);

    // Keyed by the shared IHotPathCache singleton so concurrent HTTP requests coalesce
    // while isolated unit-test instances never contend with one another.
    private static readonly ConditionalWeakTable<
        IHotPathCache,
        ConcurrentDictionary<string, Lazy<Task<Result<TermExplanationResult>>>>> InFlightByCache = new();

    private readonly IDeepPaceDbContext _dbContext;
    private readonly IEmbeddingService _embeddingService;
    private readonly HttpClient _httpClient;
    private readonly string? _apiKey;
    private readonly string? _model;
    private readonly ILogger<TermExplanationService> _logger;
    private readonly IHotPathCache? _cache;

    public TermExplanationService(
        IDeepPaceDbContext dbContext,
        IEmbeddingService embeddingService,
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<TermExplanationService> logger,
        IHotPathCache? cache = null)
    {
        _dbContext = dbContext;
        _embeddingService = embeddingService;
        _httpClient = httpClient;
        _logger = logger;
        _apiKey = configuration["Gemini:ApiKey"];
        _model = configuration["Gemini:Model"];
        _cache = cache;
    }

    public async Task<Result<TermExplanationResult>> ExplainTermAsync(
        string term,
        string contextLabel,
        string context,
        string locale = "en",
        CancellationToken cancellationToken = default)
    {
        var trimmed = term.Trim();
        var safeTerm = (trimmed.Length > 200 ? trimmed[..200] : trimmed).ToLowerInvariant();
        var safeContextLabel = contextLabel == null ? string.Empty : (contextLabel.Length > 255 ? contextLabel[..255] : contextLabel).Trim();
        var cacheKey = $"{locale}:{safeTerm}";

        // 0. Tier 0: Bounded in-process cache (<0.01ms, zero DB/AI calls)
        if (_cache != null && _cache.TryGetValue<string>(cacheKey, out var memoryExplanation, HotPathCacheGroups.TermExplanations)
            && !string.IsNullOrWhiteSpace(memoryExplanation))
        {
            return new TermExplanationResult(memoryExplanation, true);
        }

        // Singleflight coalescing across concurrent requests sharing the same cache instance.
        if (_cache != null)
        {
            var inFlight = InFlightByCache.GetOrCreateValue(_cache);
            Lazy<Task<Result<TermExplanationResult>>>? created = null;
            var lazy = inFlight.GetOrAdd(cacheKey, cacheKeyParam =>
            {
                created = new Lazy<Task<Result<TermExplanationResult>>>(
                    () =>
                    {
                        var inner = ResolveAndCacheTermAsync(term, safeTerm, safeContextLabel, context, locale, cacheKeyParam, CancellationToken.None);
                        _ = inner.ContinueWith(
                            _ =>
                            {
                                if (created != null)
                                {
                                    inFlight.TryRemove(new KeyValuePair<string, Lazy<Task<Result<TermExplanationResult>>>>(cacheKeyParam, created));
                                }
                            },
                            CancellationToken.None,
                            TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default);
                        return inner;
                    },
                    LazyThreadSafetyMode.ExecutionAndPublication);
                return created;
            });

            return await lazy.Value.WaitAsync(cancellationToken);
        }

        return await ResolveAndCacheTermAsync(term, safeTerm, safeContextLabel, context, locale, cacheKey, cancellationToken);
    }

    private async Task<Result<TermExplanationResult>> ResolveAndCacheTermAsync(
        string term,
        string safeTerm,
        string safeContextLabel,
        string context,
        string locale,
        string cacheKey,
        CancellationToken cancellationToken)
    {
        // Re-check Tier 0 in case a sibling coalesced call just populated it.
        if (_cache != null && _cache.TryGetValue<string>(cacheKey, out var warmExplanation, HotPathCacheGroups.TermExplanations)
            && !string.IsNullOrWhiteSpace(warmExplanation))
        {
            return new TermExplanationResult(warmExplanation, true);
        }

        // 1. Tier 1: Exact DB cache with narrow projection (skips vector(768) Embedding column)
        var exactHit = await _dbContext.TermExplanationCaches
            .AsNoTracking()
            .Where(t => t.Term == safeTerm && t.Locale == locale)
            .Select(t => new { t.Id, t.ExplanationText })
            .FirstOrDefaultAsync(cancellationToken);

        if (exactHit != null)
        {
            await IncrementHitCountAsync(exactHit.Id, cancellationToken);
            _cache?.Set(cacheKey, exactHit.ExplanationText, Tier0CacheTtl, size: 1, group: HotPathCacheGroups.TermExplanations);
            _logger.LogInformation("Term '{Term}' returned from exact cache.", term);
            return new TermExplanationResult(exactHit.ExplanationText, true);
        }

        // 2. Tier 2: Semantic Vector Cache via pgvector HNSW Index (narrow projection excludes Embedding)
        Pgvector.Vector? termVector = null;
        var embeddingResult = await _embeddingService.GenerateEmbeddingAsync($"[{safeContextLabel}] {safeTerm}", cancellationToken);
        if (embeddingResult.IsSuccess)
        {
            try
            {
                termVector = embeddingResult.Value;
                var semanticMatch = await _dbContext.TermExplanationCaches
                    .AsNoTracking()
                    .Where(t => t.Locale == locale && t.Embedding != null)
                    .OrderBy(t => t.Embedding!.CosineDistance(termVector))
                    .Select(t => new
                    {
                        t.Id,
                        t.Term,
                        t.ExplanationText,
                        Distance = t.Embedding!.CosineDistance(termVector)
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                // Cosine distance <= 0.08 represents >= 92% semantic similarity
                if (semanticMatch != null && semanticMatch.Distance <= 0.08)
                {
                    await IncrementHitCountAsync(semanticMatch.Id, cancellationToken);
                    _cache?.Set(cacheKey, semanticMatch.ExplanationText, Tier0CacheTtl, size: 1, group: HotPathCacheGroups.TermExplanations);
                    _logger.LogInformation(
                        "Term '{Term}' returned from semantic cache matching '{MatchedTerm}' (distance: {Distance:F4})",
                        term, semanticMatch.Term, semanticMatch.Distance);
                    return new TermExplanationResult(semanticMatch.ExplanationText, true);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Fallback for providers that don't support pgvector (e.g. SQLite unit test provider)
            }
        }

        // 3. Tier 3: Full Cache Miss - Generate via Gemini Flash
        string explanation = string.Empty;
        bool isLlmGenerated = false;

        if (!string.IsNullOrWhiteSpace(_apiKey) && !string.IsNullOrWhiteSpace(_model))
        {
            try
            {
                var prompt = $@"
Explain the technical term '{term}' in the context of '{safeContextLabel}'.
Surrounding text context: ""{context}""
Target language: {locale}
Provide a concise, crystal-clear 2-sentence explanation suitable for a Senior Engineer popup tooltip.
";

                var requestBody = new
                {
                    contents = new[]
                    {
                        new { parts = new[] { new { text = prompt } } }
                    }
                };

                var url = $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent";
                var jsonPayload = JsonSerializer.Serialize(requestBody);
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json")
                };
                request.Headers.Add("x-goog-api-key", _apiKey);

                var response = await _httpClient.SendAsync(request, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
                    using var doc = JsonDocument.Parse(responseJson);
                    if (doc.RootElement.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
                    {
                        var parts = candidates[0].GetProperty("content").GetProperty("parts");
                        foreach (var part in parts.EnumerateArray())
                        {
                            if (part.TryGetProperty("text", out var textProp))
                            {
                                var t = textProp.GetString();
                                if (!string.IsNullOrWhiteSpace(t))
                                {
                                    explanation = t.Trim();
                                    isLlmGenerated = true;
                                    break;
                                }
                            }
                        }
                    }
                }
                else
                {
                    var errBody = await response.Content.ReadAsStringAsync(cancellationToken);
                    _logger.LogWarning("Gemini API call returned status {Status}: {Error}", response.StatusCode, errBody);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Gemini API error during term explanation. Using fallback.");
            }
        }

        if (!isLlmGenerated || string.IsNullOrWhiteSpace(explanation))
        {
            _logger.LogError("Gemini API call failed for term '{Term}'.", term);
            return Result<TermExplanationResult>.Failure(Error.Custom("AiService.Unavailable", "AI term explanation is temporarily unavailable. Please try again later."));
        }

        // 4. Save to DB Cache with Vector Embedding (Non-blocking resilience)
        try
        {
            if (termVector == null)
            {
                var embRes = await _embeddingService.GenerateEmbeddingAsync($"[{safeContextLabel}] {safeTerm}", cancellationToken);
                if (embRes.IsSuccess)
                {
                    termVector = embRes.Value;
                }
            }

            var newCache = new TermExplanationCache
            {
                Term = safeTerm,
                ContextLabel = safeContextLabel,
                Locale = locale,
                ExplanationText = explanation,
                Embedding = termVector,
                HitCount = 1
            };

            await _dbContext.TermExplanationCaches.AddAsync(newCache, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to cache term explanation for '{Term}'. Returning generated result to client.", safeTerm);
        }

        // Populate Tier 0 cache only on successful LLM generation.
        _cache?.Set(cacheKey, explanation, Tier0CacheTtl, size: 1, group: HotPathCacheGroups.TermExplanations);
        return new TermExplanationResult(explanation, false);
    }

    private async Task IncrementHitCountAsync(Guid cacheId, CancellationToken cancellationToken)
    {
        if (_dbContext is DbContext efContext
            && efContext.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
        {
            var now = DateTimeOffset.UtcNow;
            await _dbContext.TermExplanationCaches
                .Where(t => t.Id == cacheId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(t => t.HitCount, t => t.HitCount + 1)
                        .SetProperty(t => t.UpdatedAt, now),
                    cancellationToken);
            return;
        }

        var entity = await _dbContext.TermExplanationCaches.FirstOrDefaultAsync(t => t.Id == cacheId, cancellationToken);
        if (entity != null)
        {
            entity.IncrementHit();
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
