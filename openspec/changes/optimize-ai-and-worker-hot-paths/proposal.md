# Proposal

## Why

Phase 1 eliminated redundant DB round-trips on auth/readiness/catalog reads and cut the frontend JS bundle by 60.9% (`12.29 MB → 4.81 MB`). However, DeepPace's AI term explanation, embedding generation, look-ahead buffer, insights metadata, and PDF ingestion worker still perform unnecessary DB writes on cache hits, duplicate concurrent external Gemini API calls, over-fetch `vector(768)` embeddings and full markdown chunks, fire unawaited concurrent DB updates sharing one scoped `DbContext` during PDF ingestion, and leave two pre-existing TypeScript `TS2454` errors in Pinia stores. Phase 2 closes these gaps within the same zero-new-container 1 GB RAM profile.

## What Changes

- **Backend — Term Explanation Tier 0 Cache, Narrow Projections & Singleflight**
  - Add a Tier 0 in-process cache (`IHotPathCache`, 30m TTL) in `TermExplanationService` before hitting PostgreSQL.
  - Project only required fields in Tier 1 exact DB lookup and Tier 2 semantic vector lookup (excluding `vector(768)` embedding payloads from returned rows), preserving `HitCount` updates on DB hits via `ExecuteUpdateAsync` (with SQLite compatibility fallback).
  - Add singleflight request coalescing keyed by `term:{locale}:{safeTerm}` so concurrent misses trigger a single embedding and Gemini API call.
- **Backend — Short-Query Embedding Cache & Singleflight**
  - Add bounded in-process caching (`IHotPathCache`, SHA-256 hash keys, 30m TTL) and singleflight coalescing in `GeminiEmbeddingService` strictly for short queries (`Length <= 512`) so bulk ingestion slices never evict hot cache entries.
- **Backend — Read-Only Projections, Insights Meta Public Cache & Safe PDF Progress Updates**
  - Optimize `LookAheadBufferService` (`PreGenerateInitialBufferAsync`, `EnsureBufferDepthAsync`) to use `.AsNoTracking()` and `Id`-only projections instead of loading full text and `vector(768)` embeddings.
  - Cache the public `catalog` + `insightCounts` segment in `GetInsightsMetaHandler` via `IHotPathCache` (zero per-user leakage) and invalidate `HotPathCacheGroups.InsightsPublic` / `CategoriesPublic` consistently.
  - Fix `PdfIngestionWorker` progress reporting so callbacks throttle DB writes (only every ≥5% delta or completion) and use a dedicated scope/DbContext instead of concurrent fire-and-forget writes on the worker's scoped `DbContext`.
- **Frontend & Delivery Hygiene**
  - Fix the two pre-existing `TS2454` errors in `useDailyFocusStore.ts` and `useKnowledgeGraphStore.ts` so `npm run typecheck` passes cleanly.
  - Keep `onnxruntime-web` WASM locally served reliably (avoiding risky unpinned dev-version CDN URLs) and ensure Nginx explicitly serves `.wasm` with `application/wasm` MIME type and immutable caching under `/_nuxt/`.

## Capabilities

### New Capabilities
- `ai-and-worker-performance`: Defines Tier 0 in-process term/embedding caching with singleflight coalescing, narrow projections excluding `vector(768)` on AI/buffer lookups, throttled scope-isolated PDF ingestion progress persistence, and clean TypeScript store request-coalescing behavior.

### Modified Capabilities
None. Existing observable API contracts (including `HitCount` increments on DB cache hits and per-user data isolation) are preserved.

## Impact

- **Backend**: `TermExplanationService.cs`, `GeminiEmbeddingService.cs`, `LookAheadBufferService.cs`, `GetInsightsMetaHandler.cs`, `PdfIngestionWorker.cs`, plus targeted unit tests.
- **Frontend**: `app/stores/useDailyFocusStore.ts`, `app/stores/useKnowledgeGraphStore.ts`.
- **Ops**: `nginx/nginx.conf` (verify `application/wasm` streaming MIME type), OpenSpec artifacts.
