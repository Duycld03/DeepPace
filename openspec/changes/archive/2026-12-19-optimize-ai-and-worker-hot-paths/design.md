# Design

## Context

See `proposal.md` for motivation and scope. Phase 1 introduced `IHotPathCache` (`HotPathCache`, `SizeLimit = 2048`) inside the single backend container under `docker-compose.1gb.yml`. Phase 2 reuses the same bounded cache (zero new containers) to accelerate AI/embedding/buffer/metadata hot paths and eliminate concurrency hazards during PDF ingestion.

## Goals / Non-Goals

**Goals:**
- Serve repeated term explanations in `<1 ms` with 0 DB round-trips and 0 Gemini calls via Tier 0 cache.
- Coalesce concurrent identical term and short-query embedding misses (singleflight).
- Avoid fetching `vector(768)` embeddings during exact/semantic term cache reads and look-ahead buffer checks.
- Prevent concurrent `DbContext` misuse and excessive DB writes during PDF ingestion progress updates.
- Make `npm run typecheck` pass with zero errors in Pinia stores.

**Non-Goals:**
- Replacing the locally bundled `onnxruntime-web` `ort-wasm-simd-threaded.asyncify.wasm` (`25.62 MB`) with an unpinned dev-version CDN URL (`1.31.0-dev.20260914-8d85527a0`). Revisit once `@huggingface/transformers` ships a stable pinned release matching the desired WASM build.
- Adding external queues or distributed caches.
- Changing existing API payloads or removing `HitCount` increments on DB cache hits (asserted by `EmbeddingAndSemanticCacheTests`).

## Decisions

### 1. Tier 0 + Narrow Tier 1/2 + Singleflight in `TermExplanationService`
- **Choice**:
  - Maintain a static-free per-singleton/instance? Wait: `TermExplanationService` is registered `Scoped`, so the singleflight map MUST be `private static readonly ConcurrentDictionary<string, Lazy<Task<Result<TermExplanationResult>>>> InFlight = new(StringComparer.Ordinal);` (wait: make sure tests with separate in-memory SQLite DBs don't collide by scoping the singleflight key to the service or removing immediately on completion + using instance/static key only when `_cache != null`!). Even cleaner: put the singleflight coalescing inside a **singleton** or tie the singleflight key to `_cache` (`ConditionalWeakTable<IHotPathCache, ConcurrentDictionary<...>>`)! That gives **true cross-request coalescing in production** (all requests share the singleton `IHotPathCache`) AND **zero cross-test interference** in parallel xUnit tests!
  - Use `IHotPathCache` with `HotPathCacheGroups.TermExplanations` (`"terms:explained"`), TTL 30 minutes, `size: 1`.
  - Tier 1 DB lookup uses `.AsNoTracking().Select(t => new { t.Id, t.ExplanationText })` (no `Embedding` `vector(768)` loaded!). When incrementing `HitCount`, use `ExecuteUpdateAsync` on relational Npgsql or lightweight attach/load fallback on SQLite.
  - Tier 2 semantic lookup projects `{ t.Id, t.Term, t.ExplanationText, Distance }` (no `Embedding` returned over the wire!).
  - Do **not** cache failure results (`AiService.Unavailable`) in Tier 0.

### 2. Hashed Short-Query Cache + Singleflight in `GeminiEmbeddingService`
- **Choice**: Cache embeddings strictly when `cleanText.Length <= 512` (term lookups and short search queries), keyed by `emb:{SHA256Hex(model + "|" + cleanText)}`, TTL 30 minutes, `size: 4` (accounts for ~3 KB `float[768]` vector so max ~512 cached vectors fit well inside `SizeLimit = 2048` without starving auth/catalog caches!). Use `ConditionalWeakTable<IHotPathCache, ...>` for cross-request singleflight coalescing. Never cache mock fallback errors or API failures.

### 3. `LookAheadBufferService` Narrow Projections
- **Choice**: In `PreGenerateInitialBufferAsync` and `EnsureBufferDepthAsync`, select only chunk `Id` values with `.AsNoTracking()` (and batch-check existing `InterviewQuestions` in a single `Contains(chunkId)` query instead of an N+1 loop of 3 `AnyAsync` calls!).

### 4. `GetInsightsMetaHandler` Split Public/Private Reads
- **Choice**: Cache `{ Catalog, InsightCounts }` under `HotPathCacheGroups.InsightsPublic` (key `"meta:public"`, TTL 5 minutes). Keep user library book/chapter queries uncached and `.AsNoTracking()`.

### 5. `PdfIngestionWorker` Safe Throttled Progress Reporter
- **Choice**: Replace the unawaited `new Progress<...>(_ => _ = destination.OnProgressUpdatedAsync(..., dbContext, ...))` with an internal throttled async progress queue/gate (`SemaphoreSlim(1, 1)` + `lastReportedPct` delta `>= 5` or `100%`) that creates its own `IServiceScope` and `IDeepPaceDbContext` per persisted progress update — guaranteeing zero concurrent `DbContext` access and far fewer DB writes.

### 6. Pre-existing `TS2454` Fixes & WASM MIME Verification
- **Choice**: Initialize `let request: Promise<...> | undefined` before assigning in `useDailyFocusStore.ts` and `useKnowledgeGraphStore.ts` so `finally` safely compares without TS2454. Add explicit `.wasm` `types` check note (standard `mime.types` in `nginx:alpine` already maps `application/wasm`, and `gzip_types` already includes `application/wasm`).

## Risks / Trade-offs

- **[Risk] Singleflight caller cancels its `CancellationToken`, aborting shared work for another waiter** → Mitigation: Pass `CancellationToken.None` only if safe? No — better: execute shared fetch with a linked timeout or let the first caller's token cancel cleanly, wait: in ASP.NET Core, `TermExplanationService` HTTP client already has a 30s timeout, and if we pass `CancellationToken.None` for the coalesced inner call (bounded by the 30s `HttpClient.Timeout`), a single client tab closing won't abort another waiting user's request! While each waiter awaits `.WaitAsync(cancellationToken)` so *its own* cancellation returns immediately! That's textbook production singleflight.
- **[Risk] Embedding vectors consume RAM inside `HotPathCache`** → Mitigation: Short-query cap (`<= 512` chars), SHA-256 hash keys (no raw query strings), and `size: 4` weight under `SizeLimit = 2048` cap worst-case embedding memory at ~1.5 MB!
