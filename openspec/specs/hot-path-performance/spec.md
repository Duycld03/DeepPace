# hot-path-performance Specification

## Purpose

Defines performance, bounded in-process caching, narrow data projection, hybrid SSR/SPA rendering, and on-demand asset loading contracts for DeepPace operating within the 1 GB RAM production profile.

## Requirements

### Requirement: Bounded in-process hot-path caching
The backend SHALL use a size-bounded in-process cache without adding external cache containers, with explicit TTLs and immediate invalidation on security-relevant or content-mutating operations.

#### Scenario: Cache serves repeated read-only catalog and insights requests
- **WHEN** multiple clients request the same published catalog list, category list, or public insights page within the TTL window
- **THEN** subsequent requests are served from the in-process cache without repeating database queries
- **AND** any publish, hide, create, update, or delete mutation immediately invalidates the affected cache entries.

#### Scenario: Cache respects bounded memory limits
- **WHEN** the backend runs under the 1 GB RAM profile
- **THEN** the in-process cache enforces a configured size limit so cached entries cannot exhaust the `.NET` heap cap.

### Requirement: Narrow database projections on non-vector reads
Hot read-only API handlers SHALL execute without entity change tracking and SHALL project only the fields required by the response, excluding `vector(768)` embeddings and unused full-text payloads.

#### Scenario: Knowledge graph query excludes chunk content and embeddings
- **WHEN** an authenticated user requests the knowledge graph
- **THEN** the query loads only chunk metadata and references required to build nodes and edges
- **AND** it does not load full chunk text or `vector(768)` embedding columns into application memory.

#### Scenario: Library search uses index-friendly case-insensitive matching
- **WHEN** a user filters books by search text
- **THEN** the query avoids applying `LOWER()` directly on unindexed columns that prevent index utilization.

### Requirement: Hybrid SSR and client-side rendering boundaries
The frontend SHALL keep SSR enabled for public and SEO-sensitive routes while using client-side rendering for authenticated workspace and administrative routes.

#### Scenario: Public login route remains server-rendered
- **WHEN** a visitor or crawler requests `/login`
- **THEN** the frontend returns server-rendered HTML with SEO metadata intact.

#### Scenario: Authenticated workspace routes avoid per-request SSR overhead
- **WHEN** an authenticated user loads `/today`, `/library`, `/graph`, `/read/**`, or `/admin/**`
- **THEN** the route renders client-side without executing full page SSR inside the 150 MB Node container.

### Requirement: On-demand syntax highlighting and isolated heavy assets
Syntax highlighting SHALL load language grammars on demand rather than eagerly bundling every supported language into the initial client chunk, and heavy route-specific libraries SHALL remain isolated from initial entry bundles.

#### Scenario: Initial page load avoids bundling all 22 syntax languages
- **WHEN** the frontend production bundle is built
- **THEN** syntax highlighting initializes through the core runtime and loads language grammars dynamically only when a code block requests them.

#### Scenario: Reader cross-origin isolation remains intact
- **WHEN** a user navigates to `/read/**` or fetches `/_nuxt/**` assets
- **THEN** Nginx and Nuxt preserve `COOP`, `COEP`, `CORP`, and long-lived immutable cache headers on build-hashed assets.
