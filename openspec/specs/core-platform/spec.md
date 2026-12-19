# Core Platform Specification

## Purpose
Provides the foundational user authentication, user profile management, daily curriculum doc reading slices, scenario challenges, SM-2 spaced repetition engine, document library, and background notification dispatches for the TechDaily platform.

## Requirements

### Requirement: Standard Email & Password Authentication
The system SHALL allow users to register an account with email, password (min 8 characters), full name, and preferred locale (`POST /api/v1/auth/register`), securely hash passwords using PBKDF2 with SHA-256 (16-byte random salt, 600,000 iterations), and authenticate users via email and password (`POST /api/v1/auth/login`), issuing a 256-bit JWT bearer token upon successful verification. On login, if the stored password hash uses fewer than 600,000 iterations, the system SHALL transparently rehash the password with 600,000 iterations after successful verification.

The backend system SHALL support automatic provisioning of a shared authenticated test user during startup migrations when configured via environment variables (`E2E_PROD_EMAIL` and `E2E_PROD_PASSWORD`), securely hashing the password with PBKDF2 (600,000 iterations) and setting `IsEmailVerified = true`. If the user already exists, the seeder SHALL verify the password hash and update it if the configured password changes. No dev bypasses or hardcoded GUID tokens SHALL be permitted.

#### Scenario: User registers with valid email and password
- **WHEN** visitor sends `POST /api/v1/auth/register` with valid email, name, and password >= 8 characters
- **THEN** system provisions user entity with PBKDF2 password hash (600,000 iterations), creates user learning stats, and returns `201 Created` with JWT token and refresh token.

#### Scenario: User authenticates with registered credentials
- **WHEN** user sends `POST /api/v1/auth/login` with registered email and correct password
- **THEN** system verifies hash and returns `200 OK` with JWT bearer token, refresh token, and user profile.

#### Scenario: Existing user with legacy iteration count logs in
- **WHEN** user with a password hashed at 100,000 iterations sends `POST /api/v1/auth/login` with correct password
- **THEN** system verifies the password against the stored hash, rehashes with 600,000 iterations, persists the updated hash, and returns the normal login response

#### Scenario: User attempts to register with password shorter than 8 characters
- **WHEN** visitor sends `POST /api/v1/auth/register` with a password of 7 characters or fewer
- **THEN** system returns `HTTP 400` with error code `AUTH_PASSWORD_TOO_SHORT`

#### Scenario: Backend provisions shared test account from environment variables on startup
- **GIVEN** environment variables `E2E_PROD_EMAIL` and `E2E_PROD_PASSWORD` are configured in `.env`
- **WHEN** the backend application starts up and executes database migrations
- **THEN** the system verifies the user exists in PostgreSQL; if not, provisions the user with verified status and PBKDF2 hash (600,000 iterations)
- **AND** the account can immediately authenticate via standard `POST /api/v1/auth/login`.
---

### Requirement: Google OAuth 2.0 Authentication
The system SHALL support signing in with Google via Google Identity Services (GIS) on the frontend (`POST /api/v1/auth/google`), verify Google ID token cryptographic signatures using `GoogleJsonWebSignature`, automatically provision new user accounts, and issue application JWT tokens.

The frontend SHALL NOT inject the external Google Identity Services script (`https://accounts.google.com/gsi/client`) globally on every route via `app.head.script`. Instead, the script SHALL be loaded dynamically and idempotently exclusively on `/login` when `runtimeConfig.public.googleClientId` is configured and `window.google.accounts` is not already available.

#### Scenario: User logs in via Google Identity Services
- **WHEN** client sends `POST /api/v1/auth/google` with valid Google ID token credential
- **THEN** system verifies token signature with Google, provisions new user if not exists or links existing account, and returns application JWT.

#### Scenario: Non-login routes omit the Google Identity Services script
- **WHEN** a user navigates to any route other than `/login`
- **THEN** the document `<head>` does not include `https://accounts.google.com/gsi/client`.

#### Scenario: Login page dynamically loads Google Identity Services when configured
- **WHEN** a user visits `/login` with a non-empty `googleClientId` and `window.google` is not yet defined
- **THEN** the page injects exactly one `<script src="https://accounts.google.com/gsi/client" async defer>` element into `document.head`
- **AND** initializes Google OAuth / Identity clients once the script fires its `load` event.

#### Scenario: Login page skips loading Google Identity Services when unconfigured
- **WHEN** a user visits `/login` with an empty `googleClientId`
- **THEN** no `https://accounts.google.com/gsi/client` script element is injected into `document.head`
- **AND** Google Sign-In remains hidden and uninitialized.

#### Scenario: Remounting login page does not duplicate Google Identity Services script
- **WHEN** `/login` is mounted multiple times while the GSI script tag already exists in `document.head`
- **THEN** only one `<script src="https://accounts.google.com/gsi/client">` element exists in `document.head`.

---

### Requirement: User Profile Management, Route Guards & Security
The user profile subsystem SHALL retain authenticated identity/profile/password management, technology-agnostic mastery tracks, daily pace, schedules and alert preferences. Missing JWT authentication SHALL return HTTP 401 and protected frontend routes SHALL remain guarded.

Mastery Track settings SHALL retain Deep Work & Focus Practitioner, System Architect & Decision Maker, Lifelong Polymath & Cognitive Explorer, Clean Code & Software Craftsperson, and Technical Leader & Engineering Mentor. Existing Senior Engineer, Staff Engineer, Principal Architect, Tech Lead, Mid-Level Engineer and Junior Engineer values SHALL continue to display their localized matching options. New accounts SHALL retain Deep Work & Focus Practitioner as their default track.

Existing profile update semantics SHALL remain unchanged: identity-only updates send `name`, `targetRole` and `dailyGoalMinutes`; schedule/timezone fields that are null or omitted SHALL retain their existing values, and only non-null supplied properties SHALL be updated. Schedule updates retain documented validation. Current unified Settings navigation and `/profile` redirection SHALL remain governed by existing Settings/redirect requirements. This taxonomy change SHALL NOT recreate a removed dashboard, mastery widget or statistics endpoint.

Where a profile dashboard is rendered, its existing identity passport, four milestone metrics (drill count/score, quiz accuracy/mastered ratio, active memory-card count and saved highlights), account/security controls, responsive arrangement and bilingual text SHALL remain intact. Category identity SHALL NOT change account target-role options, daily pace choices or notification schedules.

Any existing domain-mastery presentation SHALL group actual owned reading/recall activity by stable category UUID and display current stored names, including inactive categories with history. It SHALL NOT infer four universal pillars from keywords or create metrics for categories without activity. This conditional rule does not require adding a currently absent presentation.

#### Scenario: Unauthenticated request to user profile
- **WHEN** a client requests the profile without authentication
- **THEN** HTTP 401 is returned.

#### Scenario: User updates profile settings
- **WHEN** an authenticated user submits target-track and learning-goal changes
- **THEN** the profile is updated and the updated DTO is returned.

#### Scenario: User configures personal study schedule and timezone
- **WHEN** an authenticated user submits preferred study time 07:30, streak alert 21:00, timezone Asia/Ho_Chi_Minh, and push enabled
- **THEN** the timezone is validated and preferences are persisted and returned.

#### Scenario: Validation of invalid timezone identifier
- **WHEN** the timezone is invalid or unrecognized
- **THEN** the existing safe UTC fallback or HTTP 400 `VALIDATION_FAILED` behavior remains available.

#### Scenario: User updates personal profile information from `/profile`
- **WHEN** an identity-only profile action updates name, target role or daily goal
- **THEN** only those fields are submitted to the profile update endpoint
- **AND** omitted schedule/timezone preferences remain unchanged and a localized success toast appears.

#### Scenario: User selects Deep Work & Focus Practitioner mastery track
- **WHEN** the user selects Deep Work & Focus Practitioner in Settings and saves
- **THEN** the profile request retains that target-role value and returns HTTP 200 after persistence.

#### Scenario: Existing user with legacy Senior Engineer role views settings
- **WHEN** an existing Senior Engineer account opens Settings
- **THEN** its localized legacy track label appears without a blank option or console error.

#### Scenario: Taxonomy administration does not reintroduce obsolete profile pillars
- **WHEN** categories are introduced or renamed
- **THEN** `/profile` continues to redirect to unified Settings and no absent four-pillar widget is recreated
- **AND** category-free profile statistics and identity/security forms retain their existing contracts.

### Requirement: Universal DeepPace Production Micro-Branding & Media Session Identity
All user-facing media sessions, service-worker notification handlers and diagnostic payloads SHALL retain the DeepPace brand:
1. Audio MediaSession defaults SHALL use artist DeepPace and album DeepPace Reader unless book attribution overrides them.
2. Push notifications with no custom title SHALL use DeepPace.
3. The authenticated test-push endpoint SHALL use title `DeepPace Test Push 🚀` and tag `deeppace-test`.
4. Page titles SHALL use DeepPace and authentication diagnostics the `[DeepPace Auth]` prefix.

Existing identity/profile milestone rendering and partial-update behavior SHALL remain unchanged where those surfaces exist; current Settings/redirect requirements govern actual route placement. Category-related displays SHALL use stable IDs/current bilingual descriptors rather than four fixed keyword-matched pillars. No new profile widget is required by this change.

#### Scenario: Background audio player registers MediaSession
- **WHEN** a user plays narration
- **THEN** OS media metadata displays DeepPace and DeepPace Reader unless overridden by book author metadata.

#### Scenario: Service worker receives push event with empty title
- **WHEN** a push arrives without a title
- **THEN** its title is DeepPace.

#### Scenario: Developer triggers test push notification
- **WHEN** an authenticated user selects Send Test Push in Settings
- **THEN** the payload contains `DeepPace Test Push 🚀` and `deeppace-test`.

#### Scenario: User inspects `/profile` interface for decluttering
- **WHEN** an existing identity-only profile presentation is displayed
- **THEN** it contains no notification schedule/timezone controls or navigation bridges duplicating Settings
- **AND** the current profile redirect remains unchanged.

#### Scenario: Server processes partial profile update from `/profile`
- **WHEN** name, target role and daily goal are supplied while schedule/timezone fields are null or omitted
- **THEN** only non-null supplied properties and the update timestamp change, null/omitted preferences retain their values, and HTTP 200 returns the profile DTO.

#### Scenario: Desktop 2-column vs mobile single-column stacked responsive layout
- **WHEN** an existing profile dashboard is displayed on desktop
- **THEN** identity, milestone telemetry and balanced account/mastery panels retain their established responsive arrangement
- **WHEN** it is displayed on mobile
- **THEN** the content stacks with touch-friendly actions and no horizontal overflow
- **AND** this change does not add a removed dashboard to the current Settings flow.

#### Scenario: User inspects identity and learning milestones widget
- **WHEN** an existing profile milestones presentation is rendered
- **THEN** drills/score, quiz accuracy/mastered ratio, active SM-2 cards and saved highlights retain their authentic counts and localized compact labels, with separate hairline-bordered surfaces.

#### Scenario: User monitors curriculum domain mastery goal progress
- **WHEN** an existing domain-mastery presentation displays reading/recall activity
- **THEN** it groups by authoritative category UUID and stored names, including administrator-created subjects
- **AND** no four-pillar keyword mapping or invented category totals are used.

#### Scenario: Bilingual visual verification for identity widget, milestone stats, and domain goal tracker
- **WHEN** an existing identity/telemetry presentation changes locale
- **THEN** titles, milestone labels and any category names update without diacritic clipping or badge collisions
- **AND** concise quiz-accuracy labels and a single nonduplicated page subtitle remain intact.

### Requirement: Daily Doc Reading Slice
The system SHALL serve one curated 3–5 minute reading slice per active document series per day (`GET /api/v1/daily/today`) preserving source documentation excerpt language, structured summary, key takeaways, and quick-check questions.

#### Scenario: Authenticated user retrieves today's reading slice
- **WHEN** user calls `GET /api/v1/daily/today`
- **THEN** system returns today's document chunk with excerpt, summary, takeaways, and quiz status.

---

### Requirement: Senior Scenario Interview Challenge
The system SHALL present a daily scenario interview challenge aligned with the user's active reading slice (`DocumentChunk`) with instant grading, architectural feedback, and score evaluation. The challenge SHALL derive from the active book slice the user is currently pacing through, never from a fixed curriculum topic.

#### Scenario: User completes daily interview scenario
- **WHEN** user submits answer to `POST /api/v1/daily/drill/submit`
- **THEN** system records drill submission, evaluates answer, and returns score with architectural explanation.

#### Scenario: Challenge sourced from active reading slice
- **WHEN** the system presents the daily scenario challenge for a user with an active `DocumentBook`
- **THEN** the challenge is grounded in the user's active `DocumentChunk` slice
- **AND** no fixed-curriculum topic supplies the challenge content.

---

### Requirement: Spaced Repetition (SM-2) Engine
The system SHALL track user performance on technical concepts and schedule review dates using the SuperMemo SM-2 spaced repetition algorithm ($EF \in [1.30, 2.50]$).

#### Scenario: User reviews flashcard deck
- **WHEN** user calls `GET /api/v1/review/deck`
- **THEN** system returns cards where `NextReviewDate <= DateTime.UtcNow`.

#### Scenario: User grades card review
- **WHEN** user sends `POST /api/v1/review/cards/{id}/grade` with grade between 0 and 5
- **THEN** system recalculates interval and ease factor according to SM-2 formula and updates card schedule.

---

### Requirement: Document Library & AI Slicing
The system SHALL allow browsing library books and importing technical articles (`GET /api/v1/library/books`, `POST /api/v1/library/import`), parsing documents into sequential daily reading slices.

#### Scenario: User imports markdown document
- **WHEN** user sends `POST /api/v1/library/import` with markdown text
- **THEN** system slices document into sequential chunks and creates a new book record.

---

### Requirement: Highlight Notes System
The system SHALL allow users to create, view, and delete highlighted quotes with optional tags and book references (`GET /api/v1/notes/highlights`, `POST /api/v1/notes/highlights`, `DELETE /api/v1/notes/highlights/{id}`).

#### Scenario: User saves a highlight note
- **WHEN** user calls `POST /api/v1/notes/highlights` with selected text excerpt and chunk ID
- **THEN** system persists the highlight note and returns `201 Created`.

---

### Requirement: Streak Tracking & Freeze Protection
The system SHALL increment active streak upon daily completion and provide monthly Streak Freezes to prevent streak reset on missed days.

#### Scenario: User completes activity on consecutive day
- **WHEN** user completes daily drill or slice on next calendar day
- **THEN** system increments `CurrentStreak` by 1 and updates `LongestStreak` if current exceeds longest.

---

### Requirement: Internationalization (i18n) & Dark Mode
The web frontend SHALL support seamless switching between English (`en-US`) and Vietnamese (`vi-VN`) via `@nuxtjs/i18n` and provide persistent dark/light theme switching without visual flashing.

#### Scenario: User toggles language to Vietnamese
- **WHEN** user selects Vietnamese language option
- **THEN** interface updates labels and messages to Vietnamese locale with full layout parity.

---

### Requirement: English-Only Development Standards
All backend C# code, frontend Vue/TypeScript code, variable names, database entities/columns, unit tests, and code comments SHALL be written in 100% English.

#### Scenario: Developer inspects codebase
- **WHEN** examining classes, database migrations, and unit tests
- **THEN** all code symbols, class names, variable identifiers, and comments are strictly in English.

### Requirement: Standardized Machine-Readable Error Response Envelope
All API endpoints returning error responses (HTTP 4xx and 5xx) SHALL emit an RFC 7807 `application/problem+json` body containing:
- `type` (string): A URI reference identifying the problem type.
- `title` (string): A short, human-readable summary of the problem category (e.g. `Bad Request`, `Not Found`, `Conflict`).
- `status` (number): The HTTP status code.
- `detail` (string): English developer-facing descriptive message for this specific occurrence.
- `code` (string, problem extension): Unique uppercase snake_case machine-readable identifier (e.g. `RESOURCE_NOT_FOUND`, `AUTH_INVALID_CREDENTIALS`), carried as a problem-details extension member so clients retain a stable error identifier.

Additional extension members MAY carry structured metadata (for example, push delivery counts) alongside `code`. There SHALL NOT be a separate top-level `error` string or a top-level `details` object; the human-readable message is `detail` and structured metadata rides in problem extensions. Error responses SHALL be served with `Content-Type: application/problem+json`.

#### Scenario: Endpoint returns bad request error
- **WHEN** client sends an invalid request
- **THEN** server returns HTTP 400 with `Content-Type: application/problem+json` and a body containing `"status": 400`, a `"detail"` describing the failure, and `"code": "VALIDATION_FAILED"`.

#### Scenario: Resource not found
- **WHEN** client queries a non-existent entity
- **THEN** server returns HTTP 404 with `Content-Type: application/problem+json` and a body containing `"status": 404`, `"detail": "The requested resource was not found."`, and `"code": "RESOURCE_NOT_FOUND"`.

---

### Requirement: Client-Side Dynamic Error Code Localization
The web client (`useApiError` composable) SHALL resolve API error codes against the active i18n locale (`api_errors.<code>`), reading the `code` extension member from the RFC 7807 problem-details body. When the code is present in the locale dictionary, the translated text SHALL take precedence over the developer-facing problem-details `detail` message. If no match is found, the system SHALL display the problem-details `detail`, the caller-provided localized fallback message, or a generic localized error message.

#### Scenario: API returns AUTH_INVALID_CREDENTIALS with Vietnamese locale
- **WHEN** API responds with a problem-details body `{ "detail": "Invalid email or password.", "code": "AUTH_INVALID_CREDENTIALS" }` and client locale is `vi`
- **THEN** client renders toast: "Email hoặc mật khẩu không chính xác."

#### Scenario: API returns AUTH_INVALID_CREDENTIALS with English locale
- **WHEN** API responds with a problem-details body `{ "detail": "Invalid email or password.", "code": "AUTH_INVALID_CREDENTIALS" }` and client locale is `en`
- **THEN** client renders toast: "Invalid email or password."

#### Scenario: API returns error code with matching translation in locale dictionary
- **WHEN** API responds with a problem-details body `{ "detail": "Push subscription has expired.", "code": "PUSH_SUBSCRIPTION_EXPIRED" }`
- **AND** the active locale is Vietnamese (`vi`)
- **THEN** `formatError` returns the localized message `"Đăng ký thông báo đẩy đã hết hạn. Vui lòng tắt và bật lại thông báo để làm mới."` (`api_errors.PUSH_SUBSCRIPTION_EXPIRED`) instead of the `detail` string.

#### Scenario: API returns error code without translation in locale dictionary
- **WHEN** API responds with a problem-details body `{ "detail": "Something went wrong.", "code": "UNKNOWN_ERROR_CODE" }`
- **AND** no matching entry exists in `api_errors`
- **THEN** `formatError` falls back to the problem-details `detail` or the caller-provided `fallbackKey`.

---

### Requirement: 100% i18n Coverage for UI Notifications and Banners
All toast notifications, confirmation dialog texts, action button loading states, and contextual alert banners across the frontend application SHALL use `@nuxtjs/i18n` translation keys (`$t` or `t()`). No user-facing notification strings SHALL be hardcoded in component scripts or templates.

#### Scenario: User performs action triggering notification
- **WHEN** user copies text, saves a highlight, creates or deletes an item, or encounters an action error
- **THEN** the emitted toast or inline message reflects the active locale using defined i18n dictionary keys.

### Requirement: Notification Dispatch Multi-Channel Support
The system SHALL dispatch study reminders and streak-preservation notifications exclusively via native browser Web Push (VAPID). Notification dispatches SHALL strictly respect the user's localized timezone and preferred time slots rather than firing at hardcoded server hours.

#### Scenario: User receives reminder via Web Push
- **WHEN** the background scheduler triggers a study reminder for a user with active web push subscriptions
- **THEN** the system sends a VAPID-encrypted Web Push notification to all active devices registered by that user, delivering the message directly to the operating system notification center.

#### Scenario: Dispatch respects user timezone and preferred slots
- **WHEN** the background scheduler evaluates users for reminder dispatch
- **THEN** it sends notifications aligned to each user's stored IANA timezone and preferred time slots, not fixed server-local hours.

---

### Requirement: Web Push Subscription & VAPID Infrastructure
The system SHALL implement modern browser Web Push using Voluntary Application Server Identification (VAPID) across standard browser push endpoints (FCM, Apple Web Push, Mozilla autopush). The `POST /api/v1/notifications/push/subscribe` endpoint SHALL accept an optional `timeZone` string parameter alongside the endpoint, subscription keys, and user agent. When provided, the backend SHALL validate and persist this timezone to `User.TimeZone`, updating `User.UpdatedAt` and `User.IsPushEnabled = true` within the same transaction. The frontend Web Push composable (`useWebPush`) SHALL automatically detect the client browser's IANA timezone and include it in the subscription payload.

#### Scenario: Client retrieves VAPID public key
- **WHEN** an authenticated client calls `GET /api/v1/notifications/push/vapid-public-key`
- **THEN** the server returns the base64url-encoded VAPID public key configured in `WebPush:VapidPublicKey`.

#### Scenario: Client subscribes browser device to push notifications
- **WHEN** an authenticated user enables push and sends `POST /api/v1/notifications/push/subscribe` with `endpoint`, `keys.p256dh`, `keys.auth`, and optional `userAgent`
- **THEN** the system upserts the record into `UserPushSubscriptions`, sets `User.IsPushEnabled = true`, and returns `HTTP 200 OK`.

#### Scenario: Client unsubscribes browser device
- **WHEN** a client sends `POST /api/v1/notifications/push/unsubscribe` with `endpoint`
- **THEN** the system removes the subscription record, and sets `User.IsPushEnabled = false` if no remaining active subscriptions exist for that user.

#### Scenario: Client subscribes to push notifications with detected timezone
- **WHEN** an authenticated user calls `POST /api/v1/notifications/push/subscribe` with valid push keys and `timeZone: "Asia/Ho_Chi_Minh"`
- **THEN** the system upserts the `UserPushSubscription` record, updates `User.TimeZone = "Asia/Ho_Chi_Minh"`, sets `User.IsPushEnabled = true`, and returns `HTTP 200 OK`.

