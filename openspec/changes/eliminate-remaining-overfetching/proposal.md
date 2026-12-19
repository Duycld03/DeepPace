# Proposal

## Why

Phase 1 and Phase 2 addressed caching, singleflight coalescing, auth/readiness overhead, knowledge graph/highlights/admin-catalog projections, and frontend bundle size. An audit after Phase 2 revealed five remaining read-only handlers that still over-fetch full entity graphs, `vector(768)` embeddings, or redundant aggregate queries on hot routes (catalog preview, admin catalog detail, review deck, review cards, and quiz stats).

## What Changes

- **`GetPublishedCatalogDocumentByIdHandler`**: Project catalog document metadata, lightweight TOC items (`SliceOrder`, `ChapterTitle`, `EstimatedReadMinutes`), and **only** slice #1 content instead of loading every slice and `vector(768)` embedding via `.Include(d => d.Slices)`. Project `existingBookId` to `Guid?`.
- **`AdminGetCatalogDocumentByIdHandler`**: Compute publication eligibility aggregates directly in SQL (`SliceCount`, `HasEmptySlice`, `InitialUnformattedCount`), eliminating `.Include(d => d.Slices)`.
- **`GetReviewDeckHandler` & `GetReviewCardsHandler`**: Replace `.WithReviewSources()` (which loaded up to two full `DocumentChunk` rows with markdown and `vector(768)` embeddings plus full `QuizQuestion` text per flashcard) with narrow SQL projections in `ReviewCardDto.ProjectFromQuery(...)`. Collapse 4 sequential `CountAsync` queries in `GetReviewCardsHandler` into a single `GroupBy(c => c.Status)` query.
- **`GetQuizStatsHandler`**: Project only `{ Level, Topic, CategoryId, Category, IsMastered, CorrectCount, IncorrectCount }` with `.AsNoTracking()` instead of loading full quiz prompts, options, and explanation markdown.

## Capabilities

### New Capabilities
- `projection-efficiency`: Guarantees catalog detail previews, review deck/cards reads, and quiz statistics use narrow projections excluding unused full-text and `vector(768)` columns and coalesce redundant status counts.

### Modified Capabilities
None. All HTTP response shapes and authorization/ownership rules remain strictly unchanged.

## Impact

- **Backend**: `GetPublishedCatalogDocumentByIdHandler.cs`, `AdminGetCatalogDocumentByIdHandler.cs`, `ReviewCardDto.cs`, `GetReviewDeckHandler.cs`, `GetReviewCardsHandler.cs`, `GetQuizStatsHandler.cs`, plus unit tests verifying exact mapping and ownership isolation.
