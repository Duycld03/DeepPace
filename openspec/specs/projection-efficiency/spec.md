# projection-efficiency Specification

## Purpose

Eliminates remaining full-entity over-fetching of markdown bodies, `vector(768)` embeddings, and redundant count round-trips on catalog detail, review deck, review cards, and quiz statistics endpoints.

## Requirements

### Requirement: Minimal slice loading for catalog detail previews
Learner catalog detail reads SHALL return the document metadata, ordered TOC metadata, and only slice 1 content without loading unused slices or `vector(768)` embeddings.

#### Scenario: Multi-slice catalog preview omits other slice bodies
- **WHEN** a user requests details for a published catalog document with multiple slices
- **THEN** the response contains the full ordered TOC and preview content for slice 1 only
- **AND** slices after slice 1 are not loaded with markdown bodies or embeddings.

### Requirement: SQL eligibility projection for admin catalog detail
Admin catalog detail reads SHALL compute publication eligibility aggregates in SQL without loading slice markdown or `vector(768)` embeddings into memory.

#### Scenario: Admin detail matches domain eligibility rules
- **WHEN** an admin requests a catalog document with ready status and unformatted initial slices
- **THEN** `IsEligibleForPublication` is false and the exact unmet requirement message is returned.

### Requirement: Narrow review source projections and single-query deck statistics
Review deck and review cards reads SHALL project only ownership, category, topic, and difficulty fields from linked sources without loading full chunk text or `vector(768)` embeddings, and deck status statistics SHALL be computed in a single grouped query.

#### Scenario: Review card hides unowned or deleted source metadata
- **WHEN** a review card references another user's chunk or a deleted question/highlight
- **THEN** the projected `ReviewCardDto` excludes that source's category, topic, and difficulty identically to `FromEntity`.

### Requirement: Narrow projection for quiz statistics
Quiz statistics reads SHALL exclude full question prompts, option arrays, and explanation markdown when computing mastery and accuracy breakdowns.

#### Scenario: Quiz stats aggregate accurately from projected rows
- **WHEN** a user requests quiz stats across multiple levels, topics, and categories
- **THEN** totals, accuracy rates, and breakdowns match the full-entity calculation.