#### Scenario: Client subscribes without timezone or with empty timezone
- **WHEN** a client calls `POST /api/v1/notifications/push/subscribe` with null or whitespace `timeZone`
- **THEN** the system registers the subscription, sets `User.IsPushEnabled = true`, and preserves the existing `User.TimeZone` value without modification.

#### Scenario: Client subscribes with unrecognized timezone string
- **WHEN** a client calls `POST /api/v1/notifications/push/subscribe` with an unrecognized or malformed timezone identifier (e.g. `"Invalid/Timezone"`)
- **THEN** the system safely falls back to `"UTC"`, persisting `"UTC"` to `User.TimeZone` without failing the subscription request.

---

### Requirement: Timezone-Aware Background Push Dispatch Worker
The system SHALL run a background service (`DailyPushNotificationWorker`) executing every 15 minutes to evaluate study reminder and streak preservation alert windows against each user's local timezone.

#### Scenario: Morning study reminder dispatch within user's local window
- **WHEN** the worker evaluates a user whose local time in their configured `TimeZone` matches their `PreferredStudyTime` (within the current 15-minute slot), and the user has not completed today's reading or quiz
- **THEN** the worker dispatches a push notification with title `"DeepPace Study Time 📚"` and deep link to `/today`, recording the dispatch to prevent duplicate messages on subsequent ticks.

#### Scenario: Evening streak preservation alert
- **WHEN** the worker evaluates a user whose local time matches their `StreakAlertTime`, and the user has an active streak (`CurrentStreak > 0`) but has not yet studied today
- **THEN** the worker dispatches an urgent push alert `"Keep your {streak}-day streak alive! 🔥"` warning that the streak will expire at local midnight.

#### Scenario: Skip notification when daily activity is already completed
- **WHEN** the evaluation window matches but the user has already completed today's reading slice and challenge
- **THEN** the worker suppresses the notification, preventing unnecessary notification spam.

---

### Requirement: Stale Push Subscription Auto-Pruning
The Web Push dispatch pipeline SHALL automatically detect and delete revoked or expired push subscription endpoints during both background scheduled dispatches (`DailyPushNotificationWorker`) and user-initiated test dispatches (`POST /api/v1/notifications/push/test`). When all registered push subscriptions for a user are purged as stale, the system SHALL update `User.IsPushEnabled = false` and refresh `User.UpdatedAt`.

#### Scenario: Push service returns HTTP 404 or 410 Gone
- **WHEN** sending a push notification to an endpoint and the push service responds with HTTP 404 (Not Found) or HTTP 410 (Gone) indicating the user unsubscribed or reset browser state
- **THEN** the worker catches the response and immediately deletes that `UserPushSubscription` row from PostgreSQL, preserving database hygiene.

#### Scenario: Push service returns HTTP 404 or 410 Gone during test push dispatch
- **WHEN** an authenticated user invokes `POST /api/v1/notifications/push/test`
- **AND** the upstream push service returns HTTP 410 (Gone) or HTTP 404 (Not Found) throwing `WebPushSubscriptionExpiredException`
- **THEN** the endpoint catches the exception per subscription without propagating an unhandled HTTP 500 error
- **AND** removes the expired subscription rows from `UserPushSubscriptions`
- **AND** sets `User.IsPushEnabled = false` if no active subscriptions remain for that user
- **AND** returns `HTTP 400 Bad Request` with code `PUSH_SUBSCRIPTION_EXPIRED`.

---

### Requirement: Brave Browser Push Service Restriction Handling & Actionable Guidance
The client-side Web Push composable (`useWebPush`) and Settings view (`settings.vue`) SHALL detect when push subscription fails due to browser-level push service restrictions (such as Brave browser disabling Google services for push messaging by default), classify the restriction, and present clear, localized, actionable instructions directing the user to `brave://settings/privacy`. The Settings Notifications tab SHALL NOT proactively inject the Brave restriction banner during initial page load before the user attempts to enable Web Push, preventing unprompted warnings and vertical layout shifts. Both the guidance heading and body SHALL be localized through i18n translation keys in English and Vietnamese.

#### Scenario: Push subscription on Brave browser with Google push services disabled
- **WHEN** a user on Brave browser attempts to enable Web Push notifications while "Use Google services for push messaging" is disabled in the browser settings
- **THEN** `useWebPush` catches the resulting `DOMException` (`"Registration failed - push service error"`), identifies the environment or error pattern, and classifies it as a Brave push service restriction
- **AND** the settings view displays an actionable localized alert/toast explaining that Brave requires enabling Google push services at `brave://settings/privacy` to receive notifications, suppressing confusing raw browser error strings.

#### Scenario: Opening Notifications tab on Brave without attempting push subscription
- **WHEN** an authenticated user on Brave browser navigates to `/settings?tab=notifications` without clicking the Web Push toggle
- **THEN** the Brave restriction banner is not injected on mount
- **AND** the Notifications tab renders without vertical layout shift.

#### Scenario: Localization parity for Brave push service instructions
- **WHEN** the Brave push service blocker is encountered under English (`en`) or Vietnamese (`vi`) locale
- **THEN** both the guidance title and instructional body are presented in the user's active locale using defined i18n translation keys without untranslated raw strings.

### Requirement: Cloud Embedding Service Contract & Dimensions
The system SHALL provide an application-layer interface `IEmbeddingService` for vectorizing text with support for single-text (`GenerateEmbeddingAsync`) and batch-text (`GenerateBatchEmbeddingsAsync`) operations returning 768-dimensional `Pgvector.Vector` structures.

The embedding service SHALL utilize Google Gemini model `gemini-embedding-001` and SHALL include `"outputDimensionality": 768` in all single and batch Google Generative Language API requests to guarantee exact alignment with the PostgreSQL `vector(768)` database schema.

The embedding service SHALL NOT silently fall back to mock or pseudo-random vector generation when Google API calls fail, when the API key is unconfigured, or when network timeouts occur, unless an explicit configuration flag `Gemini:UseOfflineMock` is set to `true`. When `Gemini:UseOfflineMock` is `false` (the default), the service SHALL return `Result<Vector>.Failure` or `Result<List<Vector>>.Failure` containing structured error details.

#### Scenario: Generate embedding using gemini-embedding-001 with 768 dimensions
- **WHEN** client invokes `IEmbeddingService.GenerateEmbeddingAsync(text)` with valid non-empty text and a valid Gemini API key
- **THEN** service invokes Google Generative Language API endpoint for `gemini-embedding-001:embedContent` specifying `"outputDimensionality": 768`
- **AND** returns a `Result<Vector>` with `IsSuccess = true` containing exactly 768 float elements matching PostgreSQL `vector(768)`.

#### Scenario: Gemini Embedding API returns error status code
- **WHEN** client invokes `IEmbeddingService.GenerateEmbeddingAsync(text)` and Google API responds with HTTP 404, 429, or 500
- **AND** configuration setting `Gemini:UseOfflineMock` is `false`
- **THEN** service logs an error with `LogLevel.Error`
- **AND** returns `Result<Vector>.Failure(Error.Custom("Embedding.ApiError", ...))`
- **AND** does NOT return a deterministic mock vector.

#### Scenario: Gemini API key is missing and offline mock is disabled
- **WHEN** `IEmbeddingService` executes while `Gemini:ApiKey` is empty or whitespace
- **AND** `Gemini:UseOfflineMock` is `false`
- **THEN** service returns `Result<Vector>.Failure(Error.Custom("Embedding.MissingApiKey", ...))`
- **AND** does NOT return a deterministic mock vector.

---

### Requirement: Document Chunk Vectorization on Ingestion
When new documents are ingested via `PdfIngestionWorker`, the worker SHALL attempt to vectorize initial slices using `IEmbeddingService`. If chunking or embedding fails due to unhandled exceptions or API errors, the worker SHALL mark the book status as `ProcessingStatus.Failed`, record the error detail in `ErrorMessage`, and SHALL NOT mark incomplete books as `ProcessingStatus.Ready`.

#### Scenario: PDF ingestion worker encounters unhandled embedding failure
- **WHEN** `PdfIngestionWorker` processes an uploaded PDF and `IEmbeddingService.GenerateBatchEmbeddingsAsync` fails or throws an exception
- **THEN** worker marks `book.Status = ProcessingStatus.Failed`
- **AND** sets `book.ErrorMessage` to the specific failure reason
- **AND** saves changes to PostgreSQL without marking the book as `Ready`.
---

### Requirement: AI Content Generation Handlers & Persistence
AI content generation services SHALL require explicit `Gemini:Model` and `Gemini:ApiKey` configuration and SHALL NOT provide silent in-code string fallbacks when either setting is missing or empty. When configuration is unconfigured or empty, the service SHALL return `Result.Failure` without dispatching HTTP calls or returning canned fallback entities.

Application database tables (`TermExplanationCaches`, `TechInsights`, `QuizQuestions`, `SpacedRepetitionCards`) SHALL NOT contain synthetic mock records, canned boilerplate explanations, or un-synthesized flashcard templates. Any such records identified by database hygiene maintenance runners SHALL be purged.

#### Scenario: Gemini model is unconfigured in environment
- **WHEN** an AI text generation service is invoked and `Gemini:Model` is missing or empty in configuration
- **THEN** the service returns `Result.Failure` with code `AiService.Unavailable`
- **AND** logs an error indicating that Gemini model is not configured
- **AND** does NOT dispatch any HTTP request with a malformed URL.
#### Scenario: AI insight generation fails
- **WHEN** `GenerateInsightHandler` invokes `ITechInsightGenerator.GenerateInsightAsync` and Gemini API fails
- **THEN** the generator returns `Result<TechInsight>.Failure`
- **AND** the handler returns `Result<TechInsightDto>.Failure` without adding any record to the `TechInsights` table.

#### Scenario: AI quiz question generation fails
- **WHEN** `GenerateQuizHandler` requests new questions from `IQuizGeneratorService` and Gemini API fails
- **THEN** the service returns `Result<List<QuizQuestion>>.Failure`
- **AND** the handler does NOT persist canned mock questions to the `QuizQuestions` table.

#### Scenario: Active recall flashcard synthesis fails
- **WHEN** `CreateCardFromHighlightHandler` requests flashcard synthesis from `IGeminiAiService.SynthesizeActiveRecallCardAsync` and Gemini API fails
- **THEN** the service returns `Result.Failure`
- **AND** the handler returns `Result<CreateCardFromHighlightResponse>.Failure` without inserting a fallback card into `SpacedRepetitionCards`.

#### Scenario: Detection of legacy boilerplate flashcards
- **WHEN** a database maintenance scan evaluates `SpacedRepetitionCards`
- **AND** a card has `SourceType = 'Highlight'` with front matching `"What is the core architectural principle behind: %"` or `"Nguyên lý kiến trúc cốt lõi đằng sau trích dẫn trong %"`
- **THEN** the card is flagged as tainted fallback data and deleted
- **AND** the associated `UserHighlights` record is preserved intact.

#### Scenario: Detection of legacy mock insights
- **WHEN** a database maintenance scan evaluates `TechInsights`
- **AND** an insight record has a slug ending in a randomized 6-character hex suffix (`-[0-9a-f]{6}`) and matches mock pool title signatures
- **THEN** the insight is flagged as tainted mock data and deleted
- **AND** any associated `UserInsightBookmarks` are removed via cascading foreign key deletion.

---

### Requirement: AI Term Explanation & Cache Protocol
Term explanation SHALL check exact and semantic caches before invoking the configured Gemini generation service. An uncached explanation failure SHALL return `AiService.Unavailable` with a non-200 error, never generic boilerplate as success. Free-text explanation context SHALL be named `contextLabel`, not treated as a document category UUID or a fixed curriculum selection.

The term-explanation endpoint SHALL preserve its term, surrounding context and locale semantics. Valid historical free-text cache labels/explanations/vectors SHALL survive the rename and startup unchanged; existing documented hygiene removal of poisoned boilerplate records remains in force. Category renaming SHALL NOT rewrite caches or regenerate embeddings, and missing context labels SHALL not force Software Architecture or another category assignment.

#### Scenario: Term explanation fails during cache miss
- **WHEN** an uncached term request fails at the AI service
- **THEN** the API returns a failure status and `AiService.Unavailable`
- **AND** it neither caches nor returns generic boilerplate text.

#### Scenario: Historical context label is not a taxonomy reference
- **WHEN** a retained cache entry contains a free-text label such as Postgres or Software Architecture
- **THEN** its label remains available as `contextLabel` without creating or assigning a category
- **AND** its explanation/vector remains unchanged and does not block migration as an unknown enum value.

#### Scenario: Category rename preserves term cache contents
- **WHEN** a category used by an open reader is renamed
- **THEN** the reader displays the updated category descriptor separately from its term-explanation context
- **AND** no historical cache/vector rewrite or AI generation occurs as a side effect.

### Requirement: Frontend Client Error Resolution & Problem Details
The client error resolution composable `frontend/composables/useApiError.ts` SHALL prioritize RFC 7807 problem details (`detail`) and backend custom error messages (`error`) for client-actionable 4xx errors, while mapping HTTP 500 Internal Server Error responses to localized platform error translations (`api_errors.SERVER_ERROR` or caller-provided `fallbackKey`) to prevent leaking unlocalized English server fault strings.

#### Scenario: Backend returns RFC 7807 ProblemDetails with detail
- **WHEN** an API request fails and the backend returns `{ "detail": "Google Gemini rate limit exceeded", "status": 429 }`
- **AND** the caller invokes `formatError(err, "quiz.generate_error")`
- **THEN** `formatError` returns `"Google Gemini rate limit exceeded"` instead of the generic translation for `"quiz.generate_error"`.

#### Scenario: Backend returns custom error payload
- **WHEN** an API request fails and the backend returns `{ "code": "Embedding.ApiError", "error": "Gemini Embedding API returned status 503" }`
- **AND** the caller invokes `formatError(err, "common.error")`
- **THEN** `formatError` returns `"Gemini Embedding API returned status 503"`.

#### Scenario: Backend returns HTTP 500 ProblemDetails
- **WHEN** an API request encounters an unhandled server error and returns HTTP 500 with `{ "title": "Server Error", "detail": "An unexpected error occurred.", "status": 500 }`
- **AND** the active locale is Vietnamese (`vi`)
- **THEN** `formatError` resolves to the localized server error message `"Đã xảy ra lỗi máy chủ. Vui lòng thử lại sau."` (`api_errors.SERVER_ERROR`) instead of the raw English string.

#### Scenario: Backend returns HTTP 500 with caller fallback key
- **WHEN** an API request fails with HTTP 500 and the caller provides a specific fallback key (e.g., `"today.explain_error"`)
- **THEN** `formatError` resolves to the localized translation of the fallback key or `api_errors.SERVER_ERROR` rather than unlocalized server details.

---

### Requirement: System AI Health Check Endpoint
The platform SHALL provide an operational diagnostics endpoint `GET /api/v1/system/ai-health` that concurrently probes Google Gemini text generation and Google Gemini embedding generation (`gemini-embedding-001`) via `Task.WhenAll`.

The health check SHALL dynamically resolve the configured text model name and verify:
1. Text model connectivity and latency.
2. Embedding model (`gemini-embedding-001`) connectivity, latency, and vector dimensionality (asserting length == 768).

The endpoint SHALL respond with `HTTP 200 OK` containing `{ textModel: "<configured-model>", embeddingModel: "gemini-embedding-001", dimension: 768 }` when both probes succeed, or `HTTP 503 Service Unavailable` with diagnostic error details when either probe fails or when either model/key configuration is unconfigured.

#### Scenario: AI health check probe succeeds
- **WHEN** a client or monitoring agent invokes `GET /api/v1/system/ai-health`
- **AND** Gemini text generation and Gemini embedding generation (`gemini-embedding-001`) both respond successfully with a 768-dimensional vector
- **THEN** the server returns `HTTP 200 OK`
- **AND** the JSON response contains `status = "healthy"`, `textModel = "gemini-3.6-flash"`, `embeddingModel = "gemini-embedding-001"`, and `dimension = 768`.

#### Scenario: AI health check detects unconfigured text model
- **WHEN** a client invokes `GET /api/v1/system/ai-health` and `Gemini:Model` is missing or whitespace in configuration
- **THEN** the server returns `HTTP 503 Service Unavailable`
- **AND** the JSON response contains `status = "unhealthy"` with `error` containing `"Gemini model is not configured."`.

#### Scenario: AI health check probe detects dimension mismatch or model failure
- **WHEN** a client invokes `GET /api/v1/system/ai-health` and either Gemini text generation fails or `gemini-embedding-001` returns a vector with dimension != 768 or returns an HTTP error
- **THEN** the server returns `HTTP 503 Service Unavailable`
- **AND** the JSON response contains `status = "unhealthy"` with diagnostic details identifying the failing model and error reason.

### Requirement: Controlled Offline Mock Vector Configuration
The platform SHALL support an explicit configuration flag `Gemini:UseOfflineMock` in `appsettings*.json`. The system SHALL strictly disallow mock vector generation in production and default environments, permitting mock generation only when `Gemini:UseOfflineMock` is explicitly configured as `true`.

#### Scenario: Offline developer enables mock vectors
- **WHEN** `Gemini:UseOfflineMock` is configured to `true` in `appsettings.Development.json`
- **AND** `IEmbeddingService` is invoked without a valid Gemini API key or network connection
- **THEN** the service logs a warning that offline mock mode is active
- **AND** returns a deterministic 768-dimensional unit vector wrapped in `Result.Success`.

#### Scenario: Production environment with missing key and offline mock disabled
- **WHEN** `Gemini:UseOfflineMock` is `false` (default)
- **AND** `IEmbeddingService` is invoked without a valid Gemini API key
- **THEN** the service returns `Result.Failure(Error.Custom("Embedding.MissingApiKey", ...))`
- **AND** refuses to generate or persist mock vectors.

### Requirement: Database Hygiene & Tainted Data Elimination
The platform SHALL provide an operational data hygiene capability to identify, analyze, and purge synthetic, boilerplate, or corrupted fallback data across `TermExplanationCaches`, `TechInsights`, `QuizQuestions`, and `SpacedRepetitionCards`.

The data hygiene capability SHALL enforce the following invariants:
1. **Term Explanation Hygiene:** No cache entry shall contain boilerplate phrases (`"represents a core runtime or architectural mechanism"` or `"Khái niệm kỹ thuật quan trọng mô tả cơ chế hoạt động nội tại"`).
2. **Tech Insights Hygiene:** No insight shall contain canned mock titles or randomized slug suffixes not defined in `tech-insights.json`.
3. **Quiz Questions Hygiene:** No quiz question shall contain deterministic mock question templates (`"When addressing \"%\", which architectural strategy is optimal?"`) or mock deep dive explanation templates.
4. **Flashcard Hygiene:** No spaced repetition card shall contain boilerplate prompt templates generated during Gemini API outages.

#### Scenario: Dry-run analysis previews affected records without data mutation
- **WHEN** an operator runs the data hygiene tooling with `--dry-run`
- **THEN** the tooling counts all records matching tainted fallback signatures across `TermExplanationCaches`, `TechInsights`, `QuizQuestions`, `SpacedRepetitionCards`, and `DocumentChunks`
- **AND** emits a structured diagnostic count report
- **AND** rolls back the database transaction, guaranteeing zero data mutations.

#### Scenario: Transactional purge removes tainted data atomically
- **WHEN** an operator runs the data hygiene tooling with `--execute`
- **THEN** the tooling executes atomic `DELETE` statements inside a `BEGIN ... COMMIT` transaction
- **AND** removes all tainted records matching the hygiene criteria
- **AND** preserves all genuine user highlights, user profiles, and curated seed data.

---

### Requirement: Document Chunk Vector Completeness Invariant
Every document chunk in `DocumentChunks` SHALL possess a valid, non-null 768-dimensional float vector (`Embedding IS NOT NULL`) before being included in semantic vector similarity search or RAG retrieval pipelines. All `DocumentChunks` originate from user-imported library documents; there is no other chunk source.

#### Scenario: Verification of vector completeness post-maintenance
- **WHEN** post-maintenance integrity verification is executed
- **THEN** a query for `SELECT COUNT(*) FROM "DocumentChunks" WHERE "Embedding" IS NULL` returns exactly `0`
- **AND** an approximate nearest neighbor cosine similarity query using the `hnsw` index executes successfully without error.

---

### Requirement: Resilient Secondary Operation Fault Isolation
Application services performing secondary or auxiliary caching operations (such as embedding generation and cache persistence in `TermExplanationService`) SHALL isolate secondary database interactions within non-blocking exception handlers. Secondary caching failures SHALL NOT fail primary user-facing requests or discard valid LLM generation outputs.

#### Scenario: Auxiliary caching failure does not fail primary user operation
- **WHEN** a primary business operation succeeds (e.g. Gemini generates a term explanation) but secondary caching to PostgreSQL encounters a database exception
- **THEN** the application service catches and logs the exception without propagating an unhandled HTTP 500 error to the client
- **AND** returns the generated output to the user.

#### Scenario: Diagnostic logging on auxiliary caching failure
- **WHEN** a secondary caching failure occurs
- **THEN** the service logs a structured warning containing the entity identifier, error message, and context for operational observability.

### Requirement: System Settings, Notification Scheduling & Timezone Configuration
The Settings interface (`frontend/pages/settings.vue`) SHALL serve as the exclusive single source of truth for notification schedule configuration (`preferredStudyTime`, `streakAlertTime`) and timezone preferences (`timeZone`), adhering to the **Dev-Learning Studio** visual standard.

The Settings interface SHALL render on an Obsidian Canvas (`dark:bg-canvas`, `dark:bg-canvas-subtle`) and organize controls into `.glass-card` surfaces with hairline borders (`dark:border-white/[0.08]`):
1. **Appearance & Language**: Interface language switcher (`LocaleSelector.vue`) and color theme toggle (`ThemeToggle.vue`) with Studio hairline elevation.
2. **Web Push Notifications**: Push activation toggle with Electric Violet active state, push active status banner with subtle violet glow, study schedule time inputs, and IANA timezone selector.

