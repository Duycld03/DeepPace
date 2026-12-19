# Tasks

## 1. Backend — Catalog Detail Projections

- [x] 1.1 Refactor `GetPublishedCatalogDocumentByIdHandler.cs` to fetch document metadata, lightweight TOC items, and slice 1 preview only (no embeddings or slices 2..N), plus `(Guid?)b.Id` adoption lookup.
- [x] 1.2 Refactor `AdminGetCatalogDocumentByIdHandler.cs` to compute eligibility aggregates in SQL without loading slices or embeddings.

## 2. Backend — Review Deck/Cards & Quiz Stats Projections

- [x] 2.1 Add narrow projection helper in `ReviewCardDto.cs` preserving exact ownership/soft-delete semantics, switch `GetReviewDeckHandler.cs` and `GetReviewCardsHandler.cs` to it, and collapse 4 `CountAsync` queries in `GetReviewCardsHandler.cs` into 1 `GroupBy(c => c.Status)`.
- [x] 2.2 Refactor `GetQuizStatsHandler.cs` to project only stat fields (no question prompts, options, or explanation markdown).

## 3. Verification

- [x] 3.1 Add unit tests covering catalog detail TOC/slice-1 projection, admin catalog detail eligibility parity, review card ownership isolation under projection, grouped deck statistics, and quiz stats parity in `backend/tests/DeepPace.Tests/Infrastructure/Phase3ProjectionTests.cs`.
- [x] 3.2 Run `dotnet test` (targeted + regression) and `openspec validate eliminate-remaining-overfetching`.
