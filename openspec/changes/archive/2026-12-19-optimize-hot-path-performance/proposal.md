# Proposal

## Why

DeepPace runs on a tightly constrained 1 GB RAM production profile (`docker-compose.1gb.yml`: 200 MB `.NET` heap cap, 112 MB `Node` heap cap, 128 MB PostgreSQL `shared_buffers`), yet its hottest request paths currently perform zero server-side caching, run redundant database round-trips on every authenticated and administrative request, over-fetch full text and `vector(768)` embeddings during graph/dashboard reads, eagerly bundle 22 Shiki languages on the client, and route static assets/SSR for authenticated routes through the 150 MB Node Nitro server. Eliminating this overhead cuts hot-path latency toward sub-10 ms, lowers memory/GC pressure on the 1 GB host, and significantly shrinks initial frontend payloads without adding any new containers or infrastructure cost.

## What Changes

- **Stage 1 — Backend In-Process Caching, Session Authority & Readiness**
  - Introduce a size-bounded `IMemoryCache` configuration tuned for the 200 MB `.NET` heap cap (zero external containers such as Redis).
  - Optimize `AccountSessionAuthority.ValidateSessionAsync` to query only narrow projection fields (`Status`, `AuthenticationVersion`, `RoleId`) and cache session validity briefly (30–60s TTL) with immediate invalidation on every auth/account mutation (suspend, reactivate, revoke sessions, assign role, password change, authorization initialization).
  - Cache `AuthorizationReadinessService.GetReadinessAsync` (5m TTL, invalidated on authorization initialization and role/category schema mutations) so `/api/v1/admin/*` requests stop running 6 sequential DB queries per call. Preserve `Cache-Control: no-store` HTTP headers and DB-backed transactional rechecks inside `AdministrativeUnitOfWork`.
  - Add bounded in-process caching with explicit invalidation for shared read-only hot data (published catalog documents, document categories, and public tech insights listing).
- **Stage 2 — EF Core Projections, Database Indexes & Response Compression**
  - Replace over-fetching `.Include(b => b.Chunks)` / `.Include(d => d.Slices)` reads in hot query handlers (`GetKnowledgeGraphQueryHandler`, `GetTodayFocusHandler`, and related read-only queries) with narrow `.Select(...)` projections that exclude large text/HTML payloads and `vector(768)` embeddings unless explicitly needed.
  - Ensure read-only queries use `.AsNoTracking()`.
  - Optimize `GetBooksHandler` search filtering (`ILike` instead of `ToLower().Contains(...)`) and add targeted PostgreSQL indexes where justified (e.g., `pg_trgm` or composite indexes where missing, avoiding touching HNSW vector columns during non-vector reads).
  - Enable ASP.NET Core response compression (Brotli/Gzip) for JSON payloads when not already compressed upstream.
- **Stage 3 — Frontend Hybrid SSR/SPA, Lazy Shiki/Chunks & Nginx Static Delivery**
  - Configure Nuxt `routeRules` to keep SSR on public/SEO routes (`/login`, `/`, sitemap/robots) while switching authenticated and admin routes to client-side rendering (`ssr: false`) to reduce TTFB and Node SSR RAM/CPU usage.
  - Refactor `shikiHighlighter.ts` from eager `createHighlighter` loading 22 languages to `createHighlighterCore` with on-demand language loading so the initial client bundle shrinks dramatically.
  - Ensure heavy libraries (`cytoscape`, `3d-force-graph`/`three`, `@huggingface/transformers` WASM) remain strictly isolated to their routes/workers and do not bloat initial chunks.
  - Tune `nginx/nginx.conf` caching/compression and static delivery headers (preserving COOP/COEP/CORP isolation on `/read/**` and `/_nuxt/**`, and `Cache-Control: public, max-age=31536000, immutable` on build-hashed assets).
  - Add a reproducible local benchmark script (`scripts/benchmark-hot-paths.sh` or `.mjs`) to measure Before/After latency, query counts, bundle sizes, and container RSS.

## Capabilities

### New Capabilities
- `hot-path-performance`: Defines bounded in-process caching with mutation-triggered invalidation, narrow database projections excluding vector embeddings on non-vector reads, hybrid SSR/SPA routing boundaries, on-demand syntax highlighting loading, and reproducible Before/After performance verification constraints for DeepPace's 1 GB RAM deployment profile.

### Modified Capabilities
- `role-authorization`: Preserves current authorization authority invariants while explicitly permitting bounded short-TTL in-process caching of session-version/readiness verification when paired with immediate invalidation on security-relevant mutations and unchanged transactional DB rechecks for mutation admission.

## Impact

- **Backend (`backend/src/DeepPace.Api`, `DeepPace.Application`, `DeepPace.Infrastructure`)**: `Program.cs`, `DependencyInjection.cs`, `AccountSessionAuthority.cs`, `AuthorizationReadinessService.cs`, auth/admin mutation handlers (cache invalidation hooks), `GetKnowledgeGraphQueryHandler.cs`, `GetTodayFocusHandler.cs`, `GetBooksHandler.cs`, and targeted catalog/library read handlers; optional EF Core migration for new non-vector indexes.
- **Frontend (`frontend/`)**: `nuxt.config.ts`, `app/utils/shikiHighlighter.ts`, `app/components/common/ShikiCodeBlock.vue` (if async loading contract changes), and bundle verification tests.
- **Infrastructure (`nginx/nginx.conf`, `scripts/`)**: Nginx caching/proxy tuning (no new containers in `docker-compose.1gb.yml`), local benchmark script.
- **Verification**: `dotnet test`, `npm test`, `npm run build` (Before/After bundle report), Playwright Desktop + Mobile screenshots, and Before/After hot-path benchmark output.