The timezone options list SHALL be reactive and deduplicated, automatically incorporating the user's detected local timezone or saved profile timezone.

When the user selects a new timezone in `/settings`, the client SHALL automatically persist the selection to the backend (`PUT /api/v1/user/profile`), guaranteeing immediate server-side persistence matching the auto-save behavior of interface language and theme settings.

All user modifications to notification reminder timing and timezone detection SHALL occur within the Settings domain and be persisted via `PUT /api/v1/user/profile` or the Web Push subscription flow (`POST /api/v1/notifications/push/subscribe`).

#### Scenario: User configures study schedule and timezone in `/settings`
- **WHEN** an authenticated user adjusts their preferred study time, streak alert time, or timezone in `/settings` and clicks "Save Schedule"
- **THEN** the client dispatches `PUT /api/v1/user/profile` containing `{ preferredStudyTime, streakAlertTime, timeZone }`
- **AND** the server updates these preferences in PostgreSQL and returns `200 OK`.

#### Scenario: User updates Web Push subscription with timezone synchronization
- **WHEN** a user enables Web Push notifications in `/settings`
- **THEN** the client automatically includes the detected or selected IANA timezone identifier in the subscription request
- **AND** the backend updates `User.TimeZone` and `User.IsPushEnabled = true` simultaneously.

#### Scenario: User selects a new timezone from the dropdown
- **WHEN** a user changes the timezone in `frontend/pages/settings.vue` via `AppSelect`
- **THEN** the client immediately updates `timeZone.value` and automatically persists `{ timeZone }` to `PUT /api/v1/user/profile`
- **AND** displays a success toast confirmation to the user.

### Requirement: Zero-Repo-Footprint Live Production E2E Verification
The platform verification harness SHALL support running live end-to-end headless browser test suites against the production deployment (`https://techdaily.duckdns.org`) using an ephemeral runner outside the git repository (`/tmp/techdaily-live-e2e.mjs`) leveraging host pre-cached Chromium binaries without committing test scripts, configuration files, or temporary artifacts to the source repository.

The test suite SHALL validate critical production user journeys including:
1. **S1:** Authentication & Navigation Shell
2. **S2:** Reader & AI Term Explainer Modal (bilingual layout, geometry bounds, zero overflow)
3. **S3:** Notes & SM-2 Flashcard Creation (zero `[vue-i18n]` injection crash, success toast, review queue check)
4. **S4:** Settings & Web Push (schedule controls, timezone dropdown, Brave push service guidance)
5. **S5:** Decluttered Profile Form Save (absence of schedule inputs, absence of settings link, pure identity payload)

#### Scenario: Live execution of end-to-end critical journey test suite
- **WHEN** the ephemeral test runner is invoked from `/tmp/techdaily-live-e2e.mjs` against `https://techdaily.duckdns.org`
- **THEN** it executes scenarios S1 through S5 in headless Chromium resolved from host caches
- **AND** captures timestamped logs and failure screenshots in `/tmp/` upon any assertion failure
- **AND** generates an execution summary report in `/tmp/techdaily-live-e2e-report.json`.

#### Scenario: Repository cleanliness after live verification execution
- **WHEN** the live E2E test execution finishes (either passing or failing)
- **THEN** `git status` in the TechDaily repository demonstrates zero untracked test scripts, zero modified application files, and zero temporary test artifacts.

### Requirement: Resilient Test Push Dispatch & Standardized Error Contracts
The endpoint `POST /api/v1/notifications/push/test` SHALL isolate push delivery errors per subscription, automatically purge expired endpoints, update `User.IsPushEnabled = false` when all endpoints are pruned, and return standardized machine-readable envelopes (`code`, `error`, `details`) with `sent`, `total`, and `stalePurged` metrics.

The endpoint SHALL adhere to the following response contract:
1. **No Registered Subscriptions:** If the user has zero registered push subscriptions, the endpoint SHALL return `HTTP 400 Bad Request` with body:
   ```json
   {
     "code": "PUSH_NO_SUBSCRIPTIONS",
     "error": "No active push subscriptions found for this device.",
     "details": null
   }
   ```
2. **All Subscriptions Expired:** If all registered push subscriptions throw `WebPushSubscriptionExpiredException`, the endpoint SHALL purge the expired subscriptions, update `User.IsPushEnabled = false`, and return `HTTP 400 Bad Request` with body:
   ```json
   {
     "code": "PUSH_SUBSCRIPTION_EXPIRED",
     "error": "All push notification subscriptions for this device have expired. Please toggle notifications off and on to renew your browser subscription.",
     "details": {
       "sent": 0,
       "total": 1,
       "stalePurged": 1
     }
   }
   ```
3. **Successful Dispatch:** When at least one push notification is successfully dispatched, the endpoint SHALL return `HTTP 200 OK` with body:
   ```json
   {
     "success": true,
     "sent": 1,
     "total": 1,
     "stalePurged": 0
   }
   ```
4. **Mixed Dispatch (Partial Expiry):** When some subscriptions succeed and some throw `WebPushSubscriptionExpiredException`, the endpoint SHALL purge the expired subscriptions and return `HTTP 200 OK` with body:
   ```json
   {
     "success": true,
     "sent": 1,
     "total": 2,
     "stalePurged": 1
   }
   ```

#### Scenario: User sends test push with valid active subscription
- **WHEN** an authenticated user calls `POST /api/v1/notifications/push/test` with 1 active, valid subscription
- **THEN** the system dispatches the push payload via `IWebPushService`
- **AND** returns `HTTP 200 OK` with `{ "success": true, "sent": 1, "total": 1, "stalePurged": 0 }`.

#### Scenario: User sends test push with expired browser subscription
- **WHEN** an authenticated user calls `POST /api/v1/notifications/push/test` with 1 subscription that returns HTTP 410/404 from the push service
- **THEN** the endpoint catches `WebPushSubscriptionExpiredException`
- **AND** deletes the stale subscription from `UserPushSubscriptions`
- **AND** sets `user.IsPushEnabled = false`
- **AND** returns `HTTP 400 Bad Request` with code `PUSH_SUBSCRIPTION_EXPIRED`.

#### Scenario: User sends test push with multiple subscriptions where one is expired
- **WHEN** an authenticated user has 2 subscriptions (e.g. mobile and desktop), where mobile is expired (HTTP 410) and desktop is active (HTTP 200)
- **THEN** the endpoint purges the mobile subscription from `UserPushSubscriptions`
- **AND** successfully delivers the push notification to the desktop device
- **AND** preserves `user.IsPushEnabled = true` because 1 subscription remains
- **AND** returns `HTTP 200 OK` with `{ "success": true, "sent": 1, "total": 2, "stalePurged": 1 }`.

#### Scenario: User sends test push without any active subscriptions
- **WHEN** an authenticated user calls `POST /api/v1/notifications/push/test` but has zero subscriptions in `UserPushSubscriptions`
- **THEN** the endpoint returns `HTTP 400 Bad Request` with code `PUSH_NO_SUBSCRIPTIONS`.

---

### Requirement: Localized Settings Error Resolution & Token Expiration Guidance
The Settings interface (`frontend/pages/settings.vue`) SHALL use `useApiError.formatError` to resolve API error codes and server failures against the active locale, suppressing raw unlocalized RFC 7807 ProblemDetails strings.

When a push subscription is detected as expired (`PUSH_SUBSCRIPTION_EXPIRED`) or when the backend returns zero delivered notifications (`res.sent === 0`), the UI SHALL display clear, localized guidance prompting the user to toggle notifications off and on to renew their browser push token.

#### Scenario: User clicks test notification and receives successful delivery
- **WHEN** user clicks "Gửi Thông Báo Thử" and `sendTestPush` returns `{ success: true, sent: 1, ... }`
- **THEN** UI displays a success toast using `settings.web_push_test_success`.

#### Scenario: User clicks test notification with expired browser token
- **WHEN** user clicks "Gửi Thông Báo Thử" and the backend returns `PUSH_SUBSCRIPTION_EXPIRED`
- **THEN** UI displays an error or warning toast using `settings.web_push_test_expired`
- **AND** the toast text instructs the user to toggle the notification switch off and on to renew their browser push token.

#### Scenario: User clicks test notification during unhandled server failure
- **WHEN** user clicks "Gửi Thông Báo Thử" and the backend returns HTTP 500
- **THEN** `useApiError.formatError` resolves the error to `settings.web_push_test_error` or `api_errors.SERVER_ERROR`
- **AND** does NOT display the raw English title `"An unexpected error occurred while processing your request."` to a Vietnamese user.

#### Scenario: Test push response indicates zero sent notifications
- **WHEN** `sendTestPush` completes successfully without throwing but returns `sent: 0`
- **THEN** UI displays a warning toast using `settings.web_push_test_zero_sent`
- **AND** does NOT display a misleading success notification.

### Requirement: Pure OpenSpec Single Source of Truth Architecture
The platform SHALL maintain specifications, business constraints, and acceptance criteria exclusively within modular domain capability files in `openspec/specs/<capability>/spec.md` and active lifecycle changes in `openspec/changes/`. Monolithic legacy documentation directories (`docs/`) SHALL be completely retired, preventing desynchronization, dual sources of truth, and outdated developer context.

#### Scenario: Developer or AI agent inspects platform specifications
- **WHEN** a developer or AI agent queries platform capabilities, business rules, or acceptance criteria
- **THEN** specifications are resolved exclusively from modular domain files in `openspec/specs/` and active changes in `openspec/changes/`
- **AND** static legacy documentation directories such as `docs/` are absent from the repository.

#### Scenario: Developer or AI agent consults architecture invariants
- **WHEN** an AI agent or developer inspects non-negotiable architectural rules and anti-patterns
- **THEN** invariants are resolved from `AGENTS.md` (Sections 2 and 3) without requiring or loading monolithic markdown files (`docs/features.md`, `docs/api-design.md`, `docs/database-design.md`).

#### Scenario: Executable contracts serve as database and API truth
- **WHEN** an engineer or agent inspects endpoint signatures or data models
- **THEN** strongly-typed code in `TechDaily.Api/Endpoints/`, OpenAPI/Swagger specifications, EF Core Entity models, and database migrations serve as the definitive, executable implementation contracts.

### Requirement: Dev-Learning Studio Design System & Navigation Shell
The web frontend SHALL implement the **Dev-Learning Studio** visual language, replacing default Nuxt/VitePress documentation styles with a neutral obsidian dark-mode-first aesthetic, Deep Iris Violet branding, translucent hairline borders, decluttered glassmorphic surface elevations, and a keyboard-driven command navigation shell following the 60-30-10 color hierarchy:

1. **Design Tokens & Color Palette:**
   - The application theme in `tailwind.config.js` SHALL define semantic layers:
     - `canvas`: `#09090b` (main neutral dark obsidian background), `subtle: '#121215'` (primary card surface), `elevated: '#18181b'` (modals, dropdowns, popovers), `border: 'rgba(255, 255, 255, 0.08)'` (translucent hairline divider).
     - `brand`: Deep Iris Violet spectrum (`brand-500: '#7c3aed'`, `brand-400: '#a78bfa'`, `brand-600: '#6d28d9'`, `brand-glow: 'rgba(124, 58, 237, 0.35)'`).
     - `streak`: Ember Orange (`amber: '#f59e0b'`, `glow: 'rgba(245, 158, 11, 0.4)'`).
     - `cyber`: Cyber Cyan (`cyber-400: '#22d3ee'`, `cyber-500: '#06b6d4'`).
   - The typography SHALL standardize on crisp font tracking (`tracking-tight`), modern monospace accents, and responsive body scales following project typography invariants (body $\ge 14\text{px}$ on mobile, $\ge 16\text{px}$ on desktop/tablet).

2. **Hairline Borders & Elevation Utilities:**
   - Card and panel components SHALL utilize hairline borders (`border border-white/[0.08]` in dark mode, `border-slate-200/80` in light mode) and glassmorphism backdrop blur (`backdrop-blur-md` / `backdrop-blur-lg`) to provide visual separation and depth without muddy opaque backgrounds or ambient radial blur glows.

3. **Global Command Palette Navigation (`AppCommandPalette.vue`):**
   - The application shell SHALL include a global Command Palette modal accessible via keyboard shortcut (`Cmd+K` on macOS, `Ctrl+K` on Windows/Linux) or by clicking the topbar search input.
   - The palette SHALL support real-time fuzzy filtering of navigation destinations across core platform capabilities.

4. **Modernized Application Shell & Navigation (Zero-Shift Transitions):**
   - The topbar (`AppHeader.vue`) SHALL feature:
     - Prominent TechDaily monogram/logo with subtle glowing dot indicator.
     - Centered `⌘K Quick Jump` pill trigger button displaying localized placeholder and `⌘K` keyboard badge on desktop viewports.
     - Interactive streak pill displaying the user's active streak count with an amber glow flame icon.
     - Locale switcher (`LocaleSelector.vue`) with smooth `transition-colors` and user profile ring.
   - The navigation sidebar (`AppSidebar.vue`) links SHALL maintain a constant 2px left border geometry across both active and inactive states (`border-l-2 border-transparent` when inactive; `border-l-2 border-brand-500` when active) and constrain animations to `transition-colors`, eliminating horizontal layout shifting and border collapse flicker when navigating between routes.

5. **Universal Zero-Shift Segmented Controls & Tab Switchers:**
   - All segmented view switchers, tab bars, and mode toggles (`RoadmapViewSwitcher.vue`, `review.vue`, `quiz.vue`, `library.vue`, `profile.vue`) SHALL maintain a constant 1px border geometry across both active and inactive states (`border border-transparent` when inactive; `border border-slate-200/80 dark:border-white/[0.12]` or `dark:border-white/[0.06]` when active).
   - Inactive buttons in segmented controls SHALL pre-allocate `border border-transparent`, and transitions SHALL be strictly restricted to `transition-colors` (duration 150ms).
   - The system SHALL NEVER apply `transition-all` to segmented controls or tab switchers where border appearance or padding could be animated, completely eliminating the 1px twitch, flicker, and layout jump when switching views (e.g., between "Dạng Dòng Thời Gian" and "Dạng Sơ Đồ Tư Duy" in the roadmap).

6. **Floating Dropdown Isolation & Auto-Flip Collision Prevention:**
   - Floating dropdown popovers (`AppSelect.vue`) SHALL render via `<Teleport to="body">` with fixed positioning calculated from trigger bounding rect coordinates, rendering outside parent scroll containers (`overflow-y-auto`, `overflow: hidden`, `max-h-[90vh]`).
   - The dropdown popover SHALL NOT expand the scrollable height (`scrollHeight`) of its parent container or modal, preventing modal dialogs (`library.vue`) and page views (`settings.vue`) from spawning sudden vertical scrollbars or causing horizontal content jumps.
   - The dropdown popover SHALL automatically detect vertical viewport clearance: when the available space between the trigger bottom and the viewport bottom is insufficient (< 260px) and there is more space above, the popover SHALL flip upwards above the trigger, eliminating bottom clipping and viewport overflow.
   - When open, the floating popover SHALL update coordinates on window `scroll` (capture mode) and dismiss seamlessly on click-outside and `Escape`.

7. **Viewport & Modal Scrollbar Track Stability**:
   - The root `html` container SHALL declare `scrollbar-gutter: stable`, reserving space for the vertical scrollbar track at all times.
   - Scrollable modal dialog bodies and drawers (`overflow-y-auto`) SHALL include `scrollbar-gutter: stable`, ensuring that internal content additions or tab transitions do not produce horizontal layout shifts or jarring content reflows.

8. **Keyboard Accessibility & Focus Ring Standards (WCAG 2.1 AA)**:
   - Interactive elements (`button`, `a`, `input`, `textarea`, `select`, `[tabindex]`) SHALL provide prominent, high-contrast visual focus rings when navigated via keyboard (`:focus-visible`).
   - The keyboard focus ring SHALL utilize Electric Violet (`outline: 2px solid #8b5cf6; outline-offset: 2px;`) across both light and dark themes.
   - Pointer or touch click interactions SHALL NOT produce persistent sticky focus outlines, enforced via `:focus:not(:focus-visible) { outline: none; }`.

9. **Mobile Dynamic Viewport Height Standards**:
   - Full-height reading views, studio workspaces, and viewports SHALL employ dynamic viewport height units (`h-dvh` or `min-h-[100dvh]`) rather than static `h-screen` (`100vh`), preventing viewport clipping and overflow underneath mobile browser dynamic chrome.

10. **Semantic Overlay Z-Index Stacking Hierarchy**:
   - Overlay and floating layers SHALL adhere to a deterministic, semantic z-index scale:
     - Global Toast Notifications: `z-[9999]`
     - Global Command Palette (`⌘K`): `z-60`
     - Floating Dropdown Popovers (`AppSelect.vue`, `AppTimePicker.vue`): `z-[60]`
     - Full-screen Modals and Teleported Drawers: `z-50`
     - Contextual Tooltips and In-Page Menus: `z-40`
     - Sticky Header and Top Navigation Bars: `z-30`
     - In-Page Floating Action Bars and Canvas Controls: `z-10`

11. **Clean Engineering Iconography Standard**:
    - The application iconography SHALL standardize on `lucide-vue-next` following clean engineering aesthetics:
      - **Stroke Width**: Icons on navigation bars, Bento cards, action buttons, and input controls SHALL enforce a sleek 1.5px stroke weight (`:stroke-width="1.5"`), replacing clunky default 2px lines.
      - **3-Tier Sizing**: Micro metadata and inline tags SHALL use `w-3.5 h-3.5` (14px); interactive controls, inputs, and tabs SHALL use `w-4 h-4` (16px); feature tiles and studio section headers SHALL use `w-5 h-5` (20px).
      - **Standardized Icon Tile Container**: Feature cards and section banners SHALL house prominent icons within a standard glass tile container (`p-2.5 rounded-2xl bg-brand-500/10 border border-brand-500/20 text-brand-600 dark:text-brand-400 shrink-0`).
      - **Semantic Purpose**: The `Sparkles` icon SHALL NOT be used as a generic loading spinner or catch-all decoration. Loading states SHALL use dedicated `Loader2 class="animate-spin"`. Navigation and insights features SHALL use purposeful domain icons (e.g. `Compass` for Insights).
      - **Unified Palette**: Secondary metadata icons SHALL use neutral slate tones (`text-slate-400 dark:text-slate-500`), avoiding disparate rainbow icon fills across single cards.

12. **Native Form Controls & Color-Scheme Alignment**:
    - The application root (`html.dark`, `.dark`) and native input controls (`input[type="time"]`, `input[type="date"]`, `input[type="datetime-local"]`) SHALL declare `color-scheme: dark;` when operating in dark mode, ensuring that native browser popup dialogs and User-Agent Shadow DOM pickers render with dark background surfaces and high-contrast text.
    - Light mode (`html:not(.dark)`) SHALL declare `color-scheme: light;`.
    - Native calendar and clock picker indicators (`::-webkit-calendar-picker-indicator`) SHALL render with high contrast, brand accent styling, and `cursor: pointer` in dark mode.
    - All workspace loading states SHALL utilize dedicated `Loader2` spinners (`class="animate-spin"`) with 1.5px stroke weight, eliminating decorative sparkle animations for loading processes.

13. **Studio Native Time Input Architecture (`AppTimePicker.vue`)**:
    - The application SHALL provide a dedicated `AppTimePicker.vue` component rendering as an in-place native time input (`<input type="time">`) styled according to TechDaily form control standards, eliminating dropdown popovers, floating overlays, and duplicate time displays.
    - The input container SHALL adhere to standard input dimensions (`h-11`, `rounded-xl`, `border-slate-200/90 dark:border-white/[0.08]`, `bg-white dark:bg-canvas-subtle`) with an inset 1.5px stroke `Clock` icon on the left.
    - The component SHALL accept `modelValue: string | null | undefined`, sanitize input strings (`HH:mm`), and emit `update:modelValue` and `change` with 24-hour formatted time upon selection.
    - The native calendar/picker indicator icon SHALL remain clickable and adapt cleanly to Dark Mode via invert filter.
#### Scenario: User opens application in dark mode with new design tokens
- **WHEN** a user visits any page in dark mode
- **THEN** the body background is rendered with neutral dark obsidian `#09090b`
- **AND** primary buttons and active indicators display Deep Iris Violet `#7c3aed`
- **AND** card borders display translucent hairline styling (`border-white/[0.08]`) rather than solid gray borders.

#### Scenario: User triggers Command Palette via keyboard shortcut
- **WHEN** a user presses `Cmd+K` (on macOS) or `Ctrl+K` (on Windows/Linux) while on any page
- **THEN** the global Command Palette modal smoothly teleports into view
- **AND** the search input is focused immediately with the cursor ready
- **AND** background page scrolling is temporarily disabled.

#### Scenario: User searches and navigates via Command Palette
- **WHEN** the Command Palette is open and the user types `"graph"`
- **THEN** the results list filters instantaneously to show the Knowledge Graph destination
- **WHEN** the user presses `Enter` or clicks the result
- **THEN** the Command Palette closes
- **AND** the router navigates immediately to `/graph`.

#### Scenario: User closes Command Palette via Escape or backdrop click
- **WHEN** the Command Palette is open and the user presses `Escape` or clicks outside the modal
- **THEN** the modal closes cleanly and restores page focus without errors.

#### Scenario: Topbar search trigger on mobile viewport
- **WHEN** a user views the application on a mobile screen ($< 640\text{px}$)
- **THEN** the topbar renders a compact search icon trigger button
- **WHEN** tapped, it opens the full-screen or centered Command Palette.

#### Scenario: Modal locks body scroll without layout shift
- **WHEN** a user opens a modal, drawer, or the Command Palette (`Cmd+K`) on a desktop screen with a visible scrollbar
- **AND** the application sets `document.body.style.overflow = 'hidden'`
- **THEN** the root `html` retains its stable scrollbar gutter
- **AND** centered page containers (e.g., `max-w-6xl mx-auto`) experience zero horizontal layout shift ($0\text{px}$ shift).

#### Scenario: Keyboard user tabs through interactive elements
- **WHEN** a user navigates interactive buttons or links using the `Tab` key
- **THEN** each active element displays an Electric Violet 2px focus ring with 2px offset (`:focus-visible`)
- **WHEN** the user clicks an element with a mouse or tap pointer
- **THEN** no persistent outline or box-shadow ring remains visible.

