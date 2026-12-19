# Design

## Context

See `proposal.md` for motivation and scope. The production host runs `docker-compose.1gb.yml` (single backend container with `DOTNET_GCHeapHardLimit=201326592`, single Nuxt Nitro frontend container with `NODE_OPTIONS=--max-old-space-size=112`, PostgreSQL 17 + pgvector with `shared_buffers=128MB`, and Nginx). Because there is exactly one backend instance, in-process `IMemoryCache` with bounded `SizeLimit` and immediate invalidation gives Redis-like hot-path latency (<1 ms) with zero extra container RAM overhead.

## Goals / Non-Goals

**Goals:**
- Reduce hot-path API overhead (JWT validation, admin readiness, catalog/category/insights reads) to sub-millisecond cache hits while preserving immediate revocation semantics.
- Eliminate over-fetching of large text and `vector(768)` columns in non-vector reads (`GetKnowledgeGraphQueryHandler`, `GetTodayFocusHandler`, `GetBooksHandler`).
- Add targeted response compression (Brotli/Gzip) on JSON APIs and verify index-friendly search patterns.
- Cut initial frontend JS payload and Node SSR memory/CPU pressure via hybrid `routeRules` (`ssr: false` on authenticated/admin routes) and on-demand `shiki/core` grammar loading.
- Provide a repeatable local benchmark script measuring Before/After latency, query counts, bundle sizes, and RAM RSS.

**Non-Goals:**
- Adding Redis, Valkey, Memcached, or any additional container to `docker-compose.1gb.yml`.
- Changing AI generation pipelines (Gemini, TTS synthesis, PDF ingestion workers, web crawler) beyond excluding unused `vector(768)` columns from read projections.
- Weakening auth revocation guarantees or caching HTTP admin responses (`Cache-Control: no-store` stays enforced).
- Breaking `COOP`/`COEP`/`CORP` cross-origin isolation on `/read/**` and `/_nuxt/**`.

## Decisions

### 1. Bounded `IMemoryCache` with explicit invalidation helper (`IHotPathCache` / `IMemoryCache`)
- **Choice**: Register `services.AddMemoryCache(o => { o.SizeLimit = 2048; o.CompactionPercentage = 0.25; })` (each entry specifies explicit `Size = 1` or payload-weighted size) and expose narrow invalidation methods on `IAccountSessionAuthority.InvalidateUser(Guid userId)` and `IAuthorizationReadinessService.Invalidate()`.
- **Rationale**: Single-instance deployment makes in-process cache deterministic, zero-serialization, and GC-light. `SizeLimit` ensures unbounded keys cannot trigger OOM under the 200 MB heap cap.
- **Alternatives considered**: Redis/Valkey (rejected: adds container RAM on a 1 GB host); ASP.NET `OutputCache` alone (rejected: cannot invalidate individual JWT session versions or run inside `OnTokenValidated`).

