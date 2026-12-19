# Tasks

## 1. Backend — Term Explanation & Embedding Optimization

- [x] 1.1 Add `TermExplanations` and `Embeddings` group constants to `IHotPathCache.cs` and implement Tier 0 cache, narrow Tier 1/2 projections (excluding `vector(768)` payloads), preserved `HitCount` updates, and cross-request singleflight coalescing (via `ConditionalWeakTable<IHotPathCache, ...>`) in `TermExplanationService.cs`; verify existing `TermExplanationServiceTests` and `EmbeddingAndSemanticCacheTests` pass.
- [x] 1.2 Add SHA-256 short-query (`<= 512` chars) embedding caching (`size: 4`, 30m TTL) and singleflight coalescing to `GeminiEmbeddingService.cs`; verify long texts bypass cache and existing embedding tests pass.

## 2. Backend — Look-Ahead Buffer, Insights Meta & PDF Worker Hygiene

- [x] 2.1 Refactor `LookAheadBufferService.cs` (`PreGenerateInitialBufferAsync`, `EnsureBufferDepthAsync`) to use `.AsNoTracking()`, `Id`-only projections, and a single batched `InterviewQuestions` existence check; verify `dotnet build` and related tests pass.
- [x] 2.2 Cache the public `{ Catalog, InsightCounts }` segment in `GetInsightsMetaHandler.cs` under `HotPathCacheGroups.InsightsPublic` while keeping per-user suggested topics isolated; verify insights tests pass.
- [x] 2.3 Fix `PdfIngestionWorker.cs` progress callback to throttle DB updates (≥5% delta or completion) and use an isolated `IServiceScope` serialized via `SemaphoreSlim` instead of sharing the worker's `DbContext`; verify `PdfIngestionWorkerTests` pass.

## 3. Frontend — Typecheck Hygiene

- [x] 3.1 Fix pre-existing `TS2454` errors in `frontend/app/stores/useDailyFocusStore.ts` and `frontend/app/stores/useKnowledgeGraphStore.ts` and verify `npm run typecheck` exits cleanly (or reports zero TS errors).

## 4. Verification

- [x] 4.1 Add unit tests covering Tier 0 cache hits, singleflight coalescing, short-query embedding cache + long-text bypass, and `GetInsightsMetaHandler` public/private isolation in `backend/tests/DeepPace.Tests/Infrastructure/Phase2PerformanceTests.cs`.
- [x] 4.2 Run `dotnet test`, `npm test`, `npm run typecheck`, and `openspec validate optimize-ai-and-worker-hot-paths` and verify all targeted checks pass.

## Workflow follow-up

- Archive `optimize-ai-and-worker-hot-paths` alongside `optimize-hot-path-performance` after production verification.
- Revisit offloading `ort-wasm` (`25.62 MB`) to a CDN once `@huggingface/transformers` ships a stable non-dev ONNX Runtime release.