#### Scenario: Mobile reader renders on dynamic viewport
- **WHEN** a user opens the reader view (`/read/[bookId]`) on a mobile browser with dynamic address bars (e.g. iOS Safari)
- **THEN** the reader container scales to dynamic viewport height (`h-dvh`)
- **AND** the top navigation bar and bottom pagination footer remain fully visible within the active screen area without being concealed by the browser UI.

#### Scenario: Layer stacking order across simultaneous overlays
- **WHEN** a toast notification fires while the Command Palette and a contextual popover are visible
- **THEN** the Toast (`z-[9999]`) renders above the Command Palette (`z-60`), which renders above any standard modal or drawer (`z-50`), preventing visual collision or z-index clipping.

#### Scenario: User opens custom dropdown inside an overflow-y-auto modal
- **WHEN** user clicks an `AppSelect` dropdown inside the document import modal (`library.vue`)
- **THEN** the options listbox is teleported to `document.body` with fixed viewport coordinates directly aligned with the trigger button
- **AND** the modal's `scrollHeight` does not expand and no new vertical scrollbar is spawned
- **AND** the options listbox is completely visible above the modal overlay without being clipped by the modal's bottom border.

#### Scenario: User opens dropdown near the bottom of the viewport
- **WHEN** user clicks the timezone `AppSelect` near the bottom of `settings.vue` where bottom clearance is less than 260px
- **THEN** the popover automatically flips upwards above the trigger button
- **AND** the page does not expand downwards or trigger a browser scrollbar jump.

#### Scenario: User switches views in Roadmap view switcher
- **WHEN** user clicks between "Dạng Dòng Thời Gian" (Timeline) and "Dạng Sơ Đồ Tư Duy" (Mindmap)
- **THEN** both buttons maintain identical 1px border geometry (`border border-transparent` when inactive, `border dark:border-white/[0.06]` when active)
- **AND** color transitions occur via `transition-colors` without any 1px layout twitch, geometry shift, or visual flicker.

#### Scenario: User opens custom AppSelect dropdown in dark mode
- **WHEN** user clicks or taps the custom `AppSelect` trigger on `/profile`, `/settings`, `/quiz`, or `/library`
- **THEN** a floating listbox popover smoothly opens anchored below the trigger
- **AND** the popover renders with studio glass-panel elevation (`dark:bg-canvas-elevated`, `dark:border-white/[0.08]`, `shadow-2xl`)
- **AND** options render as styled studio cards without delegating rendering to the host operating system window manager.

#### Scenario: User navigates and selects option via keyboard
- **WHEN** the `AppSelect` dropdown is focused and user presses `ArrowDown` or `ArrowUp`
- **THEN** visual highlight moves sequentially between options with `:focus-visible` studio tokens
- **WHEN** user presses `Enter` or `Space` on an option
- **THEN** the value is updated via `v-model`, the active selection shows a checkmark indicator, and the dropdown closes.

#### Scenario: User dismisses AppSelect dropdown via Escape or outside click
- **WHEN** the `AppSelect` dropdown is open and the user presses `Escape` or clicks anywhere outside the component
- **THEN** the dropdown closes immediately and returns focus cleanly to the trigger button.

#### Scenario: Universal code block terminal surface consistency across routes
- **WHEN** a user views a code block in the GitBook reader (`/read/[bookId]`), daily focus reader (`/today`), or interview scenario challenge
- **THEN** the code block renders inside a `dark:bg-canvas-subtle` container with `dark:border-white/[0.08]` hairline border
- **AND** displays the glassmorphic terminal header with traffic-light window dots, Deep Iris Violet language telemetry, and glassmorphic copy button
- **AND** syntax highlighting renders on a transparent background matching the container obsidian canvas.

#### Scenario: Universal form select styling across themes
- **WHEN** a user views or interacts with any `<select>` input control across the application (e.g., target role in `/profile`, book selector in `/quiz`, timezone in `/settings`, or category in `/library`)
- **THEN** default OS/browser appearance is suppressed (`appearance: none`)
- **AND** a custom theme-calibrated SVG dropdown chevron renders on the right side without colliding with option text
- **AND** dropdown `<option>` items render with crisp contrast in both Light Mode (`#ffffff` background) and Dark Mode (`#18181b` canvas-elevated background).

#### Scenario: Icons render with refined 1.5px stroke weight and semantic loading spinners
- **WHEN** a user navigates between studio workspaces (Today, Quiz, Insights, Library, Reader)
- **THEN** interactive icons render with a sleek 1.5px stroke weight
- **AND** loading states display dedicated `Loader2` spinners without using spinning sparkle icons.

#### Scenario: User opens native time picker in dark mode
- **WHEN** a user clicks on a native time input control (such as preferred study time in `/settings`) while the application is in dark mode
- **THEN** the native browser dropdown picker renders in dark theme with dark canvas background and high-contrast text
- **AND** the picker does not flash a stark white (`#ffffff`) background.

#### Scenario: Daily focus workspace renders clean engineering loading state
- **WHEN** a user visits the daily focus workspace (`/today`) while daily topics are loading
- **THEN** the loading container displays a `Loader2` spinner with 1.5px stroke weight rather than a spinning sparkle icon.

#### Scenario: User changes time via native AppTimePicker control
- **WHEN** user selects or types a new time `20:00` into the native time input on `/settings`
- **THEN** the component emits `update:modelValue` with `20:00`
- **AND** the input value reflects the update immediately in-place.

#### Scenario: User navigates native AppTimePicker on mobile device
- **WHEN** user taps the time input on a touch screen
- **THEN** the device's native time picker interface appears
- **AND** confirming the selection updates the model value with zero layout shifting.
---

### Requirement: Home Command Center Dashboard & Zero-Scroll Desktop Layout
The root route `/` SHALL host the primary **Home Command Center Dashboard** (`frontend/pages/index.vue`), presenting an executive overview of daily momentum, active reading slice, scenario drill, retention metrics, 7-day consistency, and knowledge cosmos connectivity with clean visual decluttering:

1. **Information Architecture & Action Stage Structure:**
   - **Component Organization & Decoupling:** The Home Dashboard component SHALL reside in `frontend/components/dashboard/HomeBentoDashboard.vue`, cleanly decoupled from the reading focus studio components in `frontend/components/today/`.
   - **Welcome Banner:** Displays personalized greeting (`"Welcome Back, {Name}!"`) and dynamic document progress pill (`"Slice {currentChunkOrder} / {totalChunks}"` / `"Lát cắt {currentChunkOrder} / {totalChunks}"`). The banner SHALL NOT include an "Ask AI Explainer" button and SHALL NOT display ambient radial blur glows.
   - **Active Reading Hero (Card A):** In the left 2-column Action Stage, Card A SHALL render the user's active document slice, displaying book title, chapter title, summary, estimated read time, slice progress percentage, and a prominent `"Continue Reading →"` CTA button navigating to `/read/${bookId}?slice=${currentChunkOrder}`. The header of Card A SHALL NOT display daily drill scores or quiz completion badges.
   - **Scenario Challenge & Practice Cockpit (Card B):** Below Card A in the Action Stage, Card B SHALL render the daily technical dilemma or architectural scenario, displaying practice badge, curriculum day, scenario question title, situation teaser, semantic drill status badge, and an actionable CTA button (`"Solve Challenge →"` when pending, or `"Review Solution →"` when completed).
   - **Semantic Drill Status Badges:** The daily drill status indicator SHALL enforce accurate semantic states:
     - When pending/unsubmitted: Renders an amber status badge indicating point reward (`+10 Points` / `+10 Điểm thưởng`) with a target icon.
     - When completed with correct answer (`Score > 0`): Renders an emerald success badge (`✓ Completed: 10/10` / `✓ Hoàn Thành: 10/10`) with a checkmark icon.
     - When completed with incorrect answer (`Score == 0`): Renders an amber/rose status badge (`✗ Needs Review: 0/10` / `✗ Chưa Đạt: 0/10`) with an alert or cross icon, strictly prohibiting green styling and checkmark icons for zero scores.
   - **Theme-Resilient Itinerary Strip Pill Contrast:** The itinerary strip pills in Card B (`1 Core Reading`, `1 Architecture Drill` / `1 Bài đọc cốt lõi`, `1 Thử thách tình huống`) SHALL enforce theme-resilient styling (`dark:bg-white/[0.04] dark:border-white/[0.06] dark:text-slate-200` in dark mode, and `bg-slate-100 text-slate-700 border-slate-200/80` in light mode). The pills SHALL NOT employ high-opacity light-mode backgrounds on dark canvases that produce unreadable washed-out light-gray boxes with low-contrast text during route transitions, theme synchronization delays, or browser history restoration.
   - **Active Recall & Concentric Metrics:** Renders dual concentric SVG rings for daily study pace and SM-2 retention health, constrained in height to prevent stretching.
   - **7-Day Consistency Matrix:** Renders weekly completion dots and active streak flames with freeze credit indicators.
   - **Live Knowledge Graph Breakdown (Card E):** In the right telemetry dock, Card E (`DomainConstellationCard.vue`) SHALL render a dynamic personal knowledge breakdown table displaying real telemetry derived from the user's graph data (`graphStore.rawData`):
     - Total Spaced Repetition flashcards (`card` count).
     - Saved technical highlights & reflections (`highlight` count).
     - Completed document slices (`chunk` count).
     - Live connected concepts count (`TotalNodes`) and semantic relations count (`TotalEdges`).
     - A direct link to the interactive 3D Cosmos (`/graph`).
     - Card E SHALL NOT render hardcoded, static SVG vertices or unreactive placeholder pillar illustrations.

2. **Crash-Free Lifecycle, Store Hardening & History Revalidation:**
   - When querying Spaced Repetition deck stats, the component SHALL safely invoke valid `useReviewStore` methods (`fetchDeckCards({ pageSize: 1 })` or `fetchReviewDeck()`) and read counts from `deckStatistics` and `totalCardsDue` with defensive fallbacks, NEVER calling non-existent methods or throwing unhandled synchronous exceptions.
   - When querying Knowledge Graph data, the component SHALL read from `graphStore.rawData` with defensive fallbacks.
   - Full page refreshes (F5) and direct URL navigation to `/` SHALL render the dashboard reliably with zero uncaught runtime errors and zero redirection to `error.vue` (500 Internal Server Error).
   - **Browser History & bfcache Revalidation:** The Home Dashboard SHALL automatically revalidate daily focus and drill state upon route activation and browser history popstate / `pageshow` navigation. When returning to `/` via forward/back navigation or mouse macro buttons, the dashboard SHALL update drill status, points reward badges, and active scenario text to match the latest user progress.
   - **Optimistic In-Place Revalidation:** When cached data is already present in memory, revalidation SHALL execute in the background without clearing the rendered UI, flashing skeleton placeholders, or rendering full-page loading spinners.
3. **Zero-Scroll Single-Screen Desktop Layout Invariant:**
   - On desktop screens ($\ge 1024\text{px}$), the dashboard container and column flexboxes SHALL be top-aligned (`justify-start`) with consistent, snug vertical gaps (`gap-3.5 sm:gap-4`), preventing cards from scattering or dispersing to the vertical extremes on tall displays while fitting entirely within the viewport (`h-[calc(100vh-3.5rem)]`) with zero required scrolling.
   - The dual-card Action Stage (Cards A & B) and the triple-card Telemetry Dock (Cards C, D & E) SHALL align vertically without large empty voids.
   - On mobile ($< 640\text{px}$) and tablet ($640\text{px} - 1023\text{px}$) viewports, the layout SHALL transition to a natural vertically scrollable stack.

4. **Global Navigation Alignment:**
   - The desktop sidebar (`AppSidebar.vue`) and mobile navigation drawer SHALL represent `/` as the primary `"Dashboard"` / `"Home"` entry and `/today` as `"Today's Focus"` / `"Focus Studio"`.
   - The command palette (`AppCommandPalette.vue`) SHALL register `/` as the primary Dashboard route.
   - The global top header (`AppHeader.vue`) SHALL render dynamic slice progress without hardcoded `/ 30` boundaries.

#### Scenario: Authenticated user visits root route /
- **WHEN** an authenticated user navigates to `/`
- **THEN** the system renders the Home Command Center Dashboard
- **AND** the Welcome Banner displays the user's greeting without an AI explainer button
- **AND** all metrics and active curriculum cards populate.

#### Scenario: Single-screen desktop presentation
- **WHEN** the dashboard is viewed on a desktop viewport ($\ge 1024\text{px}$)
- **THEN** the entire dashboard container fits within the viewport height without vertical scrolling
- **AND** the Concentric Metric Card, 7-Day Consistency Matrix, and Knowledge Graph Constellation are simultaneously visible above the fold.

#### Scenario: User clicks Continue Reading on Home Dashboard
- **WHEN** the user clicks "Continue Reading" on the active reading slice card
- **THEN** the router navigates to `/read/${bookId}?slice=${currentChunkOrder}`
- **AND** the GitBook reader renders the document positioned at that active slice.

#### Scenario: User clicks Solve Challenge on Home Dashboard
- **WHEN** the user clicks "Solve Challenge" on the scenario drill card
- **THEN** the router navigates to `/today?tab=challenge`
- **AND** the Focus Studio opens with the architectural challenge pane active.

#### Scenario: Authenticated user loads or refreshes the Home Dashboard
- **WHEN** an authenticated user navigates directly to `/` or performs a browser refresh (F5)
- **THEN** the server and client render the Home Bento Dashboard without triggering unhandled JavaScript lifecycle exceptions or navigating to the 500 error boundary page.

#### Scenario: User inspects the Domain Knowledge Constellation card
- **WHEN** user views Card E on the Home Dashboard
- **THEN** the card renders a live personal knowledge breakdown table displaying real user learning metrics (flashcards, notes, slices, connected concepts, relations)
- **AND** does NOT render a static hardcoded SVG constellation of predefined points
- **AND** the "Open 3D Cosmos" header link remains stable in position when hovering anywhere on the card.

#### Scenario: Store data is initially empty or loading
- **WHEN** store data is in a loading or empty state during dashboard initialization
- **THEN** the dashboard renders graceful fallbacks for metrics, cards, and constellation telemetry without throwing `TypeError` or breaking layout geometry.

