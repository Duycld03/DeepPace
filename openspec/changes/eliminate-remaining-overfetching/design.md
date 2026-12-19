# Design

## Context

See `proposal.md`. This change follows Phase 1 (`optimize-hot-path-performance`) and Phase 2 (`optimize-ai-and-worker-hot-paths`) to remove the last major `.Include(...)` over-fetch paths on read-only endpoints.

## Goals / Non-Goals

**Goals:**
- Never materialize unused `DocumentChunk.OriginalTextMarkdown`, `CatalogSlice.OriginalTextMarkdown` (slices > 1), `vector(768) Embedding`, or `QuizQuestion` bodies on read-only summary/list/detail endpoints.
- Cut `GetReviewCardsHandler` deck-statistics queries from 4 round-trips to 1.
- Preserve exact ownership filtering (`IsDeleted`, `CreatedByUserId`) and DTO output parity.

**Non-Goals:**
- Modifying mutating handlers (`UpdateReviewCardHandler`, `ResetReviewCardProgressHandler`, `AdminPublishCatalogDocumentHandler`, `AdminHideCatalogDocumentHandler`) that genuinely need tracked entities.

## Decisions

### 1. Shared SQL Projection Helper in `ReviewCardDto.cs`
- Add `internal static IQueryable<ReviewCardDto> ProjectReviewCardDtos(this IQueryable<SpacedRepetitionCard> query)` or a private `ReviewCardProjection` record projected in SQL and converted to `ReviewCardDto` in memory with the exact same `IsOwnedSurvivingChunk` / `CreatedByUserId` checks as `FromEntity`.
- Use `.AsNoTracking()` and skip `.WithReviewSources()` completely on `GetReviewDeckHandler` and `GetReviewCardsHandler`.

### 2. Grouped Status Count in `GetReviewCardsHandler`
- Replace 4 separate `CountAsync` queries with:
  ```csharp
  var statusCounts = await activeCardsQuery
      .AsNoTracking()
      .GroupBy(c => c.Status)
      .Select(g => new { Status = g.Key, Count = g.Count() })
      .ToListAsync(cancellationToken);
  ```

### 3. Split TOC + Slice-1 Query in `GetPublishedCatalogDocumentByIdHandler`
- Query 1: `CatalogDocuments` metadata + `Category` (projected, no `Slices`).
- Query 2: `CatalogSlices` TOC (`SliceOrder`, `ChapterTitle`, `EstimatedReadMinutes`).
- Query 3 (only if TOC has slice 1): slice 1 preview fields (`OriginalTextMarkdown`, `SummaryMarkdown`, `KeyTakeaways`, `EstimatedReadMinutes`) — never loading `Embedding` or slices 2..N.
- Query 4 (if authenticated): `DocumentBooks` `Select(b => (Guid?)b.Id)`.

### 4. SQL Eligibility Aggregates in `AdminGetCatalogDocumentByIdHandler`
- Reuse the exact same SQL aggregate projection proven in `AdminGetCatalogDocumentsHandler` (Phase 2).
