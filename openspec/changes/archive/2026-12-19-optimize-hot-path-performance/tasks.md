# Tasks

## 1. Baseline & Benchmarking

- [x] 1.1 Record baseline frontend bundle sizes (`frontend/.output`) and check backend test status; save a reproducible benchmark script at `scripts/benchmark-hot-paths.sh` and verify it runs cleanly (`bash -n scripts/benchmark-hot-paths.sh`).

## 2. Application & Infrastructure — Bounded In-Process Cache, Auth & Readiness

- [x] 2.1 Add `IHotPathCache` abstraction in `DeepPace.Application/Interfaces/` and `InvalidateUser(Guid userId)` / `Invalidate()` invalidation methods on `IAccountSessionAuthority` and `IAuthorizationReadinessService`, then verify `dotnet build backend/src/DeepPace.Application`.
- [x] 2.2 Implement size-bounded `HotPathCache` backed by `IMemoryCache` (`SizeLimit = 2048`, `CompactionPercentage = 0.25`) and register it in `DeepPace.Infrastructure/DependencyInjection.cs`; verify unit tests cover TTL expiration, size-bounded eviction, and prefix/key invalidation.
- [x] 2.3 Optimize `AccountSessionAuthority.ValidateSessionAsync` to use narrow `AsNoTracking()` projection (`Id`, `Status`, `AuthenticationVersion`, `RoleId`) with a 45s cache TTL (never caching `Unavailable`) and immediate `InvalidateUser(userId)` eviction; verify unit tests cover valid cache hit, immediate eviction on suspend/revoke/role change, and uncached `Unavailable` status.
- [x] 2.4 Optimize `AuthorizationReadinessService.GetReadinessAsync` with 5m TTL caching for healthy initialized state (30s when ready but uninitialized, never caching failures) and `Invalidate()` eviction in `AuthorizationInitializationService`; verify unit tests confirm repeated calls bypass DB probes and failure states are not cached.
- [x] 2.5 Wire `InvalidateUser(userId)` across all auth/security mutation call sites (`AdminSuspendUserHandler`, `AdminReactivateUserHandler`, `AdminRevokeUserSessionsHandler`, `AdminAssignRoleHandler`, `AuthorizationInitializationService`, `UserEndpoints` password change, `AuthEndpoints` password reset/update) and verify all auth/admin backend tests pass.
- [x] 2.6 Add bounded in-process caching with immediate invalidation for read-only shared data (published catalog documents, document categories, public insights feed) and verify cache-hit + mutation-invalidation unit tests pass.

## 3. Application, Infrastructure & Api — EF Core Projections, Indexes & Compression

- [x] 3.1 Refactor `GetKnowledgeGraphQueryHandler` to project only required `DocumentChunk` metadata (excluding `Content` and `Embedding` `vector(768)` columns) and verify `dotnet test` knowledge graph tests pass.
- [x] 3.2 Add `.AsNoTracking()` / narrow projections on read-only paths in `GetTodayFocusHandler` and replace `b.Title.ToLower().Contains(search)` with `EF.Functions.ILike` in `GetBooksHandler`; verify related backend tests pass.
- [x] 3.3 Enable ASP.NET Core response compression (Brotli `CompressionLevel.Fastest` + Gzip) for JSON/text responses in `DeepPace.Api/Program.cs` (excluding binary/audio/WASM and preserving `Cache-Control: no-store` on admin endpoints) and verify `dotnet test` passes.

## 4. Frontend & Nginx — Hybrid SSR/SPA, Lazy Shiki & Static Delivery

- [x] 4.1 Read required frontend skills (`nuxt`, `vue`, `vue-best-practices`, `vitest`) before editing frontend code, then configure hybrid `routeRules` in `frontend/nuxt.config.ts` keeping SSR on public/SEO routes (`/`, `/login`, `/register`, `/forgot-password`, `/reset-password`, `/showcase`) and setting `ssr: false` on authenticated/admin routes while preserving COOP/COEP/CORP headers on `/read/**` and `/_nuxt/**`.
- [x] 4.2 Refactor `frontend/app/utils/shikiHighlighter.ts` from eager `createHighlighter` (22 languages) to `createHighlighterCore` with `createJavaScriptRegexEngine` and on-demand dynamic `import(...)` per language/theme, verifying code highlighting still works with graceful fallback and existing Vitest tests pass.
- [x] 4.3 Tune `nginx/nginx.conf` caching/compression headers for immutable static assets, WASM, and JSON APIs without breaking COOP/COEP/CORP isolation or rate limits, and verify config syntax validity.

## 5. Integration Verification & Before/After Report

- [x] 5.1 Run full backend test suite (`dotnet test`), frontend tests (`npm test`), frontend production build (`npm run build`), and compare Before/After bundle chunk sizes and benchmark outputs.
- [x] 5.2 Execute headless Chromium Playwright screenshots (Desktop `1440x900` and Mobile `390x844`) for modified frontend routes (`/login`, `/today` or `/showcase` code blocks) and visually verify layout/code highlighting integrity.
- [x] 5.3 Summarize Before/After measurements (bundle delta, query-count elimination, cache-hit latency, memory profile) in the final report and validate the OpenSpec change (`openspec validate optimize-hot-path-performance`).

## Workflow follow-up

- Archive the change with `openspec archive optimize-hot-path-performance` after review and deployment verification.
- Verify production `docker stats` and Nginx `urt` timings after deploying to the 1 GB VPS.