#### Scenario: User views two distinct action cards in core action stage
- **WHEN** an authenticated user navigates to `/`
- **THEN** the Action Stage renders Card A (Active Reading Hero) containing chapter title, summary, reading time, progress bar, and "Continue Reading" button
- **AND** renders Card B (Today's Practice) containing scenario dilemma title, situation teaser, and practice CTA button
- **AND** the header of Card A contains zero daily drill status or score badges.

#### Scenario: Incorrect drill submission reflects non-success status badge
- **GIVEN** a user has submitted today's daily drill with an incorrect answer resulting in `Score = 0`
- **WHEN** the user views the Home Dashboard
- **THEN** Card B renders a non-success status badge displaying `0/10` with amber/rose styling and an alert/cross icon
- **AND** does NOT render an emerald green checkmark icon or success badge.
#### Scenario: User navigates back to Home Dashboard via browser history or mouse forward/back buttons
- **GIVEN** a user completes a daily drill or updates their study progress on `/today`
- **WHEN** the user navigates back to `/` using browser back/forward buttons or mouse macro keys
- **THEN** the system automatically triggers background revalidation of today's focus data
- **AND** updates Card B drill status badge to reflect completion without requiring a full page refresh
- **AND** maintains current dashboard layout without displaying full-screen loading spinners.

#### Scenario: Itinerary strip pills render high contrast across theme states
- **WHEN** Card B is rendered on the Home Dashboard in dark mode or light mode
- **THEN** the itinerary strip pills render with high-contrast text against their container background
- **AND** do NOT render washed-out light-gray backgrounds with matching light-gray text during transitions or bfcache restorations.

#### Scenario: Background revalidation preserves existing UI without layout shift
- **GIVEN** the dashboard is already displaying cached focus data
- **WHEN** background revalidation is executed
- **THEN** existing cards and metrics remain rendered in place
- **AND** update seamlessly once the revalidation response completes.

### Requirement: Global Error Experience & Authentication Studio Layout
The global error boundary page (`frontend/error.vue`) and authentication views (`frontend/pages/login.vue`) SHALL adhere to the **Dev-Learning Studio** visual theme:

1. **Global Error Page Refinement (`error.vue`):**
   - The error page SHALL render over `dark:bg-canvas` (`#09090b` obsidian base) instead of legacy slate.
   - The central error card SHALL utilize `.glass-panel` elevation with translucent hairline borders (`border-white/[0.08]`).
   - Legacy Emerald styling (`bg-emerald-600`, `text-emerald-400`) SHALL be replaced with Deep Iris Violet (`brand-600` / `brand-500`) for primary action buttons (`Back to Daily Practice`) and status code badges.

2. **Authentication Studio Modernization (`login.vue`):**
   - The login/register form card SHALL render using `.glass-panel` over `dark:bg-canvas`.
   - The authentication mode switcher (`Sign In` / `Register`) SHALL feature clean glass tab styling.
   - Text input fields SHALL render with subtle dark glass backgrounds (`bg-white/[0.04] dark:bg-canvas-subtle`) and hairline borders (`border-white/[0.08]`).

#### Scenario: User encounters system error or 404
- **WHEN** an unhandled error or missing page occurs
- **THEN** the system displays the error boundary page over a neutral obsidian canvas
- **AND** the primary action button displays Deep Iris Violet without legacy emerald colors.

#### Scenario: User visits login page
- **WHEN** a visitor navigates to `/login`
- **THEN** the authentication card displays glass panel styling with refined brand accents.

---

### Requirement: Interactive API Documentation & OpenAPI Explorer
The backend SHALL generate OpenAPI 3.1 metadata and serve Scalar at `/scalar/v1` during development, with JWT Bearer input, concise navigation, complete response schemas/status codes and automated TypeScript generation.

1. **Security and authorization:** `/openapi/v1.json` SHALL define `components.securitySchemes.Bearer` and document-level `security: [{ "Bearer": [] }]` so Scalar injects the supplied token.
2. **Operation copy:** Minimal API summaries SHALL be concise human-readable 2–5 word titles. Detailed behavior, invariants and limits SHALL remain in descriptions. Every endpoint, including Library, Notes and health, SHALL declare tags, summary and description. `/health` SHALL be categorized as System Diagnostics & Health with summary System Health & Database Liveness.
3. **Legacy documentation URLs:** `/swagger` and `/swagger/index.html` SHALL return HTTP 302 to `/scalar/v1` and remain excluded from OpenAPI. Existing project documentation SHALL reference Scalar and `/openapi/v1.json`.
4. **Canonical frontend generation:** `npm run gen:api` SHALL use openapi-typescript to query the running backend and output `frontend/app/types/api.generated.ts`, not a second `frontend/types/api.generated.ts`. Generated category contracts SHALL use UUIDs and descriptors.
5. **Typed bodies:** Every payload-producing endpoint SHALL declare a named concrete success DTO, including authentication, notifications, profile, AI health and health probes. Non-JSON responses such as Markdown export SHALL declare their actual content type/status.
6. **Error contracts:** All producible statuses SHALL be documented. Authenticated operations include 401, input validation includes 400 and identifier lookup includes 404. Domain/validation failures SHALL use RFC 7807 application/problem+json with a stable code, not anonymous code/error JSON.
7. **Runtime/documentation parity:** Resource creation returning its representation SHALL use 201 and Location where a canonical URL exists; bodyless mutations 204; payload reads/commands 200. Session endpoints retain 200. Documented and runtime status sets SHALL match.
8. **Technology-agnostic API:** No operation copy SHALL reference the retired fixed 30-day curriculum; no GET curriculum/roadmap endpoint SHALL appear. Roadmap data continues to derive from owned books and ordered chunks.

#### Scenario: Developer accesses interactive API documentation in development
- **WHEN** a developer opens `/scalar/v1` in development
- **THEN** Scalar uses the Moon dark theme and concise sidebar operation titles without multi-sentence wrapping.

#### Scenario: Developer authorizes API requests via JWT Bearer in Scalar
- **WHEN** a valid token is entered in Scalar
- **THEN** subsequent requests include the Authorization Bearer header.

#### Scenario: Legacy Swagger URL is requested
- **WHEN** `/swagger` or `/swagger/index.html` is requested
- **THEN** HTTP 302 redirects to Scalar and the redirect routes are absent from its index.

#### Scenario: Frontend developer generates OpenAPI TypeScript types
- **WHEN** a developer runs `npm run gen:api` from frontend with the backend running
- **THEN** it queries `http://localhost:5000/openapi/v1.json`
- **AND** writes all endpoint paths/request/response schemas to `frontend/app/types/api.generated.ts` without a competing generated file.

#### Scenario: Developer inspects an authenticated read operation in Scalar
- **WHEN** an authenticated read is inspected
- **THEN** its 200 response displays the concrete DTO fields and its 401 response uses problem details rather than an empty No Body panel.

#### Scenario: Developer inspects and calls a resource-creation operation
- **WHEN** a resource-creation operation is inspected and invoked
- **THEN** documented and runtime responses both use 201 with the concrete created-resource body.

#### Scenario: Endpoint returns a domain error
- **WHEN** a domain or validation error occurs
- **THEN** its problem+json body contains the domain code and its status is documented for the operation.

#### Scenario: Curriculum roadmap operation copy is technology-agnostic
- **WHEN** Scalar and the OpenAPI document are inspected
- **THEN** no GET curriculum/roadmap operation or fixed 30-day curriculum copy appears.

### Requirement: Frontend Composable Utilities & DOM Lifecycle Hygiene
The web frontend SHALL integrate `@vueuse/nuxt` to standardize declarative DOM event listeners, outside-click detection, debounce utilities, asynchronous interval timers, delayed prefetch lookahead timers, and clipboard interactions across Vue components. Components requiring document-level event listeners, outside-click triggers, window resize tracking, global keyboard shortcuts, repeating interval timers, debounced search queries, or delayed lookahead prefetching MUST use VueUse composables (`onClickOutside`, `useEventListener`, `useDebounceFn`, `useIntervalFn`, `useTimeoutFn`, `useClipboard`) rather than manual `document.addEventListener`, `window.addEventListener`, `setInterval`, or `setTimeout` bindings to eliminate memory leaks, timer pollution, and ensure SSR hydration safety. Furthermore, heavy third-party canvas or rendering instances (such as Cytoscape `Core` or Three.js objects) SHALL be wrapped in `shallowRef` rather than deep `ref` to prevent recursive reactive proxying.

#### Scenario: User clicks outside a floating dropdown or modal
- **WHEN** a component utilizing `onClickOutside` (such as `AppSelect.vue` or `QuickHelpModal.vue`) is open and user clicks outside its target boundary
- **THEN** the component state closes smoothly without throwing SSR mismatch warnings or leaving unmanaged event listeners on unmount.

#### Scenario: Keyboard shortcuts and window event listeners detach cleanly
- **WHEN** a component registering window shortcuts via `useEventListener` is unmounted
- **THEN** all associated event listeners are automatically detached by VueUse without manual `onBeforeUnmount` boilerplate.

#### Scenario: Heavy graph canvas instance uses shallowRef
- **WHEN** `pages/graph.vue` initializes and stores the Cytoscape `Core` instance
- **THEN** the reference is stored using `shallowRef` to avoid recursive proxy overhead
- **AND** graph canvas interactions and layout calculations execute without Vue reactivity lag.

#### Scenario: Mindmap drag-to-pan listeners manage lifecycle safely
- **WHEN** user initiates dragging or touch panning in `RoadmapMindmapCanvas.vue`
- **THEN** mouse and touch movement listeners are managed via `useEventListener`
- **AND** all event listeners are cleanly detached upon pan release or component unmount.

#### Scenario: Page dropdown menus utilize onClickOutside for outside-click dismissal
- **WHEN** the slice selection menu in `pages/today.vue` or track menu in `pages/roadmap.vue` is open and user clicks outside
- **THEN** the menu closes cleanly via `onClickOutside` without manual document event listeners.

#### Scenario: Global command palette and graph drawers manage keyboard shortcuts via useEventListener
- **WHEN** `AppCommandPalette.vue` or `GraphDetailDrawer.vue` binds keyboard triggers (such as `Cmd+K` or `Escape`)
- **THEN** the shortcuts are attached using `useEventListener`
- **AND** all event listeners are automatically released upon unmount without manual removal boilerplate.

#### Scenario: Custom select dropdown manages window scroll and resize via useEventListener
- **WHEN** `AppSelect.vue` opens its floating options menu
- **THEN** window `scroll` and `resize` listeners tracking the floating trigger position are managed via declarative `useEventListener`
- **AND** all listeners are automatically released upon dropdown closure or component unmount without manual `removeEventListener` calls.

#### Scenario: 2D graph canvas manages resize responsiveness via useEventListener
- **WHEN** `GraphCanvas.vue` is mounted
- **THEN** window `resize` events triggering canvas relayout are managed via `useEventListener`
- **AND** unmounting the canvas cleanly releases the window resize listener alongside Cytoscape instance destruction.

#### Scenario: Reader pane typography popover and document clicks manage lifecycle cleanly
- **WHEN** `DocReaderPane.vue` opens its typography settings or selection menu
- **THEN** typography popover dismissal uses `onClickOutside` and keydown shortcuts use `useEventListener`
- **AND** all document click and keydown bindings detach automatically upon component unmount.

#### Scenario: Insights feed and review tabs handle navigation shortcuts via useEventListener
- **WHEN** user navigates cards in `pages/insights.vue` or switches tabs in `pages/review.vue` using keyboard navigation
- **THEN** window `keydown` listeners are registered via `useEventListener`
- **AND** all listeners detach automatically upon leaving the respective page routes.

#### Scenario: AI synthesis elapsed progress timer operates via useIntervalFn with automatic cleanup
- **WHEN** `AISynthesisCard.vue` tracks generation progress and timeout status
- **THEN** the 1-second timer interval is managed via `useIntervalFn`
- **AND** the interval automatically pauses or tears down on component unmount without unmanaged `setInterval` loops.

#### Scenario: Search input debouncing across views operates via useDebounceFn
- **WHEN** user types queries into search inputs in `pages/review.vue`, `pages/notes.vue`, or `components/roadmap/RoadmapMindmapCanvas.vue`
- **THEN** debounce delays are managed with `useDebounceFn`
- **AND** pending calls cancel cleanly without manual mutable timeout ID management.

#### Scenario: Code and term clipboard copying provides reactive feedback via useClipboard
- **WHEN** user clicks copy on `ShikiCodeBlock.vue` or `TermExplainerModal.vue`
- **THEN** clipboard writing and temporary copied status are managed via `useClipboard`
- **AND** copied visual state reverts automatically after the configured duration without manual `setTimeout` references.

#### Scenario: Library in-progress books and upload status poll via useIntervalFn with auto-teardown
- **WHEN** `pages/library.vue` initiates polling for PDF processing status or background processing books
- **THEN** repeating polling calls are managed via `useIntervalFn`
- **AND** all intervals automatically terminate upon component destruction without dangling background requests.

#### Scenario: Next-day pacer slice prefetching executes via useTimeoutFn
- **WHEN** `pages/today.vue` schedules prefetching for the next day's reading slice after initial focus load
- **THEN** the 2500ms delay is governed by `useTimeoutFn`
- **AND** pending prefetch timers cancel cleanly upon route changes or locale switching.

#### Scenario: Immersive reader lookahead slice prefetching executes via useTimeoutFn
- **WHEN** `pages/read/[bookId].vue` finishes rendering the active slice and schedules background lookahead prefetching
- **THEN** the 2500ms lookahead delay is governed by `useTimeoutFn`
- **AND** slice navigation immediately cancels pending prefetch calls to prevent redundant network fetches.

#### Scenario: External authentication SDK readiness polling executes via useIntervalFn
- **WHEN** `pages/login.vue` polls for third-party OAuth script readiness
- **THEN** the readiness polling is managed via `useIntervalFn` with bounded retry counts and automatic timer cessation.

### Requirement: Application Shell Navigation & Brand Logo Routing
The application shell topbar (`AppHeader.vue`) SHALL provide intuitive, direct navigation back to the user's primary dashboard overview. Clicking the primary TechDaily brand logo and monogram in the top header SHALL navigate to the root Home Bento Dashboard (`/`) rather than an internal practice subroute.

1. **Brand Identity & Emblem**:
   - The topbar (`AppHeader.vue`) and mobile navigation drawer SHALL render the **Stitch Developer Emblem**:
     - Squircle boundary with dark obsidian gradient (`#151419` to `#08080a`) and subtle violet border stroke.
     - Symmetrical regular hexagon ring with electric violet gradient (`#c4b5fd` to `#5b21b6`).
     - Inner concentric hairline hexagon for architectural precision.
     - Symmetrical left and right code brackets (`< >`) flanking the core.
     - Central glowing memory nucleus node with soft ambient radial halo.
   - The brand title SHALL display "TechDaily" with high-contrast gradient text.

#### Scenario: Brand logo navigation returns user to home dashboard
- **WHEN** a user clicks the TechDaily brand logo in the top application header (`AppHeader.vue`)
- **THEN** the application navigates to the root Home Bento Dashboard (`/`) instead of `/today`.
- **AND** the emblem renders the Stitch Developer Emblem with crisp vector lines.

### Requirement: Modernized Mobile Navigation Drawer & Cross-Device Parity
The mobile slide-out navigation drawer (`AppHeader.vue`) SHALL provide 100% visual and functional parity with the desktop sidebar (`AppSidebar.vue`), adhering to the **Dev-Learning Studio** design tokens, zero-shift active link geometry, unified route structure, and complete localization across all supported locales:

1. **Navigation Structure & Route Completeness**:
   - The mobile drawer SHALL render the identical structured navigation groups as the desktop sidebar:
     - **Practice (`nav.group_practice`)**: Dashboard (`/`, `LayoutGrid`), Today's Focus (`/today`, `Target`), Roadmap (`/roadmap`, `Map`), Quiz (`/quiz`, `HelpCircle`), Spaced Review (`/review`, `Layers`).
     - **Knowledge (`nav.group_knowledge`)**: Insights (`/insights`, `Compass`), Document Library (`/library`, `BookOpen`), Study Notes (`/notes`, `Highlighter`), Knowledge Graph (`/graph`, `Network`).
     - **Account (`nav.group_account`)**: Profile (`/profile`, `User`), Settings (`/settings`, `Settings`).
   - The mobile drawer SHALL NEVER omit the root Dashboard (`/`) route.

2. **Accurate Active Route Matching**:
   - The route active check (`isLinkActive`) SHALL distinguish between `/` and `/today`:
     - When route path is `/`, only the Dashboard link SHALL be marked active.
     - The Today link SHALL NOT be marked active when the user is on the root path `/`.
     - Subroutes for `/today`, `/library` (including `/read`), and `/graph` SHALL remain active when viewing child content.

3. **Design Tokens & Surface Elevation**:
   - The mobile drawer container SHALL use unified theme tokens:
     - Drawer container: `bg-white/95 dark:bg-canvas-subtle/95 backdrop-blur-md` with `border-r border-slate-200/80 dark:border-white/[0.08]`.
     - Drawer overlay: `bg-slate-950/75 backdrop-blur-sm touch-none`.
     - Backdrop and content transitions SHALL use smooth hardware-accelerated animations (`animate-in slide-in-from-left duration-200`).

4. **Brand Header Realignment**:
   - The drawer header SHALL display the canonical TechDaily brand mark with the Deep Iris Violet gradient: `bg-gradient-to-tr from-brand-600 via-brand-500 to-indigo-400` with white `BookOpen` icon (`w-4 h-4 :stroke-width="1.5"`).
   - The drawer brand title SHALL render `TechDaily` with the gradient text styling matching the desktop header, and SHALL NOT use hardcoded `"TechDaily Menu"` English text.
   - The close button (`X`) SHALL provide accessible hover states (`hover:bg-slate-100 dark:hover:bg-canvas-elevated`).

5. **Zero-Shift Active Link Geometry**:
   - Navigation links in the mobile drawer SHALL maintain a constant 2px left border geometry across both active and inactive states:
     - Inactive: `border-l-2 border-transparent text-slate-600 dark:text-slate-400 hover:bg-slate-100/70 dark:hover:bg-white/[0.04] hover:text-slate-900 dark:hover:text-slate-100 font-medium`.
     - Active: `border-l-2 border-brand-500 bg-brand-500/10 dark:bg-white/[0.06] text-brand-600 dark:text-white font-semibold shadow-sm`.
   - Active link icons SHALL use `text-brand-600 dark:text-brand-400`; inactive icons SHALL use `text-slate-400 dark:text-slate-500`.
   - All navigation icons SHALL enforce sleek `:stroke-width="1.5"`.

6. **Localized User Profile Footer Card**:
   - When authenticated, the pinned bottom card SHALL use `bg-slate-100/90 dark:bg-canvas-elevated/80 border border-slate-200/80 dark:border-white/[0.06] rounded-2xl p-3`:
     - User initial avatar in a circular brand container.
     - User display name with truncate and high-contrast text (`text-slate-900 dark:text-white`).
     - Log Out action button localized via `$t('nav.logout')` (e.g. "Đăng xuất" in Vietnamese), with a clean icon or styled action button instead of raw hardcoded English text.
   - When unauthenticated, the bottom card SHALL render a full-width login button localized via `$t('nav.login')`.

7. **Lifecycle & Viewport Hygiene**:
   - Clicking any navigation item or close button SHALL immediately dismiss the mobile drawer and restore body scroll without horizontal shift.
   - Drawer container SHALL respect mobile dynamic viewport and safe area insets: `min-h-[100dvh] pb-[max(1rem,env(safe-area-inset-bottom))]`.

#### Scenario: Mobile drawer displays Dashboard as first item and highlights correctly
- **WHEN** a user on a mobile viewport (< 768px) navigates to `/` and opens the mobile navigation drawer
- **THEN** the first item under `nav.group_practice` is Dashboard (`nav.dashboard`)
- **AND** the Dashboard link is active with `border-l-2 border-brand-500`
- **AND** the Today link is inactive.

#### Scenario: Mobile drawer displays localized brand header and logout button in Vietnamese
- **WHEN** a user with locale set to `vi-VN` opens the mobile drawer
- **THEN** navigation groups render in Vietnamese ("LUYỆN TẬP", "TRI THỨC & GHI NHỚ", "HỆ THỐNG")
- **AND** the brand header renders "TechDaily" with the primary gradient
- **AND** the logout button renders localized text ("Đăng xuất") instead of hardcoded English "Log Out".

### Requirement: Automated VPS Deployment Pipeline & Image Pull Resilience
The automated continuous deployment workflow targeting Google Cloud VPS via SSH SHALL execute container image pulls with bounded retry logic and exponential backoff to ensure resilience against transient network resets, TCP connection drops, and registry CDN rate limits. The deployment script SHALL enforce that all deployed application containers run strictly from pre-built registry images (`--no-build`) and prohibit local compilation or image building on the production server. Following container recreation, the pipeline SHALL restart the Nginx reverse proxy service to clear cached upstream IP resolutions and prevent stale DNS 502 Bad Gateway responses.

All reverse proxy configurations (`nginx/nginx.conf`) deployed to production hosts SHALL maintain structurally valid syntax with balanced block braces and verified directive hierarchy. Automated workflows and validation checks SHALL verify reverse proxy configuration integrity so that syntax defects cannot cause container startup failure or connection refusal.

#### Scenario: Image pull encounters transient TCP connection reset or CDN network blip
- **WHEN** the deployment workflow executes `docker compose pull` on the VPS and encounters a network reset or registry connection drop
- **THEN** the script logs the failure attempt counter and pauses for a designated backoff interval (5 seconds)
- **AND** retries pulling the container images up to 5 attempts before failing the deployment
- **AND** if any retry attempt succeeds within the limit, the pipeline advances to container recreation.

#### Scenario: Application containers launch strictly from pre-built GHCR images
- **WHEN** the deployment workflow executes `docker compose up -d` on the VPS
- **THEN** the command includes `--no-build`, `--force-recreate`, and `--remove-orphans`
- **AND** Docker Compose launches exclusively from the pre-pulled images without attempting source builds or consuming host CPU/memory for compilation.

#### Scenario: Nginx upstream container IP resolution is refreshed upon deployment
- **WHEN** production application containers are successfully recreated and launched
- **THEN** the deployment workflow explicitly executes `docker compose restart nginx`
- **AND** Nginx re-resolves internal bridge network DNS mappings for the backend and frontend services without routing requests to stale container IP addresses.

#### Scenario: Nginx configuration maintains balanced block closures and passes syntax verification
- **WHEN** changes are made to `nginx/nginx.conf` and deployed
- **THEN** every opening brace `{` is matched by a closing brace `}`
- **AND** Nginx starts without syntax errors, successfully binding to ports 80 and 443 without connection refusal.

### Requirement: Shared UI Primitives Responsive Geometry and Event Hygiene
All shared foundation UI primitives (`frontend/components/common/`, `frontend/components/app/`, `app.vue`, and `error.vue`) SHALL conform to strict mobile viewport responsiveness down to $320\text{px}$, zero horizontal overflow, VueUse declarative event lifecycle management, and clean engineering iconography.

#### Scenario: Dropdown and Time Picker Popovers on Narrow Mobile Viewports
- **WHEN** user activates `AppSelect` or `AppTimePicker` on a narrow mobile viewport ($320\text{px}$ to $375\text{px}$)
- **THEN** the popover menu or dropdown modal SHALL clamp within the visible viewport bounds without horizontal scrolling or clipping
- **AND** all clickable items SHALL provide a touch-target size of at least $44\text{px} \times 44\text{px}$.

#### Scenario: Mobile Dynamic Viewport Shell Adaptation
- **WHEN** user navigates any application route on a mobile device with dynamic address bars
- **THEN** the root layout shell in `app.vue` and `error.vue` SHALL utilize dynamic viewport units (`min-h-dvh`) to prevent layout jumpiness upon browser chrome collapse.

#### Scenario: Keyboard and Outside-Click Hygiene in Primitives
- **WHEN** floating primitives (`AppSelect`, `AppTimePicker`, `AppCommandPalette`) are opened or closed
- **THEN** document listeners for keyboard navigation (`Escape`, `ArrowUp`, `ArrowDown`, `Enter`) and backdrop dismissal SHALL be handled via VueUse composables (`useEventListener`, `onClickOutside`) with automatic teardown upon component unmount.

### Requirement: Executive Bento Profile and Settings Mobile Responsive Standards
The Engineer Portfolio Profile (`pages/profile.vue`), System Settings (`pages/settings.vue`), and Authentication (`pages/login.vue`) surfaces SHALL render with responsive Bento geometry down to $320\text{px}$, responsive 2x2 daily study pace chips, and touch-accessible notification scheduling controls.

#### Scenario: Executive Bento Profile on 320px Viewports
- **WHEN** user views `pages/profile.vue` on a narrow mobile viewport ($320\text{px}$ to $375\text{px}$)
- **THEN** Tier 1 Passport badges (Role, Google Linked, Streak Trophy) SHALL wrap cleanly without clipping
- **AND** Tier 2 Milestones telemetry cells SHALL render in a balanced 2-column grid (`grid-cols-2 lg:grid-cols-4`) without label truncation.

#### Scenario: Responsive Daily Goal Pace Selector
- **WHEN** user selects daily study pace ("5m", "10m", "15m", "30m") in Account Settings
- **THEN** the selection chips SHALL wrap into `grid-cols-2 sm:grid-cols-4 gap-2` on mobile screens to ensure touch targets remain $\ge 44\text{px}$ without horizontal text squishing.

#### Scenario: Mobile Settings Web Push and Timezone Controls
- **WHEN** user configures notification schedules or timezone preferences in `pages/settings.vue` on a mobile device
- **THEN** time picker popovers and timezone dropdowns SHALL clamp within viewport boundaries
- **AND** the Brave push setup guidance card SHALL adapt responsively without table or code block clipping.

### Requirement: Dev-Learning Studio Visual Language & Responsive Density
The web frontend SHALL implement the Dev-Learning Studio visual language with platform-independent visual density and uniform typography metrics:
1. **Font Metrics Parity**: The application SHALL load the `Inter` webfont across all supported browsers and platforms, preventing font metric discrepancies between operating systems (such as wider `Segoe UI` tracking on Windows versus condensed `Ubuntu` on Linux).
2. **Decoupled Typography Hierarchy**:
   - **Reading Prose Scale**: Long-form curriculum document text and article paragraphs SHALL use `text-base md:text-lg` (16px–18px) with `leading-relaxed` for reading ergonomics.
   - **Interactive Control Scale**: Interactive elements, scenario options, form inputs, buttons, card headers, and UI widgets SHALL use `text-sm md:text-base` (14px–16px), strictly preventing `text-lg` from bloating interactive controls.
3. **Card & Surface Spacing Tokens**: Standard card surfaces (`.glass-card`, `.glass-panel`) SHALL use balanced padding (`p-4 sm:p-5`) with standard radius (`rounded-2xl`), eliminating disproportionate padding (`p-7`, `p-8`, `md:p-10`).
4. **Natural Viewport Flow**: Primary dashboard and studio views SHALL utilize natural vertical scrolling (`min-h-[calc(100dvh-3.5rem)]`) and SHALL NOT lock container height with `overflow-hidden` on desktop displays, ensuring all widgets remain accessible when viewports are constrained by browser chrome and taskbars.

#### Scenario: Inter font loaded uniformly across operating systems
- **WHEN** a user accesses TechDaily from any desktop operating system (Windows 11, Linux, macOS)
- **THEN** the browser loads and renders the `Inter` webfont family with consistent letter spacing, character width, and x-height metrics.

#### Scenario: Interactive controls adhere to UI typography scale
- **WHEN** viewing interactive controls, option choices, buttons, and form inputs on desktop viewports
- **THEN** text is styled between `text-sm` (14px) and `text-base` (16px) rather than scaling up to `text-lg` (18px).

#### Scenario: Dashboard widgets remain accessible on constrained desktop viewports
- **WHEN** the dashboard is viewed in a browser with bookmarks bar and OS taskbar visible (available height $\le 860\text{px}$)
- **THEN** all Bento cards (including knowledge constellation) are reachable via smooth vertical scrolling without overflow clipping.

### Requirement: Engineering Cockpit Visual Density Standards
The web frontend SHALL standardize on an Engineering Cockpit visual density baseline (Density 8/10) across all application pages, ensuring compact, high-efficiency information layout on desktop viewports:
1. **Interactive Control Heights**: Buttons, inputs, search boxes, and dropdown selects SHALL standardize to `h-9` (36px height) with `px-3.5 text-sm`, eliminating oversized touch targets (`py-3.5`, `rounded-2xl`) on desktop screens.
2. **Concentric Border Radii**: Cards and containers SHALL maintain concentric radius geometry ($R_{\text{outer}} = R_{\text{inner}} + \text{padding}$). Outer cards SHALL use `rounded-xl` (12px), while nested controls and option buttons SHALL use `rounded-lg` (8px) or `rounded-md` (6px). Large `rounded-3xl` radii that force excessive internal padding are prohibited on data cards.
3. **Card & Container Spacing Scale**: Base card padding (`.glass-card`) SHALL standardize to `p-3.5` (14px) to `p-4.5` (18px). Page outer containers SHALL standardize to `py-4 sm:py-5 px-4 sm:px-6`, eliminating `p-8` to `p-10` dead margins.
4. **Desktop Fold Fit Constraint**: Standard desktop pages and cards SHALL fit key data and actions within an available vertical viewport height of $700\text{px}–850\text{px}$ (simulating 1080p desktop with 125% DPI scaling, taskbar, and browser chrome) without unintentional vertical clipping.

#### Scenario: User navigates pages on 1080p desktop with 125% DPI
- **WHEN** user views `/settings`, `/profile`, or `/insights` on a 1080p display with 125% DPI display scaling
- **THEN** page containers render with compact padding (`py-4 sm:py-5 px-4 sm:px-6`)
- **AND** cards render with compact padding (`p-3.5` to `p-4.5`)
- **AND** interactive buttons and inputs render at `h-9` (36px) height.

### Requirement: 3-Tier Production Modal Shell
All modal dialogs across the platform SHALL adhere to a 3-tier layout architecture capped at `max-h-[85vh]`:
1. **Fixed Header**: Pinned at the top (`shrink-0`) containing the modal title and close button.
2. **Scrollable Body**: Constrained to `max-h-[60vh]` with `overflow-y-auto` and `scrollbar-gutter: stable`, allowing long forms to scroll independently.
3. **Sticky Footer**: Pinned at the bottom (`shrink-0`) containing submission and cancellation action buttons. Action buttons SHALL remain permanently visible above the screen fold at all times regardless of content height.

#### Scenario: User opens modal with lengthy form content
- **WHEN** user opens a modal dialog containing multiple inputs, file upload zones, or explanatory guidelines
- **THEN** the modal header and modal footer remain fixed in place
- **AND** the submit and cancel buttons in the footer are immediately visible without requiring internal scrolling
- **AND** only the central form body scrolls when content exceeds `60vh`.

### Requirement: Interactive Design System Showcase

The platform SHALL maintain an interactive living design system showcase at `/showcase` exclusively in development environments (`NODE_ENV !== 'production'`) displaying:
1. Base UI Primitives (Buttons, inputs with ⌘K badge, tags, segmented switcher)
2. Interactive Multiple-Choice Option Cards with active/correct/incorrect states
3. Production Modal Shell with sticky actions
4. Bento Metric Cards with tabular numerals
5. Code Snippet Block with clipboard copy feedback
6. Skeleton Loading Shimmers
7. Empty and Error State Cards
8. Reader Floating Selection Toolbar

The frontend build pipeline (`nuxt.config.ts`) and navigation shell (`useNavigationMenu.ts`) SHALL enforce that `/showcase` is strictly isolated to development environments:
1. **Build-Time Route Pruning**:
   - In production builds (`process.env.NODE_ENV === 'production'`), `/showcase` route definitions SHALL be stripped during build time via the Nuxt `pages:extend` hook, ensuring zero JavaScript chunks or client-side route manifest entries are emitted into production artifacts.
2. **Environment-Gated Navigation Menu**:
   - The application navigation composable (`useNavigationMenu.ts`) SHALL only include `{ name: 'nav.showcase', path: '/showcase', icon: Palette }` when running in local development mode (`import.meta.dev`), omitting it from the sidebar in production builds.
3. **Route Defense & Zero Metadata Leakage**:
   - Direct URL requests to `/showcase` on production deployments SHALL return standard 404 Not Found status without leaking internal design system components, source maps, or prototype state.

#### Scenario: Developer or Agent inspects design system showcase
- **WHEN** user navigates to `/showcase` in a local development environment
- **THEN** the page renders all 8 component showcases in both light and dark modes
- **AND** interactive demo states (selection, modal open, copy feedback) function seamlessly.

#### Scenario: User attempts to access design system showcase in production
- **WHEN** a user or crawler accesses `/showcase` on a production deployment
- **THEN** the system returns a standard 404 Not Found error
- **AND** client-side DevTools, route tables, and source maps contain zero references to showcase components.

### Requirement: Accessible Custom Select Dropdown Invariant
All dropdown selection controls across the frontend application and component showcases SHALL use custom accessible dropdown components (`AppSelect.vue`) rather than unstyled native HTML `<select><option>` elements.
1. **Styling & Theme Integrity**:
   - The dropdown trigger button and floating options listbox SHALL adhere to the Dev-Learning Studio theme (`dark:bg-canvas-elevated`, `dark:border-white/[0.08]`, `dark:text-slate-200`).
   - The dropdown listbox SHALL NOT display native operating system selection highlights (such as default blue Windows highlight `#0078d7` or unstyled browser option boxes).
2. **Keyboard Accessibility**:
   - The custom select component SHALL support standard WAI-ARIA combobox/listbox navigation: `Enter` or `Space` to toggle, `Up` / `Down` arrow keys to highlight options, `Escape` to dismiss, and `Enter` to commit selection.

#### Scenario: Interacting with Select Dropdowns on Windows
- **WHEN** an engineer opens a select dropdown on Windows 11
- **THEN** the options menu displays as a themed dark obsidian floating panel with brand-tinted active/hover states, with zero native OS unstyled option rendering.

---

### Requirement: Living Design System Layout Archetypes Showcase
The interactive design system showcase at `/showcase` (`frontend/pages/showcase.vue`) SHALL include Section 09: **"System Layout Archetypes"** (`LayoutArchetypesShowcase.vue`).
1. **Interactive Layout Demos**:
   - The showcase section SHALL provide interactive tabs to demonstrate each of the three layout archetypes:
     - **Tab 1: Flashcards Studio Demo**: Demonstrates `StudioLayout` with sample flashcard, telemetry dock, and hotkey cheatsheet.
     - **Tab 2: Settings Master-Detail Demo**: Demonstrates `MasterDetailLayout` with left sub-nav and right configuration panels using custom `AppSelect` controls.
     - **Tab 3: Notes Board Demo**: Demonstrates `BoardLayout` with sticky search/filter toolbar and responsive card grid.
2. **Full Primitive Parity**:
   - The showcase Primitives section (`PrimitivesShowcase.vue`) SHALL use `AppSelect.vue` for all dropdown controls, confirming elimination of raw `<select>` elements.

#### Scenario: Viewing Layout Archetypes in Showcase
- **WHEN** a developer navigates to `/showcase` and selects the "09. System Layout Archetypes" section
- **THEN** interactive previews of `StudioLayout`, `MasterDetailLayout`, and `BoardLayout` are rendered with realistic mock data and responsive layout controls.

---

### Requirement: Unified Account & Settings Master-Detail Architecture
The Settings interface (`frontend/pages/settings.vue`) SHALL serve as the unified Master-Detail Hub for all account identity, credentials, learning telemetry, interface preferences, notifications, and scheduling, consolidating previously separate `/profile` and `/settings` surfaces into a single comprehensive layout using `MasterDetailLayout.vue`.
1. **Consolidated Category Navigation Rail (`#nav`)**:
   - Pinned on the left (`w-full md:w-64 shrink-0`) featuring category icons, titles, and active pills for 3 consolidated sections:
     - `general` (**General & Profile**): Developer identity card (avatar initials, name, email, level badge), 2-column form grid for difficulty track, daily goal, timezone, theme, full name, and interface language, followed by auto-advance toggle card and contextual "Save changes" submit action.
     - `notifications` (**Web Push Notifications**): Browser push toggle switch, active endpoint status banner, test push trigger, and Study & Alert schedule time pickers with dedicated "Save Schedule Preferences" action.
     - `security` (**Security & Password**): Account password change form with real-time strength bar, Google OAuth connection status, and dedicated "Update Password" action.
   - Navigation rail buttons SHALL maintain clean typography without persistent numeric badge counters.
2. **Contextual Per-Tab Action Invariant**:
   - The `#header` template of `MasterDetailLayout` SHALL display only the clean section icon and title, without global save buttons.
   - Each tab SHALL own its dedicated save action button positioned at the bottom right of its respective form content panel.
3. **Comprehensive Bilingual i18n Invariant**:
   - All form controls, select dropdowns, options, placeholders, status callouts, and action buttons SHALL be 100% localized in English and Vietnamese.

#### Scenario: Accessing Unified Settings on Desktop
- **WHEN** an authenticated user opens `/settings` on a desktop browser
- **THEN** the left rail displays the 3 consolidated configuration categories without unread badge noise and the active tab displays its controls and dedicated save button.

---

### Requirement: Zero-Flicker Tab Navigation Invariant
All navigation rail tab buttons in `MasterDetailLayout`, segmented view switchers, category filter bars, and interactive tab switchers SHALL enforce a constant 1px border baseline (`border border-transparent` in inactive state, `border-brand-500/20` or active border tokens in active state), constant font weight, and scoped `transition-colors` rather than `transition-all`.
1. **Layout Shift Elimination**:
   - Tab switching SHALL NOT cause 1px box-sizing height/width jumps, font-weight advance metric expansions, or border flashing.
   - All interactive tab buttons, segment toggles, and category filter chips across the platform (`RoadmapViewSwitcher.vue`, `library.vue`, `insights.vue`, `notes.vue`, `review.vue`, `quiz.vue`, `profile.vue`) SHALL maintain a constant font weight (e.g. `font-semibold`) on both active and inactive states. Toggling between `font-medium` and `font-bold` is strictly prohibited.
2. **Visual Consistency & Scoped Transitions**:
   - Inactive buttons maintain consistent padding and alignment with active pill buttons.
   - Tab borders and indicator styles SHALL align with the unified `Dev-Learning Studio` design tokens.
   - Interactive button transitions SHALL be strictly restricted to `transition-colors duration-150` (or `transition-colors`), prohibiting unconstrained `transition-all`.

#### Scenario: Switching Tabs in Master-Detail Settings
- **WHEN** a user clicks between navigation rail tabs in `/settings`
- **THEN** the active tab updates smoothly with zero border flashing, zero layout jumping, and immediate visual feedback.

#### Scenario: User switches category filter pills
- **WHEN** user clicks between category filter pills (e.g. from "Tất Cả" to "Backend & Phân Tán" or "Tư Duy Kỹ Sư & Năng Suất")
- **THEN** both the previously selected and newly selected buttons retain identical font weight (`font-semibold`) and button width
- **AND** the border and background colors transition smoothly via `transition-colors` without any horizontal layout jitter or border flashing.

#### Scenario: User switches modal tab views
- **WHEN** user clicks between tab options in a dialog or drawer (such as "Xem chi tiết" / "Chỉnh sửa" in notes modal)
- **THEN** both tabs maintain constant font weight and 1px border baseline without text expansion or layout jumping.

---

### Requirement: Deep-Linked Tab Synchronization & Profile Route Redirection
The Settings interface SHALL support deep-linking and state preservation via URL search parameters, and existing `/profile` routes SHALL seamlessly redirect to the unified settings view.
1. **URL Query Synchronization**:
   - The active tab SHALL resolve synchronously from `route.query.tab` (e.g. `/settings?tab=security`, `/settings?tab=notifications`, `/settings?tab=profile`) during initial setup so SSR and first client render display the requested tab directly without flashing `general`.
   - Clicking a rail tab updates the URL query without triggering full page reloads.
2. **Profile Route Redirection**:
   - Navigating to `/profile` SHALL immediately redirect to `/settings?tab=profile`, preserving backward compatibility for bookmarks and cached links.
3. **Application Shell Integration**:
   - The topbar user avatar chip (`AppHeader.vue`) SHALL link directly to `/settings?tab=profile`.
   - The sidebar navigation menu (`useNavigationMenu.ts`) under `nav.group_account` SHALL consolidate the separate Profile link into a unified "Settings & Profile" destination.

#### Scenario: Navigating from Legacy Profile Link
- **WHEN** a user navigates to `/profile` or clicks their user avatar in `AppHeader.vue`
- **THEN** the browser lands on `/settings?tab=profile` with the Profile & Identity tab actively selected.

#### Scenario: Deep-linking directly to Notifications or Security tab
- **WHEN** an authenticated user opens or refreshes `/settings?tab=notifications` or `/settings?tab=security`
- **THEN** the requested tab is selected from the initial render without flashing the General tab first.

### Requirement: Executive Cockpit Bento Dashboard Layout Integration
The primary root route `/` (`HomeBentoDashboard.vue`) SHALL implement the `BentoDashboardLayout` archetype (`BentoDashboardLayout.vue`), decoupling layout shell geometry from individual card content and providing a single, uncluttered unified focus pathway for the user's active reading slice and its scenario challenge.

1. **Header Slot (`#header`)**:
   - Houses the Welcome & Orientation Banner, displaying the personalized engineer greeting, role target, active reading slice badge, and streak status.

2. **Action Stage Slot (`#action-stage`)**:
   - **Unified Focus Card (Active Slice & Scenario Challenge)**:
     - Displays the user's active `DocumentBook` reading slice: book title, active slice title (`chunk.title`), summary, estimated read time, and progress bar with percentage.
     - Surfaces today's scenario challenge drill status for the active slice inline within the same card:
       - *Pending*: Subtle pending indicator ("Ready to practice" / "Sẵn sàng luyện tập" or "+10 Points Available").
       - *Submitted / Completed*: Completed badge with score ("Completed: {score}/10" or "Đã hoàn thành").
     - Provides a prominent "Continue Reading →" ("Đọc Tiếp →") primary CTA button that navigates directly to the dedicated Library Reader at that slice (`/read/${bookId}?slice=${currentChunkOrder}`), and a "Start Today's Practice →" ("Vào Luyện Tập →") action that navigates to the Daily Focus session (`/today`).
     - The card SHALL NOT render the dual Card A / Card B split, the `"Day {dayOrder} / 30"` curriculum progress badge, or `topic?.title` bindings.

3. **Telemetry Dock Slot (`#telemetry-dock`)**:
   - Houses Card C (7-day Consistency Heatmap and SM-2 Due Count) and Card D (Domain Knowledge Constellation Card), equalizing total vertical height with the action stage.

#### Scenario: Navigating Home Dashboard on 1080p Desktop
- **WHEN** an engineer loads the root page `/` on a 1920x1080 desktop browser
- **THEN** the entire Bento Grid renders with cohesive spacing and equalized column heights, eliminating empty internal margins within the unified focus card.

#### Scenario: User navigates to Today's Practice from Home Dashboard
- **WHEN** an authenticated user clicks the "Start Today's Practice" ("Vào Luyện Tập") CTA button on the unified focus card of the Home Bento Dashboard
- **THEN** the browser navigates directly to `/today`
- **AND** the Daily Focus Cockpit opens with the active reading slice and interview challenge ready for practice.

#### Scenario: User distinguishes between Continue Reading and Today's Practice
- **WHEN** an authenticated user with an active `DocumentBook` views the Home Bento Dashboard
- **THEN** the unified focus card identifies the active document slice with "Continue Reading" ("Đọc Tiếp") targeting `/read/${bookId}` and "Start Today's Practice" ("Vào Luyện Tập") targeting `/today`
- **AND** no `"Day {dayOrder} / 30"` badge and no `topic?.title` binding is rendered.

#### Scenario: Today's Practice Card reflects daily drill completion state
- **GIVEN** an authenticated user who has already submitted the active slice's architectural drill (`drill.status === 'Submitted'`)
- **WHEN** the user views the unified focus card on the Home Bento Dashboard
- **THEN** the card displays the completed status badge with earned score
- **AND** the practice action button indicates "Review Practice" ("Xem Lại Buổi Học") while still routing to `/today`.
---

### Requirement: Settings Master-Detail Desktop Layout Standard
The Settings interface (`frontend/pages/settings.vue`) SHALL implement the `MasterDetailLayout` archetype (`MasterDetailLayout.vue`), replacing the narrow single-column layout with a standard desktop master-detail architecture.
1. **Category Navigation Rail (`#nav`)**:
   - Pinned on the left (`w-full md:w-64 shrink-0`) featuring section icons, category titles (General & Preferences, Push Notifications, Security), and active state pills.
2. **Settings Content Panel (`#content`)**:
   - Expands to fill available width (`flex-1 min-w-0`), organizing form controls into responsive 2-column grids (`grid sm:grid-cols-2 gap-4`) using `AppSelect.vue` for all selection inputs.
   - Eliminates $> 800\text{px}$ dead margins on desktop displays.

#### Scenario: Configuring Settings on Desktop
- **WHEN** an engineer accesses `/settings` on a desktop viewport ($\ge 1280\text{px}$)
- **THEN** the left rail displays configuration categories, the right panel displays the active settings form in a 2-column grid, and no empty side voids surround the interface.

---

### Requirement: Developer & Agent UI Design Governance Protocol

The project repository SHALL mandate strict engineering governance rules codified in `AGENTS.md`, organized into five foundational pillars:
1. **Pillar 1: Production Security & Auth Boundaries**:
   - Zero fake or default fallback users. Endpoints requiring auth must enforce `.RequireAuthorization()` and return `401 Unauthorized` when no valid JWT is present.
   - Zero development 1-click bypasses or local-dev banners in production code.
2. **Pillar 2: UI Design System & Component Governance**:
   - Mandatory System Layout Archetypes (`StudioLayout`, `BentoDashboardLayout`, `MasterDetailLayout`, `BoardLayout`). Unconstrained ad-hoc wrapper divs causing empty black voids on 1080p desktop viewports are strictly prohibited.
   - Strict prohibition of raw native HTML `<select>` (MUST use `AppSelect.vue`) and native browser dialogs (`alert`, `confirm`, `prompt`).
   - Responsive typography standards (≥14px on mobile, ≥16px on desktop/tablet) and bilingual layout protection (`whitespace-nowrap shrink-0` across English and Vietnamese).
3. **Pillar 3: Frontend Testing Boundaries & Visual Inspection**:
   - Automated Vitest unit tests MUST strictly defend data contracts, form serialization payloads, validation barriers, auth state, and route guards.
   - Vitest tests MUST NOT assert CSS/Tailwind classes to evaluate layout geometry.
   - Visual layout, responsiveness, and spacing MUST be verified through direct screenshot inspection.
4. **Pillar 4: AI Engine & External Ingestion**:
   - High-speed model selection (`gemini-3.6-flash`, <5s latency, ≥120s proxy timeout) with user-triggered generation.
   - Balanced bracket depth scanning for LLM JSON outputs.
   - Canonical URL resolution and clean markdown extraction for web crawlers.
5. **Pillar 5: Verification, DevOps & Skills Protocol**:
   - Local-first verification before git push (`dotnet test`, `npm test`).
   - Nginx container upstream cache restart and modern ED25519 SSH keys.
   - Mandatory pre-flight reading of canonical skill documentation in `.agents/skills/`.

#### Scenario: Agent Implements a New View
- **WHEN** an AI agent or developer is instructed to create or refactor a frontend view
- **THEN** the agent selects an established layout archetype, verifies dropdowns use `AppSelect.vue`, and implements directly on production views with dual-gate verification.

#### Scenario: Agent implements a new feature or refactor
- **WHEN** an AI agent or developer is instructed to create or refactor frontend or backend code
- **THEN** the agent adheres to the Core Engineering Pillars in `AGENTS.md`
- **AND** the agent executes local verification before committing or pushing changes.

### Requirement: Native Time Input Conforming to Studio Design System
The custom timepicker component (`AppTimePicker.vue`) SHALL render as an in-place native time input (`<input type="time">`) styled according to TechDaily form control standards, eliminating dropdown popovers and duplicate time displays.

1. **In-Place Input Presentation**:
   - The component SHALL render directly in the form layout without triggering floating popovers, dropdowns, or modal dialogs.
   - The input SHALL display the time in 24-hour (`HH:mm`) format internally, allowing the user's browser/OS locale to format the presentation (e.g. 12h AM/PM on US/VN systems).
   - An inset `Clock` icon SHALL be rendered inside the left edge of the input container.

2. **Form Interaction & Events**:
   - The component SHALL accept `modelValue: string | null | undefined` and safely sanitize input strings (e.g. `08:00:00` or `08:00`).
   - Editing the time SHALL emit `update:modelValue` and `change` with the updated 24-hour string format (`HH:mm`).
   - The component SHALL support a `disabled` property that renders the input in an inactive, non-interactive state.

3. **Styling & Theme Uniformity**:
   - The input container SHALL adhere to the standard TechDaily input dimensions: `h-11`, `rounded-xl`, `border-slate-200/90 dark:border-white/[0.08]`, `bg-white dark:bg-canvas-subtle`.
   - The native calendar/picker indicator icon SHALL remain clickable and adapt cleanly to Dark Mode via invert filter.

#### Scenario: User changes time via native control
- **WHEN** user selects or types a new time `20:00` into the native time input
- **THEN** the component emits `update:modelValue` with `20:00`
- **AND** the input value reflects the update immediately in-place.

#### Scenario: User navigates on mobile device
- **WHEN** user taps the time input on a touch screen
- **THEN** the device's native time picker interface appears
- **AND** confirming the selection updates the model value with zero layout shifting.

---

### Requirement: Frontend Testing Boundaries & Visual Inspection Standard
The web frontend automated test suite (`Vitest` + `Happy-DOM`) and verification workflow SHALL enforce a strict separation between behavioral data contracts and visual layout verification, actively purging test theater assertions and mandating direct headless browser screenshot inspection:

1. **Prohibition of CSS Class Assertions in Vitest**:
   - Unit tests SHALL NOT assert the presence, absence, or modification of Tailwind CSS utility classes (e.g. `classes().toContain('max-w-5xl')`, `classes().toContain('hidden')`, `classes().toContain('lg:grid-cols-12')`, `classes().toContain('flex')`, `classes().toContain('shrink-0')`, `classes().toContain('whitespace-nowrap')`) under the premise of verifying visual presentation or layout integrity.
   - All tests in the frontend test suite asserting styling classes under the pretense of UI layout verification SHALL be pruned or replaced with behavioral state assertions.

2. **Permitted Scope for Automated Unit Testing (Vitest)**:
   - **Form Serialization & Data Contracts**: Verify that user input (names, emails, passwords, numerical values) is correctly parsed and dispatched in the exact required payload schema to backend endpoints or stores.
   - **Form Validation & Constraint Enforcement**: Verify that invalid inputs (missing required fields, passwords < 8 characters, mismatched passwords) produce validation errors and prevent submission.
   - **Authentication State & Route Middleware**: Verify that unauthenticated requests redirect to `/login?redirect=...`, and that token expiration triggers proper cleanup.
   - **Asynchronous Lifecycle & Error Feedback**: Verify loading indicators (`isSubmitting`), disabled button states during async requests, and RFC 7807 error problem details.

3. **Mandatory Automated Browser Visual Verification Protocol**:
   - Visual correctness (alignment, padding, typography, element collisions, and text wrapping across English and Vietnamese) SHALL be verified exclusively through direct headless browser rendering and screenshot previews.
   - For all frontend UI modifications (pages, layouts, components), the agent or developer SHALL execute automated browser inspection before marking tasks complete:
     - Open headless Chromium via the `browser` device.
     - Use authentic QA sessions and the canonical storage identifiers (`deeppace_token`, `deeppace_user`) with the existing persistence and refresh-cookie policy. Legacy identifiers SHALL remain confined to migration verification as required by `client-storage`.
     - Capture visual screenshots at both **Desktop (1440x900 or 1920x1080)** and **Mobile (390x844)** viewports.
     - Present the captured screenshots directly in the verification output.

4. **Dual-Gate Verification Invariant**:
   - Marking a frontend UI task complete (`- [x]`) in planning tasks or declaring "Implementation Complete" SHALL strictly require passing both verification gates:
     - **Gate 1 (Behavioral Data Contract):** Vitest test suite (`npm test`) passes with zero regression.
     - **Gate 2 (Visual Integrity Gate):** Headless browser screenshots captured and verified across both desktop and mobile viewports.
   - Declaring a UI task complete based solely on Gate 1 without Gate 2 is strictly prohibited.

Tooling-only changes that do not alter rendered UI SHALL NOT require unrelated UI screenshots. This exception SHALL NOT apply when a tooling change also changes page, component, layout, style, or rendered translation behavior.

#### Scenario: Dual-Gate verification requirement for frontend UI changes
- **WHEN** an agent completes coding changes to a Vue page, component, or layout
- **THEN** the agent executes `npm test` in `frontend/` to satisfy Gate 1 (Behavioral Data Contract)
- **AND** the agent executes automated browser screenshot capture for Desktop and Mobile viewports to satisfy Gate 2 (Visual Integrity)
- **AND** the task is only marked complete (`- [x]`) after both gates have succeeded.

#### Scenario: Agent captures automated browser screenshots across Desktop and Mobile viewports
- **WHEN** an agent performs visual verification on an updated route (e.g. `/notes`)
- **THEN** the agent launches headless Chromium, navigates using an authentic session when required, and captures screenshots at 1440x900 (Desktop) and 390x844 (Mobile)
- **AND** inspects the resulting images for text wrapping, layout shift, and element collision across both locales before yielding to the user.

#### Scenario: Rejection of premature UI task sign-off without visual inspection
- **WHEN** an agent passes all Vitest unit tests but has not captured browser screenshots for modified UI surfaces
- **THEN** the agent SHALL NOT mark the visual verification task complete
- **AND** SHALL NOT yield "Implementation Complete" until the automated visual inspection is executed and presented.

#### Scenario: Tooling-only validation does not claim visual proof
- **WHEN** a change modifies only lint, typecheck, CI, or verification documentation without changing rendered UI
- **THEN** validation exercises the affected tooling and its failure paths without requiring unrelated page screenshots
- **AND** its report does not claim UI layout, accessibility, or visual-regression proof.
---

### Requirement: Universal Scalable Vector Favicon
The application SHALL serve a high-fidelity scalable vector favicon (`/favicon.svg`) derived from the Stitch Developer Emblem to provide immediate brand recognition across browser tabs, bookmarks, and mobile PWA home screens.

1. **Vector Geometry & Legibility**:
   - The favicon SHALL use SVG vector definitions optimized for multi-resolution rendering (16x16, 32x32, 48x48, and 512x512).
   - The graphic elements (brackets, hexagon, glowing node) SHALL maintain high contrast against both dark and light browser chrome backgrounds.

#### Scenario: Browser loads site favicon
- **WHEN** any page of TechDaily is loaded in a web browser
- **THEN** the browser tab displays the Stitch Developer Emblem favicon (`/favicon.svg`).
- **AND** the icon is crisp and clearly identifiable on both dark and light browser tab bars.

---

### Requirement: Strict API Base URL Environment Configuration
The frontend application SHALL strictly require the API base URL to be configured via the environment (`NUXT_PUBLIC_API_BASE_URL`). The system SHALL NOT use hardcoded localhost fallbacks (`http://localhost:5000`) or client-side port inspection heuristics (`window.location.port === '3000'`). If `NUXT_PUBLIC_API_BASE_URL` is undefined or missing in non-production environments, the frontend configuration SHALL throw an explicit error at startup, halting execution before serving requests.

#### Scenario: Frontend starts with defined API base URL in development
- **GIVEN** `NUXT_PUBLIC_API_BASE_URL` is set to `http://localhost:5000` in `.env`
- **WHEN** the frontend development server initializes
- **THEN** runtime configuration populates `apiBaseUrl` with `http://localhost:5000` without throwing an error
- **AND** all client and server API requests use `http://localhost:5000` as the target origin.

#### Scenario: Frontend starts without API base URL in development
- **GIVEN** `NUXT_PUBLIC_API_BASE_URL` is not set or undefined in the environment
- **AND** `NODE_ENV` is not `production`
- **WHEN** the frontend development server boots or evaluates `nuxt.config.ts`
- **THEN** the application throws an explicit configuration error identifying the missing `NUXT_PUBLIC_API_BASE_URL` variable
- **AND** the server halts startup immediately without falling back to `http://localhost:5000`.

#### Scenario: Production build with same-origin reverse proxy
- **GIVEN** `NODE_ENV` is `production` and `NUXT_PUBLIC_API_BASE_URL` is set to an empty string (`""`)
- **WHEN** the frontend boots in a containerized environment behind Nginx
- **THEN** the configuration accepts the empty string as valid
- **AND** API requests resolve to relative paths (`/api/v1/...`) on the same origin.

---

### Requirement: Nuxt 4 Frontend Framework Runtime & Build Pipeline
The web frontend SHALL operate on the official Nuxt 4 framework runtime (`nuxt: ^4.6.0`) with Vue 3.5, Vite builder, and SSR/PWA capabilities, adhering strictly to the canonical Nuxt 4 directory architecture:

1. **Canonical `app/` Directory Layout**:
   - The web frontend application SHALL locate all client and SSR runtime source code within `frontend/app/`:
     - Root shells: `app.vue` and `error.vue`
     - Views and UI components: `pages/`, `components/`, and `layouts/`
     - Application state and reactivity: `stores/` and `composables/`
     - Navigation lifecycle and plugins: `middleware/` and `plugins/`
     - Visual design and utility primitives: `assets/`, `utils/`, and `workers/`
   - The `frontend/` root SHALL be reserved exclusively for project tooling, environment configuration, and test harnesses:
     - Configuration: `nuxt.config.ts`, `tailwind.config.js`, `vitest.config.ts`, `tsconfig.json`, `package.json`, `Dockerfile`
     - Static assets: `public/`
     - Environment validation: `config/`
     - Test suites: `tests/`
2. **Path Resolution & Test Runner Parity**:
   - Path aliases `~` and `@` SHALL resolve directly to the `./app` directory across both the Nuxt build pipeline and Vitest runner configuration (`vitest.config.ts`), guaranteeing seamless import resolution for both runtime code and test suites without requiring file-by-file path changes.
3. **Clean Build Pipeline & Zero Compiler Warnings**:
   - The frontend build process (`npm run build`) SHALL compile both client and Nitro server bundles cleanly with zero PostCSS or styling package warnings (`tailwindcss/nesting`).
4. **Security & Route Isolation Invariants**:
   - The build pipeline SHALL generate valid TypeScript runtime shims (`npx nuxt prepare`) and preserve existing route rules, including strict cross-origin isolation headers on `/read/**` routes (`Cross-Origin-Opener-Policy: same-origin`, `Cross-Origin-Embedder-Policy: credentialless`) required for on-device multi-threaded WASM neural narration.
5. **Project Governance & Documentation Parity**:
   - Project engineering rules and developer guides (`AGENTS.md`, `openspec/config.yaml`) SHALL accurately reflect `Nuxt 4` across all frontend tech stack definitions.

#### Scenario: Application builds with canonical app folder structure and zero PostCSS warnings
- **WHEN** an engineer executes `npm run build` in `frontend/`
- **THEN** Vite and Nitro successfully compile all pages, components, and assets residing in `frontend/app/`
- **AND** the build terminal output emits zero PostCSS package missing warnings (`NUXT_B5010` / `NUXT_B7007`)
- **AND** generates the production server bundle at `frontend/.output/server/index.mjs`.

#### Scenario: Automated test suite resolves components and stores from canonical app directory
- **WHEN** an engineer runs `npm test` (`vitest run`) in `frontend/`
- **THEN** Vitest resolves all `~/components/...`, `~/stores/...`, and `~/composables/...` imports to `frontend/app/`
- **AND** all 74 test suites (664 tests) pass 100% without path resolution failures.

#### Scenario: Production build outputs server entry with unchanged cross-origin isolation headers
- **WHEN** the production Nitro server is started via `node .output/server/index.mjs`
- **THEN** HTTP responses for `/read/**` routes include `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Embedder-Policy: credentialless`
- **AND** standard routes such as `/login` and `/` remain unaffected.
---

### Requirement: Project Showcase Badge Presentation in Repository Documentation
The repository `README.md` SHALL feature a standardized Shields.io badge banner immediately beneath the primary document title, matching the portfolio showcase conventions. The banner SHALL display:
1. Live Production deployment URL badge (`techdaily.duckdns.org`)
2. Backend runtime badge (`ASP.NET Core .NET 10`)
3. Frontend framework badge (`Nuxt 4 / Vue 3.5`)
4. Database engine badge (`PostgreSQL 17 (pgvector)`)
5. CI/CD workflow status badge linked to GitHub Actions
6. Spec-Driven Development badge linked to OpenSpec

#### Scenario: Developer visits TechDaily GitHub repository
- **WHEN** any visitor or reviewer navigates to the root `README.md` of the repository
- **THEN** the badge row renders without broken links or missing images
- **AND** clicking the Live badge directs to `https://techdaily.duckdns.org`
- **AND** clicking the CI/CD badge directs to GitHub Actions workflows.

---

### Requirement: Deterministic Frontend Dependency Installation in CI Pipeline
The frontend dependency configuration SHALL support reproducible `npm ci` using the exact Node.js LTS release declared in `.node-version` and the npm version declared in `frontend/package.json`. Local development, CI, and frontend build/runtime images SHALL agree on that Node release. The selected release SHALL be the newest official LTS at cutover and SHALL remain pinned rather than silently floating afterward.

#### Scenario: GitHub Actions CI executes frontend dependency installation
- **GIVEN** a push to branch `main` or pull request
- **WHEN** the `Frontend CI` job runs `npm ci` in `frontend/`
- **THEN** npm resolves and installs packages cleanly without `EUSAGE` or missing package mismatch errors
- **AND** downstream build and test steps execute successfully.

#### Scenario: Host and container use the selected release
- **WHEN** the developer inspects the configured local runtime and executes Node in the frontend build and runtime images
- **THEN** all report the exact Node release selected for the cutover
- **AND** CI uses that same release instead of an independent major-version default.

#### Scenario: The latest LTS changes after a completed cutover
- **WHEN** a newer LTS release becomes available
- **THEN** opening the project or rebuilding an existing revision does not silently upgrade its pinned runtime
- **AND** a subsequent explicit toolchain upgrade selects and verifies the new release coherently.

#### Scenario: Dependency installation fails
- **WHEN** a dependency, runtime, or lockfile incompatibility makes `npm ci` fail
- **THEN** its nonzero result blocks verification and old-runtime removal
- **AND** forced installation or relaxed application quality checks do not count as successful migration.

---

### Requirement: DeepPace Unified Solution & Clean Architecture Identity
The platform backend solution, C# projects, and executable assemblies SHALL operate under the canonical `DeepPace` naming hierarchy across all repository layers:

1. **Solution & Project Structure**:
   - The primary .NET solution file SHALL be `backend/DeepPace.sln`.
   - Project directories and assemblies SHALL be:
     - `DeepPace.Domain` (`backend/src/DeepPace.Domain/DeepPace.Domain.csproj`)
     - `DeepPace.Application` (`backend/src/DeepPace.Application/DeepPace.Application.csproj`)
     - `DeepPace.Infrastructure` (`backend/src/DeepPace.Infrastructure/DeepPace.Infrastructure.csproj`)
     - `DeepPace.Api` (`backend/src/DeepPace.Api/DeepPace.Api.csproj`)
     - `DeepPace.Tests` (`backend/tests/DeepPace.Tests/DeepPace.Tests.csproj`)
2. **Root Namespaces**:
   - All C# types, records, domain invariants, application use cases, and Minimal API endpoint groups SHALL use root namespace `DeepPace.*` (`DeepPace.Domain.*`, `DeepPace.Application.*`, `DeepPace.Infrastructure.*`, `DeepPace.Api.*`).
3. **Database Context & Persistence**:
   - The primary EF Core DbContext SHALL be `DeepPaceDbContext`.
   - Default container and database configurations in Docker compose and development scripts SHALL standardize on `POSTGRES_DB: deeppace_db` and `POSTGRES_USER: deeppace_user`.
4. **Container & CI/CD Pipeline Artifacts**:
   - The backend `Dockerfile` SHALL build and publish `DeepPace.Api.csproj` and invoke `ENTRYPOINT ["dotnet", "DeepPace.Api.dll"]`.
   - GitHub Actions workflow (`ci.yml`) and GHCR container registries SHALL standardize on `deeppace-backend` and `deeppace-frontend`.

#### Scenario: Backend test suite builds and executes under DeepPace solution
- **WHEN** an engineer or CI runner executes `dotnet test backend/DeepPace.sln`
- **THEN** all projects compile cleanly with zero namespace resolution errors
- **AND** 100% of unit and integration tests pass successfully.

#### Scenario: Production backend Docker container boots with DeepPace assembly
- **WHEN** the backend container launches from `ghcr.io/duycld03/deeppace-backend:latest`
- **THEN** the Kestrel server starts using `DeepPace.Api.dll`
- **AND** probes to `/health` respond with `HTTP 200 OK` and `status: "healthy"`.

---

### Requirement: Canonical DeepPace Environment Variable Standard
The platform SHALL maintain a canonical environment variable dictionary in `.env.example` adhering to the DeepPace architecture and .NET configuration binding conventions:

1. **Naming & Section Hierarchy**:
   - Environment variables overriding hierarchical configuration SHALL use .NET-native double-underscore notation (`Section__Key`), binding directly to `IConfiguration` without custom parsers.
   - Database credentials SHALL default to `deeppace_db` and `deeppace_user`.
   - JWT tokens SHALL default to Issuer `"DeepPace"` and Audience `"DeepPaceUsers"`.
   - Allowed CORS origins SHALL default to `https://deeppace.mersly.com` while retaining `https://deeppace.duckdns.org` and `https://techdaily.duckdns.org` for backward-compatible redirects and migrations.
2. **Environment Parity**:
   - The same variable names in `.env` SHALL be used across both local development (sourced by `run-dev.sh`) and VPS production (injected by `docker-compose.prod.yml` and `docker-compose.1gb.yml` via `env_file`).
   - Secrets SHALL NOT be hardcoded in committed application source files or configuration templates.

#### Scenario: Local development script boots with standard .env
- **WHEN** a developer executes `./run-dev.sh` with a valid `.env`
- **THEN** the script loads all variables
- **AND** the backend connects to `deeppace_db` with `deeppace_user` on `localhost:5432`
- **AND** the frontend boots with `NUXT_PUBLIC_API_BASE_URL=http://localhost:5000`.

#### Scenario: Production compose deploys with DeepPace environment variables
- **WHEN** the production stack is booted via `docker compose -f docker-compose.prod.yml up` or `docker compose -f docker-compose.1gb.yml up`
- **THEN** `deeppace_backend_prod` reads secrets from `.env`
- **AND** ASP.NET Core accepts JWT tokens with Issuer `"DeepPace"` and enforces CORS for `https://deeppace.mersly.com`, `https://deeppace.duckdns.org`, and `https://techdaily.duckdns.org`.

---

### Requirement: Production Database Migration & Restoration Tooling
The platform SHALL provide an idempotent, automated data restoration script (`scripts/restore-prod-database.sh`) to migrate legacy PostgreSQL database data from `techdaily_pgdata_prod` into `deeppace_pgdata_prod`:

1. **Volume & Container Detection**:
   - The script SHALL automatically detect if the legacy volume `techdaily_pgdata_prod` exists on the host.
   - If legacy data is detected, the script SHALL execute a zero-data-loss transfer into `deeppace_db` under user `deeppace_user`.
2. **Data Integrity & Relational Verification**:
   - The restoration process SHALL preserve all relational entities, vector embeddings, users, document books, chunks, highlights, and spaced repetition cards without corruption.

#### Scenario: Production restoration script migrates legacy volume data
- **WHEN** an administrator runs `./scripts/restore-prod-database.sh` on the VPS
- **THEN** the script extracts database contents from legacy `techdaily_pgdata_prod`
- **AND** loads them into `deeppace_postgres_prod` (`deeppace_db`)
- **AND** verifies that existing user accounts and learning artifacts are fully queryable.

---

### Requirement: Production Domain & SSL Reverse Proxy Termination
The production reverse proxy service (`nginx/nginx.conf`) SHALL terminate TLS 1.2 and TLS 1.3 traffic for the primary production domain `deeppace.mersly.com`, utilizing a valid Let's Encrypt multi-domain SAN certificate and private key mounted from `/etc/letsencrypt/live/deeppace.duckdns.org/`:

1. **Virtual Host Routing**:
   - HTTP requests on port 80 SHALL redirect non-ACME traffic to HTTPS (`301 Moved Permanently`) targeting `https://deeppace.mersly.com$request_uri`.
   - The ACME challenge directory `/.well-known/acme-challenge/` SHALL be served directly from `/var/www/certbot` over HTTP port 80 to enable automated Let's Encrypt issuance and renewals for all covered domains without downtime.
   - The HTTPS server blocks SHALL serve `deeppace.mersly.com` as the canonical virtual host and permanently redirect (`301 Moved Permanently`) all requests targeting the legacy domains `deeppace.duckdns.org` and `techdaily.duckdns.org` to `https://deeppace.mersly.com$request_uri`.
2. **Cryptographic Suite & Protocols**:
   - The SSL configuration SHALL restrict protocols to TLSv1.2 and TLSv1.3 with high-cipher strength (`HIGH:!aNULL:!MD5`) and server-side cipher prioritization.
   - HTTP/2 (`http2 on`) SHALL be enabled on port 443 for low-latency asset streaming.
3. **Cloudflare Proxy Real-IP Restoration & CORS Propagation**:
   - The reverse proxy SHALL trust official Cloudflare IPv4 and IPv6 proxy ranges and restore `$remote_addr` from `CF-Connecting-IP` so rate-limiting zones and access logs evaluate authentic client IPs.
   - The reverse proxy SHALL propagate client host headers (`proxy_set_header Host $host`, `proxy_set_header X-Forwarded-Proto https`) to upstream containers (`frontend:3000` and `backend:5000`).
   - The production container environments (`docker-compose.prod.yml` and `docker-compose.1gb.yml`) SHALL configure `Cors__AllowedOrigins__0` with fallback `https://deeppace.mersly.com` and retain `https://deeppace.duckdns.org` and `https://techdaily.duckdns.org` as allowed origins during client migration windows.

#### Scenario: User navigates to production domain via HTTPS
- **WHEN** a client performs an HTTPS handshake to `https://deeppace.mersly.com` (directly or via Cloudflare Full Strict proxy)
- **THEN** Nginx presents a valid Let's Encrypt SAN certificate covering `deeppace.mersly.com`, `deeppace.duckdns.org`, and `techdaily.duckdns.org`
- **AND** the browser connects securely with zero certificate warnings (`NET::ERR_CERT_COMMON_NAME_INVALID`).

#### Scenario: User navigates to legacy techdaily domain via HTTPS
- **WHEN** a client sends an HTTPS request to `https://techdaily.duckdns.org/any/path?param=value`
- **THEN** Nginx completes the TLS handshake without certificate warnings
- **AND** responds with `HTTP 301 Moved Permanently`
- **AND** the `Location` header is set to `https://deeppace.mersly.com/any/path?param=value`.

#### Scenario: User navigates to legacy techdaily domain via HTTP
- **WHEN** a client sends an HTTP request to `http://techdaily.duckdns.org/any/path?param=value`
- **THEN** Nginx responds with `HTTP 301 Moved Permanently`
- **AND** the `Location` header is set to `https://deeppace.mersly.com/any/path?param=value`.

#### Scenario: User navigates to legacy deeppace.duckdns.org domain via HTTP or HTTPS
- **WHEN** a client sends an HTTP or HTTPS request to `deeppace.duckdns.org/any/path?param=value`
- **THEN** Nginx completes any HTTPS TLS handshake without certificate warnings
- **AND** responds with `HTTP 301 Moved Permanently`
- **AND** the `Location` header is set to `https://deeppace.mersly.com/any/path?param=value`.

#### Scenario: Certbot executes automated HTTP-01 challenge renewal
- **WHEN** Certbot initiates an ACME HTTP-01 challenge probe to `http://deeppace.mersly.com/.well-known/acme-challenge/{token}`, `http://deeppace.duckdns.org/.well-known/acme-challenge/{token}`, or `http://techdaily.duckdns.org/.well-known/acme-challenge/{token}`
- **THEN** Nginx responds with `HTTP 200 OK` from `/var/www/certbot` without redirecting to HTTPS
- **AND** the ACME validation completes successfully.

#### Scenario: Cloudflare proxy forwards client request with CF-Connecting-IP
- **WHEN** a client reaches `https://deeppace.mersly.com` through a Cloudflare edge IP with header `CF-Connecting-IP: 203.0.113.10`
- **THEN** Nginx resolves `$remote_addr` to `203.0.113.10` for rate-limiting zones and upstream `X-Real-IP` forwarding.

#### Scenario: Backend accepts cross-origin API requests from DeepPace domain
- **WHEN** the frontend on `https://deeppace.mersly.com` sends a CORS preflight `OPTIONS /api/v1/daily/today` with `Origin: https://deeppace.mersly.com`
- **THEN** the backend responds with `Access-Control-Allow-Origin: https://deeppace.mersly.com` and `Access-Control-Allow-Credentials: true`.

### Requirement: Relational Soft Delete Partial Unique Index Invariant
The relational persistence layer SHALL configure partial unique indexes filtered by `WHERE "IsDeleted" = false` on all soft-deletable entities declaring unique business constraints. Soft-deleted records SHALL NOT prevent active records from utilizing the same business key.

#### Scenario: Re-registration with a previously soft-deleted email
- **WHEN** a user account with email `engineer@example.com` is marked `IsDeleted = true` and a new registration request is submitted with `engineer@example.com`
- **THEN** the registration succeeds and persists a new active user without database unique constraint violation

#### Scenario: Re-importing a document with an identical slug after soft deletion
- **WHEN** a document book with slug `design-patterns` is soft-deleted and a user imports a new document generating the slug `design-patterns`
- **THEN** the persistence layer allows the import without slug uniqueness conflict

### Requirement: Low-Memory Production Host & Container Resource Boundaries
The platform SHALL provide a dedicated `docker-compose.1gb.yml` profile for 1.0 GB RAM hosts while preserving `docker-compose.prod.yml` for high-memory hosts. The 1 GB profile SHALL cap aggregate container memory below 750 MB, restrict database shared buffers to 128 MB, enforce .NET workstation garbage collection under a 192 MB (`201326592` byte) heap ceiling, and provide host swap (`zram` compressed RAM swap preferred, backed by a 2 GB host swap file) documented in `docs/deployment-1gb-vps.md`. The local development script (`run-dev.sh`) SHALL allocate 4096 MB heap to prevent worker out of memory errors.

#### Scenario: Database container launches under 1gb profile constraints
- **WHEN** `docker compose -f docker-compose.1gb.yml up -d` initializes the PostgreSQL container
- **THEN** PostgreSQL initializes with `shared_buffers = 128MB`, `work_mem = 4MB`, `maintenance_work_mem = 64MB`, and `effective_cache_size = 512MB`
- **AND** the database container does not encounter shared memory allocation errors or exceed its `220M` cgroup limit.

#### Scenario: Backend container initializes under workstation GC and heap ceiling in 1gb profile
- **WHEN** the backend API container starts in the 1 GB profile environment
- **THEN** .NET 10 initializes with `DOTNET_gcServer = 0` and `DOTNET_GCHeapHardLimit = 201326592`
- **AND** the backend process triggers garbage collection deterministically within its 300 MB container limit without being terminated by the host OOM killer.

#### Scenario: Production stack memory usage remains within 1 GB host headroom
- **WHEN** all production containers in `docker-compose.1gb.yml` are active under standard traffic
- **THEN** individual container limits enforce `db: 220M`, `backend: 300M`, `frontend: 150M`, `nginx: 30M`
- **AND** the sum of container memory usage remains below `750MB`
- **AND** the host operating system maintains at least 200 MB of available physical RAM.

#### Scenario: Development server launches with extended heap capacity
- **WHEN** developer or agent executes `./run-dev.sh`
- **THEN** the script exports `NODE_OPTIONS="--max-old-space-size=4096"` prior to starting the Nuxt dev server
- **AND** the Vite/Nitro worker threads compile and reload modules without triggering `ERR_WORKER_OUT_OF_MEMORY`.

### Requirement: Automated CI Backend Integration & PostgreSQL Service Test Harness
The continuous integration workflow for backend services (`.github/workflows/ci.yml`) SHALL provision a dedicated PostgreSQL service container with the `pgvector` extension (`pgvector/pgvector:pg17`), binding port 5432 and injecting `TEST_POSTGRES_CONNECTION` into the test execution environment to validate all unit, integration, and database concurrency suites prior to artifact deployment.

#### Scenario: Backend CI Test Execution with PostgreSQL Service
- **WHEN** a push or pull request triggers the `DeepPace CI` workflow
- **THEN** the `backend-ci` runner launches a healthy `pgvector/pgvector:pg17` container on port 5432, passes `TEST_POSTGRES_CONNECTION` to `dotnet test`, and completes all backend test suites with 100% pass rate.

#### Scenario: Schema Migration and Concurrency Isolation in Test Database
- **WHEN** database integration and concurrency tests execute against the test PostgreSQL instance
- **THEN** the required relational schema is migrated on demand, dynamic isolated test databases are created and disposed without leaking connections or state, and row-level locks and slug unique constraint conflicts are verified under concurrency.

#### Scenario: Test Suite Resilience Outside CI Environment
- **WHEN** backend tests are executed locally without an active PostgreSQL test instance or without `TEST_POSTGRES_CONNECTION`
- **THEN** tests requiring a live PostgreSQL instance report skipped status gracefully without throwing unhandled `TypeInitializationException` or aborting the test runner process.

### Requirement: Frontend Automated Static Linting & Quality Gates
The frontend codebase SHALL provide automated linting scripts (`npm run lint` and `npm run lint:fix`) integrated with `@nuxt/eslint` and flat configuration (`eslint.config.mjs`) targeting Nuxt 4, Vue 3.5 Composition API, and TypeScript. The linting rules SHALL enforce Vue template safety rules (`vue/no-v-html`, `vue/no-template-target-blank`), check statically lintable component and prop declarations, eliminate unused variables and dead imports, and restrict unconstrained `any` types while preserving Nuxt auto-imports without false-positive `no-undef` violations. Authored codebase SHALL pass with zero lint errors and zero unhandled lint warnings. Legitimate Markdown-it/KaTeX and Shiki rendering points utilizing `v-html` SHALL be explicitly audited and accompanied by scoped eslint-disable directives explaining their actual client-side HTML/URL protections or code escaping, without claiming server sanitization. Full component, prop, and application type validation SHALL be performed by the separate frontend typechecking command rather than inferred from lint or build success.

#### Scenario: Running frontend lint command
- **WHEN** developer or CI executes `npm run lint` in the `frontend/` directory
- **THEN** ESLint executes across authored Vue and TypeScript files, reports violations, and retains its native exit status without changing source files.

#### Scenario: Running frontend lint auto-fix command
- **WHEN** developer executes `npm run lint:fix` in the `frontend/` directory
- **THEN** ESLint automatically corrects fixable style and formatting violations across authored Vue and TypeScript files without introducing behavioral regressions.

#### Scenario: Audited v-html render points document their actual trust boundary
- **WHEN** a component renders markdown or syntax-highlighted HTML using `v-html`
- **THEN** the usage carries an explicit scoped eslint-disable comment explaining the applicable client Markdown-it raw-HTML and URL protections or Shiki code escaping, without claiming server sanitization
- **AND** untrusted raw HTML and unsafe link URLs are not inserted as executable markup.

#### Scenario: Lint warnings remain observable
- **WHEN** lint completes without errors but reports warnings
- **THEN** warnings remain visible even when ESLint exits zero
- **AND** the result is not described as warning-free or checked against a warning allowance, count ceiling, or debt ratchet.

#### Scenario: Lint encounters an error or invalid configuration
- **WHEN** ESLint reports an error, parsing failure, or invalid configuration
- **THEN** the lint command retains the native nonzero exit status instead of converting the failure into accepted debt.

#### Scenario: Custom quality commands are retired
- **WHEN** a developer inspects the available frontend validation commands after the cutover
- **THEN** native lint, lint auto-fix, typecheck, test, and build commands remain available
- **AND** `quality:check` and `quality:baseline` are absent without compatibility aliases or replacement accepted-debt commands.

### Requirement: Stable Pagination DOM Keying Contract
Shared pagination navigation components (`BasePagination.vue`) rendering mixed sequences of numerical page triggers and ellipsis indicators SHALL assign distinct, stable DOM keys to each rendered item. Keying MUST NOT use raw array indices alone, preventing element state and focus desynchronization across pagination page updates.

#### Scenario: Navigating between page ranges with shifting ellipses
- **WHEN** user transitions from an initial page range (e.g. `[1, 2, 3, 4, '...', 10]`) to an intermediate page range (e.g. `[1, '...', 5, 6, 7, '...', 10]`)
- **THEN** numerical page buttons retain keys derived from their page numbers (`page-1`, `page-5`), and ellipsis indicators receive contextual keys distinguishing leading from trailing ellipsis (`ellipsis-start`, `ellipsis-end`), ensuring DOM nodes are cleanly replaced rather than mismatched across re-renders.

### Requirement: Frontend Authored-Code Lint Coverage
Frontend linting SHALL cover authored application, configuration, tests, E2E JavaScript, and service-worker code with appropriate execution globals. Generated output, generated declarations, and non-code assets SHALL remain excluded. Authored declarations SHALL participate in application typechecking.

#### Scenario: Authored browser scripts and service worker are linted
- **WHEN** lint encounters an authored E2E JavaScript file or `public/sw.js` containing a lint violation
- **THEN** that file receives applicable diagnostics rather than an ignored-file result
- **AND** legitimate execution globals do not produce false-positive undefined-global errors.

#### Scenario: Generated output is not treated as authored source
- **WHEN** prepared output, production bundles, generated declarations, or screenshots exist
- **THEN** lint excludes them without blanket exclusions for authored E2E JavaScript or the service worker.

#### Scenario: Authored declarations affect a type contract
- **WHEN** an authored declaration changes an application type contract
- **THEN** typechecking validates its effect independently of declaration-file lint exclusions.

### Requirement: Frontend Static Type Checking
The frontend SHALL expose a standalone `npm run typecheck` for authored Vue SFCs, TypeScript, declarations, and project configuration using the prepared application/server/shared/tooling contexts (`vue-tsc --noEmit`). Authored application files, components, stores, and composables SHALL compile with zero type diagnostics (0 errors). The command SHALL preserve strictness, aliases, diagnostics, and the compiler's native exit status without an accepted-debt mode or blanket suppressions. Lint, unit tests, and bundling SHALL NOT substitute for typechecking.

#### Scenario: Clean authored code typecheck execution
- **WHEN** developer or CI executes `npm run typecheck` in the `frontend/` directory
- **THEN** `vue-tsc` executes against all authored Vue SFCs, TypeScript files, stores, composables, and configuration
- **AND** reports exactly 0 diagnostics and exits with code 0.

#### Scenario: A component receives an incompatible prop
- **WHEN** an application component receives a prop incompatible with its declared type
- **THEN** typechecking reports the mismatch and returns nonzero even if bundling succeeds.

#### Scenario: Existing semantic type diagnostics are visible
- **WHEN** the project contains existing semantic type errors
- **THEN** the command displays them and retains its nonzero exit status
- **AND** no ledger, suppression added for this cutover, or wrapper reclassifies that execution as passing.

#### Scenario: Invalid project configuration is reported
- **WHEN** the compiler rejects project configuration
- **THEN** its diagnostics and nonzero exit status remain visible rather than becoming accepted type debt.

### Requirement: Frontend CI Native Lint Enforcement
Frontend CI SHALL invoke native lint once before its existing tests and production build, retaining installation and publication dependencies. Any failing stage SHALL block dependent publication/deployment. Standalone typechecking SHALL remain outside the required CI stages in this change; CI SHALL NOT claim that unperformed typechecking passed.

#### Scenario: Native lint fails
- **WHEN** the CI lint command returns nonzero
- **THEN** subsequent frontend tests/build do not execute as successful validation stages
- **AND** dependent image publication and deployment remain blocked.

#### Scenario: Native lint reports warnings without errors
- **WHEN** lint returns zero while reporting warnings
- **THEN** CI retains the warning output and continues to its existing tests and build
- **AND** no baseline comparison or non-growing-debt guarantee is implied.

#### Scenario: A completed frontend CI pass does not duplicate work
- **WHEN** installation and native lint succeed
- **THEN** the existing full test suite and production build each execute once
- **AND** the job requires no quality comparison SHA, baseline bootstrap, or softened typecheck.

#### Scenario: Manual dispatch needs no diagnostic comparison input
- **WHEN** a maintainer manually dispatches CI
- **THEN** frontend validation does not require a `quality-base` input or fetch comparison data for diagnostics.

### Requirement: Scope-Proportional Frontend Verification
Frontend verification SHALL select checks according to affected behavior, preserve the UI dual gate, and distinguish executed evidence from recommendations. README SHALL provide concise command and CI policy guidance; behavioral requirements SHALL remain in OpenSpec. Permanent tests SHALL protect application behavior rather than assert validation-script text or styling.

#### Scenario: Source changes are validated during iteration
- **WHEN** a developer iterates on isolated frontend behavior
- **THEN** lint and existing behavioral tests can target the affected files while type validation uses the prepared project
- **AND** unrelated suites, coverage collection, and full builds are not repeated after every edit.

#### Scenario: UI work reaches completion
- **WHEN** changed UI behavior is ready for sign-off
- **THEN** the full frontend test suite and authentic bilingual desktop/mobile screenshots satisfy the existing dual gate.

#### Scenario: Only documentation changes
- **WHEN** a change modifies documentation without executable configuration or frontend behavior
- **THEN** verification validates the changed documentation without requiring unrelated builds or browser journeys.

#### Scenario: A browser check has no comparison baseline
- **WHEN** screenshots are captured and inspected without approved image-comparison baselines
- **THEN** the report describes current-state visual inspection rather than claiming automated visual-regression comparison.

### Requirement: Single-LTS workstation runtime
After migration, the workstation SHALL retain exactly one user-managed Node installation, matching DeepPace's selected LTS release. Fresh interactive shells outside the project, at its root, and inside `frontend/` SHALL resolve that runtime without manual version-selection commands, per-project CLI reinstalls, or an additional Node installation.

#### Scenario: Developer opens a fresh terminal
- **WHEN** the developer opens a new interactive shell in the home directory
- **THEN** Node resolves to the retained LTS release without a manual environment command.

#### Scenario: Developer enters or leaves DeepPace
- **WHEN** the developer moves between the home directory, project root, and `frontend/`
- **THEN** the Node release and migrated CLI availability remain consistent
- **AND** the move neither requests a version choice nor reinstalls Node or global tools.

#### Scenario: Migration reports completion
- **WHEN** the migration is declared complete
- **THEN** the user-managed runtime inventory contains only the selected release
- **AND** default selection and persistent command references do not depend on removed installations.

### Requirement: Global-tool continuity during runtime migration
Runtime migration SHALL preserve the installed global-tool set and configuration, except the user-approved duplicate npm omp package, which SHALL be replaced by the existing standalone omp. Duplicate retained packages SHALL use designated source versions; source-only tools SHALL not be dropped. The declared npm version SHALL take precedence over old runtime npm versions.

#### Scenario: Global tools exist across several old installations
- **WHEN** the migration transfers the inventory to the selected runtime
- **THEN** every distinct retained tool is available under that runtime, with omp available through its preserved standalone installation
- **AND** duplicate tools match the designated source versions rather than being silently upgraded or downgraded.

#### Scenario: A tool exists only in an older installation
- **WHEN** a tool is absent from the designated source but present in another old installation
- **THEN** that tool and its inventoried version are preserved before the old installation is removed.

#### Scenario: Migrated tools are launched normally
- **WHEN** the developer invokes OpenSpec, installed coding-agent CLIs, and language servers through their ordinary entry points
- **THEN** they start under the supported environment without absolute paths into removed runtime directories
- **AND** existing user configuration and credentials remain unchanged.

#### Scenario: Old runtime contains a different npm version
- **WHEN** the source global inventory contains npm that differs from the project declaration
- **THEN** the selected runtime uses the project's declared npm version
- **AND** this exception does not discard other inventoried tools or alter application dependencies arbitrarily.

#### Scenario: The existing standalone omp supersedes its duplicate npm package
- **GIVEN** the user's explicit choice to keep standalone omp `18.12.1` instead of npm omp `18.6.1`
- **WHEN** the global-tool inventory is reconciled
- **THEN** the duplicate npm omp package is removed from the selected runtime
- **AND** the existing standalone binary and settings remain unchanged and its normal command starts successfully without installing Bun.

### Requirement: Verified and non-destructive runtime retirement
Old runtimes SHALL remain until CLI/fresh-shell checks, clean installation, native lint, the full test suite, production build, and dev/container startup succeed. Independently evidenced pre-existing typecheck diagnostics SHALL remain visible but SHALL not alone block retirement; new typecheck failures SHALL block it. Active dependencies on old runtimes SHALL block removal until controlled handover. Removal SHALL preserve unrelated files and application data.

#### Scenario: Tool migration or application verification fails
- **WHEN** a required CLI fails to migrate or verification finds a new runtime-related failure
- **THEN** old installations remain recoverable and migration is not reported complete
- **AND** the failure remains visible rather than being bypassed to permit cleanup.

#### Scenario: A running tool still needs an old installation
- **WHEN** a process or persistent launcher still depends on a retiring runtime or its packages
- **THEN** removal waits for an explicit, verified handover
- **AND** migration does not kill the user's terminal, coding session, or unrelated services merely to finish removal.

#### Scenario: Existing type diagnostics are observed during verification
- **WHEN** standalone typechecking reports independently evidenced pre-existing diagnostics
- **THEN** its actual nonzero result is reported separately from the absence of new migration regressions
- **AND** it is not described as passing or suppressed by this migration.

#### Scenario: A mandatory check has a pre-existing failure
- **WHEN** dependency installation, native lint, the full test suite, or production build fails even for a pre-existing reason
- **THEN** retirement remains blocked
- **AND** the pre-existing-typecheck exception does not reclassify that failed mandatory check as acceptable.

#### Scenario: Retirement succeeds
- **WHEN** all required verification and process handovers have completed
- **THEN** only the superseded user-managed Node installations and obsolete references are removed
- **AND** the final shell and CLI smoke checks still succeed without those installations.

### Requirement: Nginx Upstream Latency Observability and Keepalive Pooling
The production Nginx reverse proxy (`nginx/nginx.conf`) SHALL record request and upstream response latency (`$request_time` and `$upstream_response_time`) in structured access logs, and SHALL maintain HTTP/1.1 keepalive connection pools to `frontend_upstream` and `backend_upstream`.

#### Scenario: Nginx logs total and upstream latency for proxied requests
- **WHEN** Nginx serves an API or SSR request through `backend_upstream` or `frontend_upstream`
- **THEN** the access log entry includes both `$request_time` and `$upstream_response_time` alongside status code and request URI.

#### Scenario: Nginx reuses upstream keepalive connections
- **WHEN** Nginx proxies HTTP requests to `backend_upstream` or `frontend_upstream`
- **THEN** the upstream blocks define `keepalive` connection pools and HTTP proxy locations clear the `Connection` header (`proxy_set_header Connection ""`) for non-WebSocket HTTP/1.1 requests.

### Requirement: Settings Initial Hydration Skeleton
On an uncached visit, the Settings interface SHALL render a loading skeleton inside the active tab panel while profile data and client notification status initialize in parallel, and SHALL reveal populated controls in a single render without displaying hardcoded default values or allowing premature submission.

#### Scenario: First uncached visit to Settings General tab
- **WHEN** an authenticated user with a saved mastery track of `Mid-Level Engineer` opens `/settings` before their profile has been fetched in the current session
- **THEN** the General tab renders a loading skeleton rather than flashing `Deep Work & Focus Practitioner` or an empty full-name input
- **AND** once profile data resolves, the identity badge, mastery track selector, daily goal, timezone, and full-name input appear populated with the user's persisted values in a single render.

#### Scenario: Uncached visit to Settings Notifications or Security tab
- **WHEN** an authenticated user opens `/settings?tab=notifications` or `/settings?tab=security` before profile and notification status initialization has completed
- **THEN** the active tab displays a loading skeleton until initialization finishes
- **AND** browser push support detection does not flash an unsupported-browser warning during SSR hydration
- **AND** the Security tab does not hide and then abruptly insert the current-password field after mount.

### Requirement: Settings Cache-First In-Session Revisit
When the active user's profile is already cached in the current authenticated session, Settings forms SHALL initialize immediately from cached profile data without a loading flash while revalidating silently in the background.

#### Scenario: Subsequent visit to Settings within the same session
- **WHEN** an authenticated user whose profile is already cached in the current session navigates back to `/settings`
- **THEN** the form controls render immediately with the cached user values and zero visual jump
- **AND** fresh profile data is revalidated in the background.

### Requirement: Session Profile Synchronization & Account Switch Isolation
Persisted profile updates to display identity, mastery track, and daily goal SHALL remain synchronized with the active client session profile, and signing out or switching accounts SHALL clear any cached user profile so previous account data cannot appear in subsequent views. When an account has no stored mastery track value, Settings SHALL consistently default to `Deep Work & Focus Practitioner`.

#### Scenario: Profile update synchronizes session identity and learning defaults
- **WHEN** an authenticated user updates their name, mastery track, or daily goal in Settings and saves successfully
- **THEN** the active client session profile reflects the updated name, mastery track, and daily goal immediately across views without requiring a full reload.

#### Scenario: Account logout or switch clears cached profile state
- **WHEN** a user logs out and another user signs in within the same browser session
- **THEN** cached profile data from the previous user is cleared before the new user views Settings
- **AND** Settings does not display the prior account's name, mastery track, or schedule preferences.

### Requirement: Immutable Caching for Build-Hashed Assets and Localization Payloads
The frontend Nitro server and Nginx reverse proxy SHALL serve build-hashed bundles (`/_nuxt/**`) and localization payloads (`/_i18n/**`) with `Cache-Control: public, max-age=31536000, immutable`, and SHALL serve `/favicon.svg` with `Cache-Control: public, max-age=86400`, while keeping existing security and cross-origin isolation headers intact.

#### Scenario: Client or proxy fetches build-hashed localization JSON
- **WHEN** a client requests `GET /_i18n/<hash>/<locale>/messages.json`
- **THEN** the response includes `Cache-Control: public, max-age=31536000, immutable`
- **AND** preserves `Content-Security-Policy`, `X-Content-Type-Options`, `Referrer-Policy`, `Strict-Transport-Security`, and `Permissions-Policy`.

#### Scenario: Client or proxy fetches build-hashed Nuxt assets
- **WHEN** a client requests `GET /_nuxt/<hashed-asset>`
- **THEN** the response includes `Cache-Control: public, max-age=31536000, immutable`
- **AND** preserves `Cross-Origin-Resource-Policy: cross-origin`, `Cross-Origin-Embedder-Policy: credentialless`, and all security headers.

#### Scenario: Client fetches favicon.svg
- **WHEN** a client requests `GET /favicon.svg`
- **THEN** the response includes `Cache-Control: public, max-age=86400` and preserves all security headers.