### 2. Narrow Session Authority Cache + Immediate Invalidation
- **Choice**: `AccountSessionAuthority.ValidateSessionAsync` selects only `{ u.Id, u.Status, u.AuthenticationVersion, u.RoleId, u.IsDeleted }` with `AsNoTracking()`, caches valid results for 45 seconds keyed by `session:{userId}`, and does **not** cache `Unavailable` outcomes (never masks DB outages). Eviction is called right after every mutation affecting `Status`, `AuthenticationVersion`, `RoleId`, or password hash (`AdminSuspendUserHandler`, `AdminReactivateUserHandler`, `AdminRevokeUserSessionsHandler`, `AdminAssignRoleHandler`, `AuthorizationInitializationService`, `UserEndpoints` password change, `AuthEndpoints` password reset/update).
- **Rationale**: Wait—check `OnTokenValidated` in `Program.cs`! It only checks `Status == AccountAuthorityStatus.Valid` (doesn't need full `User` entity), and `AdministrativeUnitOfWork` always reloads actor inside the DB transaction anyway.
- **Note on tests/DI**: Keep `AccountAuthorityResult` API backwards-compatible; return a minimal `User` snapshot or nullable metadata safely if any caller inspects `result.User` (let's check all callers of `ValidateSessionAsync` before editing!).

### 3. Readiness Cache (5 minutes) — Healthy/Initialized Only
- **Choice**: `AuthorizationReadinessService.GetReadinessAsync` caches successful `IsReady && HasRequiredSchemaAndRoles` results for 5 minutes when `IsInitialized == true`, and for 30 seconds when `IsReady && !IsInitialized` (so initialization completes promptly even out-of-band). Errors/unavailable statuses are never cached. `AuthorizationInitializationService` calls `Invalidate()` after committing.
- **Rationale**: Replaces 6 sequential PostgreSQL round-trips per `/api/v1/admin/*` request with a ~100 ns memory lookup.

### 4. Read-Only Projections Excluding `vector(768)`
- **Choice**: In `GetKnowledgeGraphQueryHandler`, project `DocumentChunk` rows to lightweight metadata records (`Id`, `DocumentBookId`, `ChunkOrder`, `Title`, `Summary`, `Tags`, `CreatedAt`) without `Content` or `Embedding`, and filter only referenced chunks directly in SQL or via minimal dictionary. In `GetTodayFocusHandler`, add `.AsNoTracking()` on read-only book/pacer/streak fetches when not mutating them. In `GetBooksHandler`, replace `b.Title.ToLower().Contains(search)` with `EF.Functions.ILike(b.Title, $"%{escaped}%")` and `pg_trgm` readiness consideration (without forcing destructive schema drops).
- **Rationale**: On a 200 MB heap, avoiding `vector(768)` (~3 KB float array per chunk + EF materialization) and full markdown blobs eliminates the single largest transient allocation spike.

### 5. ASP.NET Core Response Compression + Kestrel/Nginx Alignment
- **Choice**: Register `AddResponseCompression` with Brotli (`CompressionLevel.Fastest`) and Gzip for JSON/text MIME types (disabled for already-compressed binary/audio/WASM) in `Program.cs`. Keep Nginx gzip enabled for proxied responses.
- **Rationale**: Smaller JSON payloads over Cloudflare/Nginx and direct local clients; `Fastest` avoids CPU spikes on the small VM.

### 6. Frontend Hybrid SSR/SPA via Nuxt `routeRules`
- **Choice**: Keep SSR enabled for `/login`, `/register`, `/forgot-password`, `/reset-password`, `/`, and `/showcase`. Set `ssr: false` for authenticated workspace routes (`/today`, `/library`, `/read/**`, `/graph`, `/roadmap`, `/review`, `/quiz`, `/insights`, `/notes`, `/settings`, `/profile`, `/admin/**`).
- **Rationale**: These routes are already gated by `auth.global.ts` behind JWT/refresh cookies; skipping SSR eliminates redundant Node server renders and hydration mismatches while drastically lowering Node memory churn. Preserve all existing `COOP`/`COEP`/`CORP` headers on `/read/**` and `/_nuxt/**`.

### 7. Shiki On-Demand Core Loading
- **Choice**: Refactor `frontend/app/utils/shikiHighlighter.ts` to use `createHighlighterCore` with `createJavaScriptRegexEngine` (or `shiki/engine/oniguruma` lazy wasm — prefer `createJavaScriptRegexEngine` to avoid shipping an extra WASM binary!) and dynamic `import('shiki/langs/<lang>.mjs')` + `import('shiki/themes/vitesse-dark.mjs')` / `vitesse-light.mjs` on demand. Maintain the exported function signatures (`getShikiHighlighter`, `getHighlighterSync`, `normalizeLanguage`, etc.) so callers stay compatible.
- **Rationale**: Eliminates eager bundling of 22 TextMate grammars and Shiki WASM into a massive chunk, cutting initial JS payload significantly.

## Risks / Trade-offs

- **[Risk] Stale cache on out-of-band DB modification** → Mitigation: Short safety TTLs (45s for session authority, 5m for readiness/catalog) ensure automatic convergence even if SQL runs outside the API.
- **[Risk] Cache entry invalidation missed on a mutation handler** → Mitigation: Every mutation call site identified via `rg` is wired explicitly in Stage 1 and covered by unit tests verifying eviction on revoke/suspend/role-change/password-change.
- **[Risk] `createJavaScriptRegexEngine` edge cases on rare grammar regexes** → Mitigation: Keep graceful fallback to escaped `<pre><code>` text (existing behavior) and verify rendered code blocks via Playwright screenshots and Vitest.
- **[Risk] `ssr: false` on authenticated routes affecting direct reload behavior** → Mitigation: Verify `auth.global.ts` client-side guard and token refresh flow work identically and pass Vitest + Playwright checks on Desktop and Mobile.
- **[Risk] Single `IMemoryCache` if scaled horizontally later** → Mitigation: Abstract behind `IAccountSessionAuthority` / `IAuthorizationReadinessService` / `IHotPathCache` so a future Redis backing store swaps in cleanly.
