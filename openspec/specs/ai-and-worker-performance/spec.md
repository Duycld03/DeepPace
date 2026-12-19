# ai-and-worker-performance Specification

## Purpose

Defines performance, bounded in-process caching, singleflight coalescing, narrow projection, and safe background progress-persistence contracts for DeepPace's AI services and ingestion worker inside the 1 GB RAM production profile.

## Requirements

### Requirement: Tier 0 in-process term explanation cache and singleflight coalescing
Repeated term explanations SHALL be served from a size-bounded in-process cache without database or external AI calls, and concurrent cache misses for the same normalized term and locale SHALL coalesce into a single external generation request.

#### Scenario: Repeated term lookup hits Tier 0 cache
- **WHEN** the same term and locale are requested again within the Tier 0 TTL window after a prior exact, semantic, or LLM result
- **THEN** the explanation is returned from memory without querying PostgreSQL or invoking Gemini
- **AND** cached responses preserve the exact explanation text.

#### Scenario: Concurrent uncached term lookups coalesce
- **WHEN** multiple callers simultaneously request an uncached term and locale
- **THEN** the service invokes Gemini at most once for that term/locale pair and returns the shared result to waiting callers.

### Requirement: Bounded short-query embedding cache and coalescing
The embedding service SHALL cache normalized short query embeddings (`<= 512` characters) using bounded hashed keys and coalesce concurrent identical requests, while bypassing the cache for long ingestion texts.

#### Scenario: Short query embedding is reused from memory
- **WHEN** the same short text is embedded twice within the TTL window
- **THEN** the second call returns the cached 768-D vector without issuing an HTTP request.

#### Scenario: Long ingestion text bypasses the hot cache
- **WHEN** an embedding is requested for text longer than 512 characters
- **THEN** the result is not inserted into the in-process hot-path cache, preventing eviction of hot session and catalog entries.

### Requirement: Narrow projections and safe throttled ingestion progress
Background buffer lookups SHALL exclude full chunk text and `vector(768)` embeddings when checking existence, and PDF ingestion progress callbacks SHALL throttle updates and execute inside isolated scopes rather than sharing a mutable DbContext concurrently.

#### Scenario: Look-ahead buffer checks avoid loading embeddings
- **WHEN** the look-ahead buffer scans upcoming chunks for missing questions
- **THEN** it queries only chunk identifiers without tracking entities or fetching markdown/vector payloads.

#### Scenario: PDF ingestion progress persists safely and throttled
- **WHEN** PDF extraction emits rapid progress events
- **THEN** database updates are throttled to meaningful increments (≥5% or completion) and run serially with an isolated scope so no concurrent DbContext operations occur.

### Requirement: Public insights metadata caching without user leakage
The insights metadata handler SHALL cache shared category descriptors and published insight counts independently of per-user book/chapter suggested topics.

#### Scenario: Two users receive isolated suggested topics from cached metadata
- **WHEN** User A and User B request insights metadata
- **THEN** shared categories and published insight counts are served from cache while each user receives only their own suggested topics derived from their library.
