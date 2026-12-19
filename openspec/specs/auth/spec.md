# Auth Specification

## Purpose
Provides hybrid authentication, Google OAuth account linkage, and password initialization workflows enabling users on mobile devices or alternative environments to seamlessly authenticate with email and password.

## Requirements

### Requirement: Google OAuth Password Setup & State Visibility
The system SHALL expose whether an authenticated user account has an active password configured (`hasPassword`) and allow users with Google OAuth accounts (`isGoogleLinked: true`) to establish or update an email login password without providing an existing password (`currentPassword`).

For accounts linked to Google OAuth (`!string.IsNullOrEmpty(user.GoogleSubjectId)`), the password update endpoint (`PUT /api/v1/user/change-password`) SHALL NOT require `currentPassword`, regardless of whether `hasPassword` is `false` or `true`.

For standard accounts without Google OAuth linkage (`string.IsNullOrEmpty(user.GoogleSubjectId)`), the password update endpoint SHALL strictly require and verify `currentPassword` whenever `hasPassword` is `true`.

#### Scenario: User with Google account checks password status
- **WHEN** an authenticated user calls `GET /api/v1/user/profile`
- **THEN** the system returns `hasPassword: false` and `isGoogleLinked: true` when no PBKDF2 password hash is present.

#### Scenario: User with Google account creates first password
- **WHEN** user sends `PUT /api/v1/user/change-password` with `newPassword` (length >= 8) and no `currentPassword`
- **THEN** the system hashes the new password with PBKDF2-HMAC-SHA256 (600,000 iterations, 16-byte random salt), updates `user.PasswordHash`, and returns `200 OK`.
- **THEN** subsequent profile requests return `hasPassword: true`.

#### Scenario: User with Google account updates existing password without current password
- **WHEN** a user with `isGoogleLinked: true` and `hasPassword: true` sends `PUT /api/v1/user/change-password` with a valid `newPassword` (length >= 8) and null or omitted `currentPassword`
- **THEN** the system updates `user.PasswordHash` with the new hashed password and returns `200 OK`.

#### Scenario: Standard user without Google account must provide current password
- **WHEN** a user with `isGoogleLinked: false` and `hasPassword: true` sends `PUT /api/v1/user/change-password` with null, empty, or incorrect `currentPassword`
- **THEN** the system rejects the request with `HTTP 400 Bad Request` and error code `USER_CURRENT_PASSWORD_INCORRECT`.

---

### Requirement: In-App Mobile Handoff Guidance
The system SHALL provide contextual guidance to Google OAuth users prompting them to set or update their email login password on the Profile Security tab without blocking them with a current password requirement.

The "Current Password" input field SHALL ONLY be displayed and required for standard accounts (`!isGoogleLinked && hasPassword`). For Google-linked accounts (`isGoogleLinked: true`), the "Current Password" field SHALL be omitted regardless of `hasPassword` state.

#### Scenario: User visits Profile Security tab without a password
- **WHEN** user navigates to `/profile` and selects the "Security & Password" tab with `hasPassword: false`
- **THEN** the UI displays an informative alert highlighting that setting a password allows logging in with email and password on mobile or other devices.
- **THEN** the UI hides the "Current Password" input field and changes the submit action button to "Set Password" (Thiết Lập Mật Khẩu).

#### Scenario: Google user logs in on desktop for first time
- **WHEN** user signs in via Google OAuth on desktop
- **THEN** a non-intrusive banner appears suggesting the user create a password for easy access on mobile devices.

#### Scenario: Google user visits Profile Security tab with existing password
- **WHEN** a user with `isGoogleLinked: true` and `hasPassword: true` navigates to `/profile` and selects the "Security" tab
- **THEN** the UI hides the "Current Password" input field
- **AND** the Google banner informs the user that their account is linked to Google and their email password can be updated directly without entering their current password
- **AND** the submit action button displays "Update Password" (`profile.update_password_btn`).

### Requirement: OTP-Verified Email Registration
Registration SHALL prove control of the email address before any account is created. No `User` row SHALL exist for an unverified email.

The flow has two steps:
1. **Request**: `POST /api/v1/auth/register` accepts name, email, and password (length >= 8). If an account with that email already exists, the system SHALL reject with `AUTH_EMAIL_EXISTS`. Otherwise the system SHALL hold the pending registration (email, name, password hash, locale) in transient server-side storage, issue a registration OTP (see the OTP policy requirement), and email it. The response SHALL NOT include an authenticated session.
2. **Confirm**: `POST /api/v1/auth/register/verify` accepts the email and the OTP. On a valid, unexpired, unconsumed OTP with attempts remaining, the system SHALL create the `User` from the held pending registration, issue access and refresh tokens, and return an authenticated session identical to a successful login. The newly created account SHALL start with an EMPTY library and the system SHALL NOT provision any starter content or run starter-handbook first-time provisioning.

Pending registrations SHALL expire with their OTP and SHALL NEVER surface as usable accounts.

#### Scenario: New email registration requests a verification code
- **WHEN** a visitor submits a unique email, name, and valid password to `POST /api/v1/auth/register`
- **THEN** the system stores the pending registration, emails a 6-digit code, and responds without an authenticated session

#### Scenario: Registration with an existing email is rejected clearly
- **WHEN** a visitor submits an email that already has an account to `POST /api/v1/auth/register`
- **THEN** the system responds with error code `AUTH_EMAIL_EXISTS` and sends no verification email

#### Scenario: Verifying the code creates the account and signs in
- **WHEN** the visitor submits the correct OTP to `POST /api/v1/auth/register/verify`
- **THEN** the system creates the user and returns an access token plus a refresh-token cookie
- **AND** the new account's library is empty, with no starter content provisioned

#### Scenario: No account exists until the code is verified
- **WHEN** a visitor requests a registration OTP but never submits a valid code
- **THEN** no `User` row is created and the pending registration expires with the OTP

#### Scenario: Verification with a wrong code is rejected and counts an attempt
- **WHEN** the visitor submits an incorrect OTP to `POST /api/v1/auth/register/verify`
- **THEN** the system rejects it with an OTP error code, increments the attempt counter, and creates no account

### Requirement: One-Time Passcode Issuance and Validation Policy
Email one-time passcodes (OTPs) used for registration and password reset SHALL follow a single issuance and validation policy:
- The code SHALL be a 6-digit numeric value generated with a cryptographically secure random source.
- The code SHALL expire 10 minutes after issuance.
- The code SHALL be stored only as a cryptographic hash (never plaintext) and compared by hash.
- A code SHALL be single-use: once a verification succeeds it SHALL be marked consumed and SHALL NOT verify again.
- The system SHALL allow at most 5 incorrect verification attempts per issued code; on the 5th failure the code SHALL be invalidated and a new request required.
- Resending a code SHALL be rate-limited by a 60-second cooldown per email and purpose; a request inside the cooldown SHALL be rejected with `AUTH_OTP_RESEND_COOLDOWN`.
- OTP request and verification endpoints SHALL be rate-limited to bound abuse.

#### Scenario: Issued code expires after ten minutes
- **WHEN** a code is issued and 10 minutes elapse before it is submitted
- **THEN** verification fails with `AUTH_OTP_EXPIRED`

#### Scenario: Code is invalidated after five wrong attempts
- **WHEN** an incorrect code is submitted 5 times for the same issued OTP
- **THEN** the OTP is invalidated and further submissions fail with `AUTH_OTP_MAX_ATTEMPTS` until a new code is requested

#### Scenario: Resend within cooldown is rejected
- **WHEN** a client requests a new code within 60 seconds of the previous request for the same email and purpose
- **THEN** the system rejects the request with `AUTH_OTP_RESEND_COOLDOWN`

#### Scenario: Consumed code cannot be reused
- **WHEN** a code that already completed a successful verification is submitted again
- **THEN** verification fails with `AUTH_OTP_INVALID`

### Requirement: Email-Based Password Setup for Stranded Mobile Users
The system SHALL let a user reset or establish an email/password credential by proving control of their registered email through a one-time passcode (OTP), without requiring an existing password. This covers both standard accounts that forgot their password and Google-linked accounts that have never set one.

The flow has two steps:
1. **Request**: `POST /api/v1/auth/forgot-password` accepts an email. The system SHALL respond `200 OK` regardless of whether the email is registered (anti-enumeration). When the email maps to an existing account, the system SHALL issue a password-reset OTP (see the OTP policy requirement) and email it to that address.
2. **Confirm**: `POST /api/v1/auth/reset-password` accepts the email, the OTP, and a new password (length >= 8). On a valid, unexpired, unconsumed OTP with attempts remaining, the system SHALL set the account's password hash, mark the OTP consumed, and revoke all of the user's refresh-token families (see `refresh-tokens`).

After a successful reset every session is invalidated: an email/password user SHALL re-authenticate manually with the new password, while a Google-linked user MAY re-authenticate via Google OAuth without a manual password login.

#### Scenario: Unauthenticated visitor requests password initialization on login page
- **WHEN** an unauthenticated visitor on `/login` submits their email via the forgot-password flow
- **THEN** the system responds `200 OK` and, if the email is registered, emails a 6-digit password-reset OTP

#### Scenario: Forgot-password request for an unknown email does not reveal existence
- **WHEN** a visitor submits an email that is not registered to `POST /api/v1/auth/forgot-password`
- **THEN** the system responds `200 OK` with no indication of whether the account exists and sends no email

#### Scenario: User completes a password reset with a valid code
- **WHEN** a user submits their email, the correct OTP, and a new password (length >= 8) to `POST /api/v1/auth/reset-password`
- **THEN** the system updates the password hash, marks the OTP consumed, and revokes all of the user's refresh-token families
- **AND** the response requires the user to sign in again with the new password

#### Scenario: Google-linked account without a password sets one via reset
- **WHEN** a Google-linked user with `hasPassword: false` completes the forgot-password OTP flow with a new password
- **THEN** the system establishes the password hash and subsequent profile requests return `hasPassword: true`
- **AND** the user MAY continue to sign in with Google without a manual password login

#### Scenario: Reset attempt with an invalid or expired code is rejected
- **WHEN** a user submits an incorrect, expired, or already-consumed OTP to `POST /api/v1/auth/reset-password`
- **THEN** the system rejects the request with the corresponding OTP error code and does not change the password

### Requirement: Machine-Readable Authentication Error Codes
The authentication and user account management endpoints (`/api/v1/auth/*` and `/api/v1/user/*`) SHALL return standardized error codes for all credential and validation failures:
- `AUTH_EMAIL_PASSWORD_REQUIRED`: Email or password omitted.
- `AUTH_PASSWORD_TOO_SHORT`: Password length less than 8 characters.
- `AUTH_EMAIL_EXISTS`: Registered account with email already present.
- `AUTH_INVALID_CREDENTIALS`: Email not found or password verification failed.
- `AUTH_GOOGLE_TOKEN_INVALID`: Google ID token invalid, expired, or signature/audience verification failed. This error code SHALL strictly represent external token validation failures and SHALL NOT be returned for internal database connection or user provisioning exceptions.
- `AUTH_GOOGLE_NOT_CONFIGURED`: Google Client ID unconfigured on server.
- `USER_CURRENT_PASSWORD_INCORRECT`: Supplied current password failed verification.
- `USER_NEW_PASSWORD_TOO_SHORT`: New password length less than 8 characters.
- `AUTH_TOKEN_REUSE_DETECTED`: A previously-rotated refresh token was reused (potential theft).
- `AUTH_REFRESH_TOKEN_EXPIRED`: The refresh token has expired.
- `AUTH_OTP_INVALID`: Submitted one-time passcode does not match an active issued code.
- `AUTH_OTP_EXPIRED`: The one-time passcode passed its expiry window.
- `AUTH_OTP_MAX_ATTEMPTS`: Too many incorrect passcode attempts; the code is invalidated and a new one must be requested.
- `AUTH_OTP_RESEND_COOLDOWN`: A new passcode was requested before the resend cooldown elapsed.

Every returned error code SHALL have a corresponding localized message in the system i18n catalog (`en` and `vi`).

#### Scenario: User attempts login with wrong password
- **WHEN** user submits invalid credentials to `POST /api/v1/auth/login`
- **THEN** server returns HTTP 400 with `{ "code": "AUTH_INVALID_CREDENTIALS", "error": "Invalid email or password." }`

#### Scenario: User registers with an existing email
- **WHEN** user submits duplicate email to `POST /api/v1/auth/register`
- **THEN** server returns HTTP 409 with `{ "code": "AUTH_EMAIL_EXISTS", "error": "An account with this email already exists." }`

#### Scenario: Google token validation fails
- **WHEN** client sends an invalid Google ID token to `POST /api/v1/auth/google`
- **THEN** server returns HTTP 400 with `{ "code": "AUTH_GOOGLE_TOKEN_INVALID", "error": "Invalid Google token." }` without leaking internal exception details

#### Scenario: Database connection failure during Google login does not return AUTH_GOOGLE_TOKEN_INVALID
- **WHEN** client sends a valid Google ID token to `POST /api/v1/auth/google` but the database is unreachable or connection fails
- **THEN** the system does NOT return `AUTH_GOOGLE_TOKEN_INVALID`
- **AND** the failure is reported through standard exception and problem details handling.

#### Scenario: OTP verification fails with an expired code
- **WHEN** a user submits an expired one-time passcode to an OTP verification endpoint
- **THEN** the server returns HTTP 400 with `{ "code": "AUTH_OTP_EXPIRED" }` and a localized message

### Requirement: Proactive JWT Expiration Validation
The client-side authentication store SHALL decode the JWT payload `exp` claim and consider tokens expired if `exp * 1000 <= Date.now()`. When initialized or checked, an expired token SHALL be purged from cookies and local storage immediately.

#### Scenario: User visits app with an expired token
- **WHEN** user loads the application after being away for longer than the token lifetime
- **THEN** `authStore.init()` detects that `exp` is in the past, purges `deeppace_token` and `deeppace_user`, and sets `isLoggedIn = false`.
- **THEN** user avatar and protected UI elements display the unauthenticated state rather than a ghost session.

#### Scenario: User evaluates login state with active token
- **WHEN** user has a valid token where `exp * 1000 > Date.now()`
- **THEN** `authStore.isLoggedIn` evaluates to `true`.
---

### Requirement: Global 401 Session Expiration Interception
The HTTP client composable (`useApiClient`) SHALL intercept any response with HTTP status `401 Unauthorized`. It SHALL purge local session credentials, show a localized notification indicating that the session has expired, and redirect the user to the login for the current area, preserving a validated local route as the redirect parameter. Protected admin routes use `/admin/login`; learner routes use `/login`. Existing silent refresh is attempted before terminal session cleanup; transient network/server refresh errors do not clear valid credentials. The learner examples below retain their existing behavior.

To prevent route cancellation and transition race conditions when multiple parallel asynchronous API requests return HTTP 401 simultaneously:
1. `useApiClient` SHALL implement single-flight redirect debouncing (`isRedirectingToLogin`).
2. If a redirect to either area's login is already in flight, subsequent 401 responses SHALL NOT trigger duplicate `navigateTo` invocations.
3. The redirect guard SHALL automatically reset once the navigation resolves or fails.

#### Scenario: Authenticated request fails with 401
- **WHEN** an API call returns `HTTP 401 Unauthorized`
- **THEN** client executes session cleanup via `authStore.logout()` (or internal session reset).
- **THEN** client emits a warning notification: "Your session has expired. Please sign in again."
- **THEN** client navigates to `/login?redirect=<currentUrl>`.

#### Scenario: Concurrent 401 responses trigger exactly one redirect without route cancellation
- **GIVEN** multiple asynchronous requests are initiated concurrently (e.g. daily focus, review stats, and knowledge graph queries)
- **WHEN** all requests fail with `HTTP 401 Unauthorized` in rapid succession
- **THEN** `useApiClient` triggers exactly one `navigateTo('/login?redirect=...')` call
- **AND** discards redundant concurrent redirect calls
- **AND** the active route transition executes cleanly without being aborted mid-flight.

#### Scenario: Terminal unauthorized response in administration
- **WHEN** an authenticated admin request returns 401 and session refresh is definitively rejected
- **THEN** the client clears session and privileged state and redirects once to `/admin/login?redirect=<safeAdminPath>`
- **AND** no learner shell is rendered during the transition.

---

### Requirement: Extended Access Token Lifespan Matching Curriculum
The authentication endpoints (`/api/v1/auth/login`, `/register`, `/google`) SHALL issue JWT access tokens with a 60-minute lifetime. Long-lived session continuity SHALL be provided by refresh tokens (see `refresh-tokens` capability) rather than long-lived access tokens.

#### Scenario: User authenticates successfully
- **WHEN** user signs in via email/password or Google OAuth
- **THEN** the returned JWT access token has an expiration set to 60 minutes from creation time

### Requirement: Route Middleware Token Expiry Validation
The client-side route guard (`frontend/app/middleware/auth.global.ts`) SHALL enforce a strict **Default-Deny** security posture: all platform routes require active authentication by default, with only explicit guest authentication routes (`/login`, `/register`, `/forgot-password`, `/reset-password`, `/admin/login`) and local development playgrounds (`/playground/*`, `/showcase`) exempted.

The numbered rules and existing scenarios below govern learner routes. Admin routes SHALL follow the administrator-specific rules at the end of this requirement. `/admin/login` SHALL remain accessible to authenticated non-admin accounts and SHALL NOT use the learner guest-page redirect.

1. **Server-Side Rendering (SSR) Route Guard & Expiration Verification**:
   - On Server-Side Rendering (`import.meta.server`), when an incoming HTTP request targets any protected route (such as `/library`, `/today`, `/notes`), the middleware SHALL inspect request cookies for session credentials (`deeppace_token` and `refreshToken`).
   - If **neither** `deeppace_token` nor `refreshToken` cookie is present and the shared migration boundary reports no unresolved legacy cookie candidate, the SSR middleware SHALL immediately redirect the HTTP request to `/login` with `redirect={targetUrl}`.
   - If only legacy cookie evidence is present, SSR SHALL use the neutral admission boundary from `client-storage` until browser storage resolves canonical identity; it SHALL NOT authorize that legacy token or render protected markup. Normal canonical admission resumes after that boundary resolves.
   - If `deeppace_token` is present, the SSR middleware SHALL decode the JWT payload `exp` claim. If `exp * 1000 <= Date.now()` (the token has expired) and no `refreshToken` cookie is available to renew it, the SSR middleware SHALL immediately issue an HTTP 302 redirect to `/login` with `redirect={targetUrl}` before rendering the protected application shell (`<AppHeader>`, `<AppSidebar>`).
   - Under no circumstances SHALL the server render a protected application shell with user telemetry and then delegate expired token rejection to client-side hydration, which triggers DOM hydration mismatch collisions.

2. **Client-Side Hydration & Resilient Token Refresh**:
   - When an unauthenticated visitor attempts to navigate to any protected route (including `/`, `/today`, `/library`, `/quiz`, `/review`, `/roadmap`, `/settings`, `/profile`, `/insights`, `/notes`), the middleware SHALL immediately redirect the visitor to `/login`.
   - The middleware SHALL preserve the attempted destination in the `redirect` query parameter (e.g. `/login?redirect=%2Flibrary`).
   - When an authenticated user with a valid, non-expired token navigates to `/login`, the middleware SHALL redirect the user to the target specified by the `redirect` query parameter, or to `/today` if no redirect parameter is present.
   - If a visitor arrives at `/login` with an expired token, the middleware SHALL purge credentials and allow the visitor to stay on `/login`.
   - If a route requires authentication and `authStore.isLoggedIn` is false:
     - The middleware SHALL attempt silent background renewal via `authStore.tryRefreshToken()`.
     - If refresh fails due to transient network disconnection, server restart (HTTP 5xx), or local cross-origin cookie restrictions, the platform SHALL NOT wipe valid user credentials or access tokens from local storage.
     - The user SHALL only be redirected to `/login` with cleared session credentials if the refresh request is explicitly rejected by the authentication authority with HTTP 401 or 403, or if no stored token exists.

#### Scenario: User visits /login with expired token
- **WHEN** visitor navigates to `/login` with an expired token cookie
- **THEN** middleware recognizes the token as expired, clears session, and allows the visitor to stay on `/login` without redirecting back to `/today`.

#### Scenario: Active logged-in user visits /login
- **WHEN** authenticated user with a valid non-expired token navigates to `/login`
- **THEN** middleware redirects to `/today`.

#### Scenario: Unauthenticated visitor attempts to access protected platform route
- **WHEN** an unauthenticated visitor navigates directly to `/library` or `/quiz`
- **THEN** the route middleware intercepts navigation and redirects to `/login?redirect=%2Flibrary` (or respective path)
- **AND** zero protected content or layout chrome is rendered to the visitor.

#### Scenario: Unauthenticated visitor arrives at root URL
- **WHEN** an unauthenticated visitor navigates to `/`
- **THEN** the route middleware redirects to `/login`
- **AND** the executive dashboard is completely inaccessible until authentication completes.

#### Scenario: Pure guest visits protected route directly on SSR
- **WHEN** an unauthenticated visitor without any session cookies makes a direct HTTP request to `/library` or `/today`
- **THEN** the SSR route middleware immediately issues an HTTP 302 redirect to `/login` with the `redirect` query parameter set to the requested path
- **AND** zero HTML of the protected page or its layout container is rendered in the server response.

#### Scenario: Returning user with expired access token visits protected route on SSR
- **WHEN** a visitor with an expired `deeppace_token` cookie visits `/library`
- **THEN** the SSR route middleware decodes JWT expiration on the server, issues an immediate HTTP 302 redirect to `/login?redirect=/library` if no refresh token is present, and suppresses rendering the protected application shell.

#### Scenario: Server-side request with an expired access token
- **WHEN** a visitor makes an HTTP request to `/today` with an expired `deeppace_token` cookie and no refresh token cookie
- **THEN** the server SHALL respond with an HTTP 302 redirect to `/login?redirect=/today`
- **AND** the server SHALL NOT render `<AppHeader>` or `<AppSidebar>` into the HTML response body
- **AND** client-side hydration SHALL mount cleanly on `/login` with zero hydration node mismatch errors.

#### Scenario: Silent token refresh across local development ports
- **WHEN** client-side route navigation occurs with an expired access token in a local environment where refresh cookies cannot be sent across ports
- **AND** the refresh attempt fails with an unauthorized status
- **THEN** the client SHALL redirect cleanly to `/login?redirect={targetUrl}` without corrupting DOM tree structures.

#### Scenario: Administrator route admission on server and client
- **WHEN** a caller visits `/admin` or any `/admin/*` route except `/admin/login`
- **THEN** server-confirmed administrator permission is required before rendering or fetching privileged content
- **AND** anonymous or denied callers are redirected to `/admin/login` with a validated local admin return path.

#### Scenario: Administrator login remains reachable
- **WHEN** a regular signed-in account is redirected to `/admin/login`
- **THEN** the page remains visible with a localized permission message and allows signing in with another account without a redirect loop.

#### Scenario: Permission verification cannot complete
- **WHEN** an SSR or client permission check encounters a transient failure
- **THEN** protected UI remains hidden, a neutral retry state is shown and valid session credentials are retained.

#### Scenario: Canonical identity requires browser migration
- **WHEN** only legacy cookie evidence is visible to SSR and browser storage must resolve canonical identity
- **THEN** the shared migration boundary shows neutral admission without protected shell/content or privileged requests
- **AND** client migration completes before canonical route checks, refresh and permission verification continue.
### Requirement: Mandatory secret configuration at startup
The application SHALL fail fast during startup if the `Jwt:Secret` configuration value is missing, empty, or has fewer than 256 bits of cryptographically random entropy. The `Jwt:Secret` value MUST be generated using a CSPRNG; human-readable, example, or default secrets SHALL NOT be used. The application SHALL NOT fall back to any hardcoded default JWT signing key. The same fail-fast behavior SHALL apply to VAPID key configuration (`WebPush:PrivateKey`, `WebPush:PublicKey`).

#### Scenario: Application starts without JWT secret
- **WHEN** the application starts with `Jwt:Secret` unset or empty
- **THEN** the application throws an exception during startup and does not begin accepting HTTP requests

#### Scenario: Application starts with JWT secret configured
- **WHEN** the application starts with `Jwt:Secret` set to a CSPRNG-generated value with at least 256 bits of entropy
- **THEN** the application starts normally and uses the configured secret for JWT signing

### Requirement: Production CORS origin isolation
The CORS policy SHALL load allowed origins exclusively from configuration (`Cors:AllowedOrigins`). The policy SHALL NOT include localhost or loopback origins unless explicitly listed in the configuration for that environment.

#### Scenario: Production deployment with configured origins
- **WHEN** the application runs with `Cors:AllowedOrigins` set to `["https://techdaily.duckdns.org"]`
- **THEN** CORS preflight and actual requests from `http://localhost:3000` are rejected

#### Scenario: Development with localhost origins
- **WHEN** the application runs with `Cors:AllowedOrigins` including localhost entries
- **THEN** requests from those localhost origins are permitted

### Requirement: Google Identity Services Client Configuration & Fallback
The web frontend application SHALL resolve the Google Client ID from runtime configuration using flexible environment variable resolution, supporting either `NUXT_PUBLIC_GOOGLE_CLIENT_ID` or `GOOGLE_CLIENT_ID`.

The system SHALL guarantee that:
1. When either `NUXT_PUBLIC_GOOGLE_CLIENT_ID` or `GOOGLE_CLIENT_ID` is set in the hosting environment (including local development runner `.env`), the frontend initializes Google OAuth2 token client (`google.accounts.oauth2.initTokenClient`) with the resolved Client ID and `openid email profile` scopes.
2. In local development environments executed via `run-dev.sh`, environment variables from `.env` are automatically propagated to the frontend development server process.
3. The Google Sign-In action SHALL render as a custom-styled button adhering to the Dev-Learning Studio design system (`bg-slate-100 dark:bg-[#202024]`, centered Google SVG icon, localized label) without iframe overlays, clipping containers, or white icon-box rendering anomalies.
4. Clicking the Google Sign-In button SHALL trigger the OAuth2 account selection popup via `tokenClient.requestAccessToken({ prompt: 'select_account' })`.
5. The backend endpoint `POST /api/v1/auth/google` SHALL accept both Google OAuth2 Access Tokens (`AccessToken`) and standard JWT ID Tokens (`IdToken`), validating Access Tokens against Google's `userinfo` endpoint and ID Tokens against Google's token signature verifier, returning an authenticated TechDaily session upon verification.
6. If neither variable is configured (empty string), the application SHALL NOT initialize Google OAuth2 services with an empty Client ID, preventing `400: invalid_request (Missing required parameter: client_id)` authorization errors.

#### Scenario: Local development environment with GOOGLE_CLIENT_ID defined in .env
- **WHEN** a developer starts the development stack with `run-dev.sh` and root `.env` defines `GOOGLE_CLIENT_ID`
- **THEN** the Nuxt frontend runtime configuration resolves `googleClientId` to the value of `GOOGLE_CLIENT_ID`
- **AND** the Google Sign-In button initializes with the configured Client ID without `client_id` missing parameter errors.

#### Scenario: Production or CI deployment with NUXT_PUBLIC_GOOGLE_CLIENT_ID defined
- **WHEN** the application runs in a container or environment where `NUXT_PUBLIC_GOOGLE_CLIENT_ID` is defined
- **THEN** the Nuxt frontend runtime configuration resolves `googleClientId` to the value of `NUXT_PUBLIC_GOOGLE_CLIENT_ID`.

#### Scenario: Environment without Google OAuth credentials configured
- **WHEN** neither `NUXT_PUBLIC_GOOGLE_CLIENT_ID` nor `GOOGLE_CLIENT_ID` is defined
- **THEN** the frontend recognizes the missing Client ID, avoids passing an empty string to Google OAuth2 initialization, and does not render a broken Google Sign-In authorization flow.

#### Scenario: User clicks custom Google Sign-In button
- **WHEN** an unauthenticated visitor clicks the custom-styled "Sign in with Google" button on `/login`
- **THEN** the system triggers Google's OAuth2 account selection popup directly
- **AND** zero iframe visual clipping or anti-clickjacking event blockage occurs.

#### Scenario: Backend authenticates OAuth2 Access Token
- **WHEN** the frontend submits an OAuth2 access token (`ya29...`) to `POST /api/v1/auth/google`
- **THEN** the server retrieves user profile information (`email`, `name`, `picture`, `sub`) from Google's userinfo endpoint
- **AND** creates or updates the user account and returns an authenticated session with JWT and refresh token cookies.

#### Scenario: Backend authenticates JWT ID Token
- **WHEN** a client submits a standard JWT ID token to `POST /api/v1/auth/google`
- **THEN** the server validates the signature and audience against Google's token validator and returns an authenticated session.

### Requirement: Responsive Viewport-Bounded Authentication Card
The authentication surface at `/login` SHALL render a minimalist, single-column, viewport-bounded authentication card adhering to the DeepPace design system semantic tokens across both Dark and Light themes:

1. **Card Geometry & Centering**:
   - The authentication card SHALL be centered horizontally and vertically within the viewport (`min-h-dvh flex flex-col items-center justify-center px-4 py-16`).
   - The card width SHALL be constrained to `w-full max-w-[420px]` using semantic surface tokens (`bg-white dark:bg-canvas-subtle border border-slate-200 dark:border-white/[0.08] rounded-2xl shadow-xl`) with no hardcoded dark-only hex palette overrides.
   - The card header SHALL display the `AppLogo` icon mark only (without adjacent wordmark text) centered above the localized heading and concise subtitle.
2. **Mode Transitions Without Tabs**:
   - Switching between `login`, `register`, and `forgot-password` SHALL occur via inline/bottom links with zero horizontal overflow or layout blowout.
   - In `login` mode, a concise `"Remember me"` checkbox (checked by default) SHALL remain visible above the primary submit button.
3. **Responsive Input Groups & Touch Targets**:
   - Form inputs (Email, Password, Name, Confirm Password, OTP) and primary action buttons SHALL enforce minimum 44px touch heights (`h-11` / `min-h-[44px]`), body/input sizing of at least `text-sm` on mobile and `text-base` on desktop, and clear focus rings (`focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20`).
4. **Consistent Password Visibility Toggle Focus Styling**:
   - Password and Confirm Password visibility toggle buttons SHALL maintain consistent vertically centered positioning (`top-1/2 -translate-y-1/2 right-3`).
   - When navigated via keyboard (Tab), the focus indicator on password visibility toggle buttons SHALL render as a bounded, compact focus ring (`rounded-md focus-visible:ring-2 focus-visible:ring-brand-500`) that does not stretch across the container height or clip outside the input's rounded container.

#### Scenario: User visits login page on desktop
- **WHEN** user navigates to `/login` on desktop (`1280×800` or `1920×1080`)
- **THEN** the single authentication card (`max-w-[420px]`) is vertically and horizontally centered on the clean semantic canvas
- **AND** all controls fit comfortably within the viewport without requiring scrolling.

#### Scenario: User switches between login and registration modes
- **WHEN** user clicks the `"Sign up"` or `"Sign in"` link at the bottom of `/login`
- **THEN** the form inputs transition smoothly between login and registration fields without horizontal overflow or layout blowout
- **AND** existing valid email input is preserved across modes.

#### Scenario: User visits login page in Light or Dark mode
- **WHEN** user toggles between Light and Dark theme on `/login`
- **THEN** the canvas, card surface, borders, inputs, divider, and floating preference controls adapt cleanly via semantic tokens with high contrast.

#### Scenario: User tabs through password field to visibility toggle
- **WHEN** user focuses the password input on `/login` and presses the Tab key to navigate to the visibility toggle button
- **THEN** the password visibility toggle button displays a clean, compact focus ring centered within the input field
- **AND** the focus ring does not stretch vertically to the top and bottom borders of the input container
- **AND** the focus ring does not produce sharp rectangular corner clipping outside the input container's rounded border.

#### Scenario: User toggles password visibility via keyboard
- **WHEN** the password visibility toggle button is focused via keyboard navigation and the user presses Enter or Space
- **THEN** the password input switches between masked (`password`) and plaintext (`text`) modes
- **AND** the `:aria-label` updates dynamically to reflect the current state (`Show password` or `Hide password`).

### Requirement: Minimalist Authentication Surface and Shell Isolation
The platform SHALL isolate guest auth routes (`/login`, `/register`, `/forgot-password`, `/reset-password`) from `<AppHeader>`, `<AppSidebar>`, `<AppCommandPalette>`, and `<main>`, keeping `<AppToastContainer />` mounted, `<NuxtPage />` keyed on `route.fullPath` without transitions, and rendering `/login` on a semantic canvas with floating top-right locale/theme controls.

#### Scenario: Unauthenticated redirect to login completely replaces previous page view
- **GIVEN** the user is viewing a protected route when session expiration occurs
- **WHEN** the client initiates navigation to `/login?redirect=/`
- **THEN** the outgoing page component, `<AppHeader>`, `<AppSidebar>`, and `<main>` are unmounted from the DOM
- **AND** the minimalist centered login surface mounts as the sole root view with floating EN/VI and theme controls in the top-right corner.

#### Scenario: Client redirect to login cleanly unmounts application shell DOM
- **WHEN** a user or client middleware navigates from a protected route to `/login`
- **THEN** `isAuthPage` transitions to `true` and the entire application shell branch is unmounted from the DOM.

#### Scenario: Strict single-language display without bilingual slash text
- **WHEN** user views `/login` with active locale set to Vietnamese (`vi`) or English (`en`)
- **THEN** all labels, placeholders, links, and buttons render exclusively in the active locale via `@nuxtjs/i18n` with no bilingual slash concatenation.

#### Scenario: Mobile viewport responsiveness
- **WHEN** the user views `/login` on a mobile screen (`390×844`)
- **THEN** the card spans full available width with clean horizontal padding (`px-4`), all inputs and buttons enforce at least 44px touch height, and zero horizontal overflow occurs.

### Requirement: Minimalist Link-Based Auth Mode Navigation
The `/login` surface SHALL switch between `login`, `register`, and `forgot-password` modes without a tab bar or segmented mode switcher. The default view SHALL present Sign In directly, exposing `"Forgot password?"` beside the password label and mode-switch links (`"Sign up"` / `"Sign in"`) at the bottom of the card while preserving entered email values across transitions.

#### Scenario: User switches from sign-in to register via bottom link
- **WHEN** an unauthenticated visitor clicks the `"Sign up"` link at the bottom of the card
- **THEN** the form switches to registration mode displaying Full Name, Email, Password, and Confirm Password inputs
- **AND** any email address already entered is preserved.

#### Scenario: User opens password reset from login form
- **WHEN** an unauthenticated visitor clicks `"Forgot password?"` beside the Password label
- **THEN** the form switches to forgot-password mode displaying the email input and a `"Back to sign in"` action
- **AND** no segmented tab bar is rendered.

### Requirement: Functional-Only Iconography and Natural Input Typography
The `/login` card SHALL render only functional icons (Google brand mark, password visibility toggle, error alert indicator, and back-navigation arrow). Decorative leading icons inside text inputs, submit-button icons, keyboard return badges (`↵ RETURN`), and security attestation badges SHALL be omitted. Labels and standard inputs SHALL use sans-serif typography, reserving monospace strictly for the 6-digit OTP input.

#### Scenario: Visitor inspects login form controls
- **WHEN** a visitor loads `/login` in either English or Vietnamese
- **THEN** Email and Password inputs contain no leading decorative icons and render in sans-serif typography
- **AND** the primary submit button displays concise text only without an arrow icon or `↵ RETURN` badge
- **AND** the password visibility toggle renders as a centered compact button with a bounded keyboard focus ring.

#### Scenario: Visitor enters a 6-digit OTP code
- **WHEN** the user enters the OTP verification sub-step for registration or password reset
- **THEN** a single centered 6-digit numeric input renders in monospace with `inputmode="numeric"` and `autocomplete="one-time-code"`.

### Requirement: Accurate Copy and Plain-Text Legal Notice
All `/login` UI copy in `en` and `vi` SHALL match the implemented authentication capabilities: Google OAuth and 6-digit email OTP codes valid for 10 minutes. References to GitHub OAuth, FIDO2 hardware keys, 15-minute Magic Links, or developer-only credential labels SHALL be removed. The Terms & Privacy Policy line beneath the card SHALL render as balanced plain text without dead `href="#"` links until real legal pages exist.

#### Scenario: Visitor opens forgot-password mode
- **WHEN** a visitor views the forgot-password form in English or Vietnamese
- **THEN** the copy accurately states that a 6-digit reset code valid for 10 minutes will be sent if the email is registered
- **AND** no GitHub OAuth, FIDO2, or Magic Link advisory box is displayed.

#### Scenario: Visitor reads legal notice beneath the card
- **WHEN** a visitor views `/login` on Desktop or Mobile
- **THEN** a single concise plain-text Terms & Privacy Policy notice appears beneath the card with no clickable `href="#"` placeholders.

### Requirement: Glitch-Free Full-Width Google Authentication Trigger
The 1-click Google OAuth button SHALL render as an integrated, full-width element above the `"Or"` divider in both `login` and `register` modes whenever `googleClientId` is configured, eliminating iframe visual artifacts and logo bounding-box overflow.

1. **Visibility & Hover Stability**:
   - The Google Sign-In button SHALL span 100% width of the card's inner content area (`w-full h-11`) with clean SVG geometry and smooth hover transitions.
   - When `config.public.googleClientId` is empty or unconfigured, the Google Sign-In button and its `"Or"` divider SHALL NOT render.
   - The button SHALL display localized copy (`"Tiếp tục với Google"` in VI, `"Continue with Google"` in EN).
2. **Authentication Flow Continuity**:
   - Clicking the Google button SHALL trigger the Google OAuth2 token client account selection popup (`select_account`) or fallback One Tap prompt and submit credentials to `/api/v1/auth/google`.

#### Scenario: User hovers over Google Sign-In button
- **WHEN** user hovers over the Google Sign-In button
- **THEN** the background transitions smoothly to a hover shade
- **AND** the Google logo remains cleanly bounded with zero white box clipping or corner overflow.

#### Scenario: User views Google button in both login and register modes
- **WHEN** `googleClientId` is configured and the user views `/login` in either `login` or `register` mode
- **THEN** the full-width Google Sign-In button appears above the `"Or"` divider with clean SVG boundaries.

#### Scenario: Google button is hidden when Client ID is unconfigured
- **WHEN** `googleClientId` is empty or unset
- **THEN** neither the Google Sign-In button nor the `"Or"` divider renders on `/login`.

#### Scenario: User clicks Google Sign-In button
- **WHEN** an unauthenticated visitor clicks the Google Sign-In button on `/login`
- **THEN** the system triggers Google's OAuth2 account selection popup directly without iframe clipping.

---

### Requirement: Distraction-Free Canvas Footer
The Studio Auth canvas SHALL maintain a clean layout without redundant bottom telemetry or compliance clutter, keeping the focus entirely on developer authentication and spaced learning preview.

#### Scenario: Visitor views canvas bottom
- **WHEN** user views `/login`
- **THEN** the view is clean and distraction-free without bottom telemetry bars or status spam.

---

### Requirement: Remember-Me Session Persistence
The `/login` "Remember session" checkbox SHALL control whether the authenticated session survives a browser restart, end-to-end across the client and server. The email/password login and registration requests SHALL carry a `rememberMe` boolean; when the field is omitted, the server SHALL treat it as `true` to preserve backward compatibility.

1. **Persistent session (checkbox checked, the default)**:
   - The frontend SHALL persist the access token and user in a 30-day `deeppace_token` / `deeppace_user` cookie and in `localStorage`.
   - The backend SHALL issue the `refreshToken` cookie as a persistent cookie with a 30-day `Expires`/`Max-Age` (see `refresh-tokens`).
   - The session SHALL remain valid after the browser is fully closed and reopened, subject to token expiry.

2. **Session-scoped session (checkbox unchecked)**:
   - The frontend SHALL persist the access token and user in a browser **session cookie** (no `Expires`/`Max-Age`) and in `sessionStorage`, and SHALL NOT write them to `localStorage` or a persistent cookie.
   - The backend SHALL issue the `refreshToken` cookie as a browser **session cookie** (no `Expires`/`Max-Age`).
   - The session SHALL be discarded when the browser is fully closed; a reopened browser SHALL present no credentials and land on the unauthenticated state.

3. **Session clearing**: Logout and 401 session purge SHALL clear the credentials from both `localStorage` and `sessionStorage` and from the token/user cookies, regardless of the persistence mode that created them.

4. **Google OAuth**: The "Remember session" checkbox is presented only in `login` mode and not for the Google button; Google OAuth login SHALL issue a persistent session.

The refresh token's server-side absolute expiry SHALL remain 30 days in both modes; only the browser cookie persistence differs (see `refresh-tokens`).

#### Scenario: Login with Remember session checked persists across restart
- **WHEN** a user signs in via email/password with the "Remember session" checkbox checked
- **THEN** the login request body includes `"rememberMe": true`
   - **AND** the client stores `deeppace_token` / `deeppace_user` in a 30-day cookie and `localStorage`
- **AND** after fully closing and reopening the browser, `authStore.init()` restores the session and `isLoggedIn` evaluates to `true` (subject to token expiry).

#### Scenario: Login with Remember session unchecked ends on browser close
- **WHEN** a user signs in via email/password with the "Remember session" checkbox unchecked
- **THEN** the login request body includes `"rememberMe": false`
- **AND** the client stores the access token and user in a session cookie and `sessionStorage`, writing neither to `localStorage` nor to a persistent cookie
- **AND** after the browser session ends, no credentials remain and the client presents the unauthenticated state.

#### Scenario: Login request omits rememberMe
- **WHEN** a client submits `POST /api/v1/auth/login` or `/register` without a `rememberMe` field
- **THEN** the server treats the request as `rememberMe: true` and issues a persistent refresh token cookie.

#### Scenario: Google OAuth login is persistent regardless of the checkbox
- **WHEN** a user authenticates via the Google button on `/login`
- **THEN** the server issues a persistent refresh token cookie and the client persists the session for 30 days.

---

### Requirement: Standard Access Token Expiration & Clock Skew Tolerance
The system SHALL issue short-lived JWT access tokens with a lifespan of 60 minutes (`Jwt:ExpiryMinutes = 60`), bounding the window of credential exposure. The backend JWT validation middleware SHALL enforce `ClockSkew = TimeSpan.FromMinutes(1)` to absorb minor client-server clock drift and eliminate boundary-second authentication rejections during token rotation.

#### Scenario: User receives standard short-lived access token on login
- **WHEN** user authenticates via `POST /api/v1/auth/login`
- **THEN** the issued JWT access token has an expiration claim (`exp`) set to 60 minutes into the future
- **AND** the token validation middleware accepts requests within a 1-minute clock skew window of expiration.

#### Scenario: Client session persists across page reloads and HMR
- **WHEN** an authenticated user with a persistent session experiences a page reload or hot module replacement (HMR) update
- **THEN** the client preserves stored access token and user metadata
- **AND** maintains `isLoggedIn = true` without forcing an unprompted logout or redirection to `/login`.

---

### Requirement: DeepPace Client Session Persistence & Token Storage Migration
The web frontend and authentication service SHALL standardize session credentials on `deeppace_*` keys through the versioned `client-storage` migration contract:

1. **Cookie & LocalStorage Identifiers**:
   - The primary access token SHALL use `deeppace_token` and the active profile SHALL use `deeppace_user` in cookies and the appropriate local/session storage according to the session's persistence mode.
   - Secondary reader and roadmap preferences SHALL use registered `deeppace_*` identifiers.
2. **Transparent Session Migration**:
   - Known legacy credentials SHALL be imported only through the centralized migration boundary before canonical session consumers initialize.
   - Existing canonical credentials SHALL take precedence; token/profile identity and known persistence mode SHALL remain consistent.
   - Successful transfer SHALL remove known legacy entries. Completed identity migration and logout SHALL prevent subsequent legacy fallback or session resurrection.
   - Invalid or expired legacy credentials SHALL use existing refresh/login recovery without weakening backend JWT or permission checks.
3. **JWT Configuration Invariants**:
   - The default JWT Issuer SHALL be `"DeepPace"`, and the default JWT Audience SHALL be `"DeepPaceUsers"`.

#### Scenario: Existing user loads application with legacy credentials
- **GIVEN** a browser holding recognized legacy credentials and no canonical `deeppace_token`
- **WHEN** client startup initializes through the migration coordinator
- **THEN** valid legacy credentials transfer to `deeppace_token` and `deeppace_user`
- **AND** superseded legacy entries are removed without forcing an unprompted logout
- **AND** `authStore.isLoggedIn` evaluates to `true`.

#### Scenario: New user signs in and receives DeepPace credentials
- **WHEN** a user logs in via `POST /api/v1/auth/login`
- **THEN** the client stores the access token into `deeppace_token`
- **AND** the token payload reflects Issuer `"DeepPace"`.

#### Scenario: Session-only legacy credentials preserve mode
- **WHEN** recognized legacy credentials exist only in session storage
- **THEN** canonical migration writes no persistent access token or profile.

---

### Requirement: Server-enforced catalog administrator permission
Every catalog management operation SHALL require a valid authenticated identity and server-verified catalog administrator permission. Anonymous requests SHALL receive 401; authenticated non-administrators SHALL receive 403 when administrative authority is initialized and available. Authenticated administrative access with pending initialization or unavailable authority SHALL instead receive 503 before grant denial. Client state and client-supplied role fields SHALL NOT grant permission.

#### Scenario: Direct unauthorized management request
- **GIVEN** administrative authority is initialized and available
- **WHEN** a regular user calls draft creation, upload, preview, preparation, publication, hiding or editing endpoints directly
- **THEN** the server returns 403 without changing data or starting ingestion or AI jobs.

#### Scenario: Anonymous management request
- **WHEN** a caller without a valid JWT accesses an administrator endpoint
- **THEN** the server returns 401.

---

### Requirement: Operator-controlled administrator designation
Administrative authority SHALL come from current database role membership and supported role grants for an Active, non-deleted account. The trusted operator SHALL initialize the first protected administrators explicitly; thereafter authorized role assignment SHALL control membership. Runtime configuration, registration, OAuth, profile fields and token refresh SHALL NOT grant or restore administrative authority.

#### Scenario: No configured administrator
- **GIVEN** database authority has not been initialized and no eligible initial administrator has been selected
- **WHEN** initialization is attempted without a valid administrator designation
- **THEN** initialization fails and privileged administration remains unavailable
- **AND** normal Learner registration, sign-in and published discovery remain usable without an administrator bypass.

#### Scenario: Administrator removal
- **WHEN** an authorized role change removes a user's administrative grants and commits
- **THEN** old access and refresh sessions fail authentication with 401
- **AND** after fresh sign-in, management requests without the required grant return 403 even if a legacy deployment allowlist still names the user.

#### Scenario: Spoofed administrator field
- **WHEN** a regular user supplies administrator fields during registration or profile editing or alters browser storage
- **THEN** the user gains no management permission.

#### Scenario: Designated account is suspended
- **WHEN** an account holding the protected Admin role is Suspended
- **THEN** it receives no administrator capabilities or authenticated access until reactivated and signed in again
- **AND** reactivation preserves its current database membership rather than consulting deployment configuration.
---

### Requirement: Administrator capability discovery and route protection
The server SHALL expose effective dashboard, catalog, account, audit, document-operations and role-assignment capabilities from current database authority. Role assignment SHALL require both ManageAccounts and ManageRoles. Every protected admin route SHALL verify its destination capability before rendering or fetching data. Denied visitors SHALL reach admin login with a validated local return path; transient verification failure SHALL preserve credentials behind a neutral retry state.

#### Scenario: Administrator opens management page
- **WHEN** an administrator whose current role grants ManageCatalog opens `/admin/catalog`
- **THEN** the server confirms that permission and the catalog workspace loads inside the administrator shell.

#### Scenario: Client capability becomes stale
- **WHEN** an administrator's access is revoked while their page is open
- **THEN** terminal authentication rejection or definitive permission denial clears privileged data, aborts pending requests, stops polling and redirects once to `/admin/login`
- **AND** cached capabilities cannot authorize another request.

#### Scenario: Non-administrator opens management page
- **WHEN** an authenticated account without the destination permission visits a protected administrator route
- **THEN** the browser redirects to `/admin/login` without protected SSR markup or draft requests
- **AND** a permission denial alone preserves the learner session.

#### Scenario: New administration destinations
- **WHEN** a user opens `/admin/users` or `/admin/audit`
- **THEN** ManageAccounts or ReadAudit is verified independently of navigation visibility and catalog authority
- **AND** browser flags or a direct URL cannot substitute for the required grant.

#### Scenario: Legacy catalog capability consumer
- **WHEN** an existing client requests the catalog-management capability through its current endpoint
- **THEN** the existing response contract remains available with its original permission meaning, resolved from database grants.

#### Scenario: Capability discovery is effective and private
- **WHEN** an authenticated client requests `/api/v1/admin/capabilities`
- **THEN** it receives explicit booleans including `canViewAdminDashboard` and `canManageRoles`, with existing four flags preserved
- **AND** `canManageRoles` is true only when both role-management and account-management grants are present
- **AND** the response and all rejections are no-store; unavailable authority returns 503 rather than a fabricated all-false success.
---

### Requirement: Server-enforced account and audit administration permission
Account administration SHALL require a valid authenticated identity and server-verified account-management permission. Reading administrative history SHALL require server-verified audit-read permission. Anonymous requests SHALL receive 401; authenticated callers without the required permission SHALL receive 403 when administrative authority is initialized and available. Pending initialization or unavailable authority SHALL instead return 503 before authenticated grant denial. Client role fields or cached capabilities SHALL NOT grant access.

#### Scenario: Learner calls account or audit APIs directly
- **GIVEN** administrative authority is initialized and available
- **WHEN** an authenticated learner requests account details, submits suspension or reads audit events without the required permission
- **THEN** the server returns 403 without disclosing administrative data or changing state.

#### Scenario: Guest calls account or audit APIs
- **WHEN** a caller without valid authentication requests account administration or audit history
- **THEN** the server returns 401.

---

### Requirement: Active account authentication admission
Only an existing Active, non-deleted account SHALL establish or renew an authenticated session or use protected APIs. Suspended accounts SHALL be blocked across password and Google sign-in, refresh and access-token authentication. Reactivation SHALL require fresh sign-in; password recovery or OAuth linkage SHALL NOT clear suspension.

#### Scenario: Suspended account signs in with password
- **WHEN** correct password credentials belong to a Suspended account
- **THEN** sign-in returns 403 with localized code `AUTH_ACCOUNT_SUSPENDED` without issuing access or refresh tokens.

#### Scenario: Suspended account signs in with Google
- **WHEN** a valid Google identity maps to a Suspended account
- **THEN** sign-in returns 403 with `AUTH_ACCOUNT_SUSPENDED` without recreating the account or issuing a session.

#### Scenario: Suspended account presents existing credentials
- **WHEN** a Suspended account presents a previously valid access token or refresh cookie
- **THEN** the request returns 401 without protected data or replacement credentials.

#### Scenario: Password recovery while suspended
- **WHEN** a Suspended account completes the existing password recovery flow
- **THEN** the recovery flow does not reactivate the account or grant authenticated access.

---

### Requirement: Server-verifiable session revocation
Protected API authentication SHALL verify access tokens against current server account/session state in addition to signature, issuer, audience and expiry. Suspension, administrator all-device sign-out and actual role changes SHALL invalidate previous access tokens and all refresh families after commit. Normal per-device logout SHALL retain its existing isolation. A rejected or unchanged-role command SHALL NOT invalidate sessions. Privileged command admission SHALL use the session version verified from the presented credentials, not an assumed initial version or a substituted current account version; a valid version greater than 1 SHALL remain usable with the required grants.

#### Scenario: Access token has not expired
- **WHEN** an account presents an unexpired, correctly signed access token issued before a committed all-device sign-out
- **THEN** authentication returns 401 without allowing a learner or administrator operation.

#### Scenario: Refresh races with revocation
- **WHEN** session issuance or refresh overlaps suspension, all-device sign-out or role assignment
- **THEN** no credentials based on pre-revocation state authorize requests after revocation commits
- **AND** refresh grace-window handling cannot revive the revoked authority.

#### Scenario: Ordinary device logout
- **WHEN** a user revokes one refresh-token family through normal logout
- **THEN** other devices' valid sessions remain usable according to existing per-family behavior.

#### Scenario: Browser receives terminal authentication rejection
- **WHEN** an old access token returns 401 and refresh is definitively rejected
- **THEN** session and privileged state are cleared and the browser redirects once to the login for its current area
- **AND** late administrative responses cannot restore account or audit data.

#### Scenario: Role change ends every old session
- **WHEN** another administrator commits a promotion or demotion
- **THEN** all pre-change access tokens and refresh families fail on subsequent learner and admin requests
- **AND** fresh sign-in returns the current role and capabilities without restoring previous sessions.

#### Scenario: Initialized administrator uses a noninitial session version
- **GIVEN** initialization or a later access-control transition has advanced an Active administrator's session version beyond 1
- **AND** the administrator signs in freshly with the permissions and eligible target required for each action
- **WHEN** the administrator publishes a catalog document, retries document ingestion or replaces a catalog PDF source
- **THEN** publication returns its existing successful 200 response and the recovery actions return their existing accepted 202 responses
- **AND** none is rejected merely because the verified presented session version is not 1.

#### Scenario: A stale command cannot adopt the account's newer version
- **WHEN** an already-admitted privileged command reaches final mutation admission after the actor's session version has advanced
- **THEN** it cannot commit protected changes or dispatch new work using the actor's newer database version
- **AND** a subsequent request with pre-change credentials fails authentication, while fresh sign-in is evaluated using its own presented version.

---

### Requirement: Session-version token deployment compatibility
An access token missing the required server-verifiable session version SHALL NOT authorize protected requests. An existing eligible refresh session SHALL be able to obtain a versioned replacement token while preserving its persistence mode. Missing, expired or revoked refresh sessions SHALL require sign-in rather than bypassing the new check.

#### Scenario: Existing browser can renew its token
- **WHEN** a browser holds an older access token without a session version and a valid unrevoked refresh cookie for an Active account
- **THEN** the protected request is rejected, transparent refresh obtains a versioned access token, and the request can be retried normally.

#### Scenario: Legacy token arrives through administrator SSR
- **WHEN** an administrator deep link arrives with an older access token and a refresh cookie that may renew the session
- **THEN** server rendering exposes only a neutral admission boundary until client refresh and capability verification complete
- **AND** no protected content is rendered while renewal remains uncertain.

#### Scenario: Revoked legacy session
- **WHEN** administrator sign-out revokes an account's legacy refresh families
- **THEN** neither its older access tokens nor refreshing those families restores access.

#### Scenario: Existing browser cannot renew its token
- **WHEN** a browser holds an older access token without an eligible refresh session
- **THEN** protected requests remain rejected and the normal sign-in flow is required.

---

### Requirement: Account authority availability handling
When current account, session or role-grant authority cannot be verified due to temporary service failure, protected access and session issuance SHALL fail closed with an unavailable response rather than invalid-credential or permission-denied feedback. Clients SHALL preserve stored credentials while presenting retry, without treating uncertainty as authorization.

#### Scenario: Account state store is temporarily unavailable
- **WHEN** authentication cannot read authoritative account/session state due to a database outage
- **THEN** the server returns 503 without protected data or replacement tokens
- **AND** the client preserves credentials and offers retry instead of a forced logout.

#### Scenario: Permission state store is temporarily unavailable
- **WHEN** authentication succeeds but current role grants cannot be read
- **THEN** privileged APIs and capability discovery return 503 without protected data or approved access
- **AND** the browser retains its session behind a retry boundary.
---

### Requirement: Server-verified document operations capability
The capability response SHALL retain canManageDocumentOperations alongside existing destination flags, resolved from current database grants. Document-operations APIs SHALL independently enforce ManageDocumentOperations and current account/session authority. Invalid authentication SHALL return 401; pending initialization or unavailable authority SHALL return 503 before authenticated insufficient-permission 403. Catalog mutation SHALL additionally require ManageCatalog; ownership SHALL remain independent.

#### Scenario: Capability discovery remains compatible
- **GIVEN** administrative authority is initialized and available
- **WHEN** an authenticated client reads `/api/v1/admin/capabilities`
- **THEN** the current document-operations flag appears alongside other destination flags
- **AND** `/api/v1/catalog/capabilities` retains its existing catalog-management response contract.

#### Scenario: Direct unauthorized operations call
- **GIVEN** administrative authority is initialized and available
- **WHEN** a caller without a valid session requests inventory, history or retry
- **THEN** the response is 401 without protected metadata
- **WHEN** an authenticated account lacks operations permission
- **THEN** the response is 403 without metadata or processing side effects.

#### Scenario: Catalog mutation needs catalog authority too
- **GIVEN** administrative authority is initialized and available
- **WHEN** an account has document-operations permission but lacks catalog-management permission
- **THEN** catalog source retry returns 403 without changing content or dispatching work
- **AND** metadata-only operations do not become a catalog-editing grant.

#### Scenario: Operator designation or account state changes
- **WHEN** the actor's database role loses permission, the actor is suspended or their session is revoked before retry admission commits
- **THEN** current server authority rejects the command despite cached capabilities or an earlier token
- **AND** no retry is accepted under stale authority; deployment designation is not a fallback.

#### Scenario: Spoofed fields or personal ownership
- **WHEN** a caller alters browser flags or supplies actor, role or owner fields to an operations command
- **THEN** those fields cannot grant permission or change the trusted actor/owner
- **WHEN** an administrator calls another user's owner-only source replacement endpoint
- **THEN** operations permission does not satisfy ownership.
---

### Requirement: Private operations admission and caching
Protected operations routes SHALL confirm their destination capability before fetching or rendering data on server or client. Operations, source-recovery and capability responses SHALL use `Cache-Control: no-store`. Definitive denial SHALL clear pending privileged work; transient authority failure SHALL return unavailable feedback without approving access or destroying valid credentials.

#### Scenario: Anonymous deep link or SSR renewal
- **WHEN** a guest opens `/admin/documents` or a session requires client-side renewal before admission
- **THEN** protected metadata is absent from SSR output and hydration until admission succeeds
- **AND** existing area-aware login/refresh behavior is retained.

#### Scenario: Authority temporarily unavailable
- **WHEN** capability or account authority cannot be verified
- **THEN** protected content remains behind the neutral retry state
- **AND** a valid learner/admin credential is not cleared merely because of that transient failure.

#### Scenario: Shared or browser cache
- **WHEN** an operations, capability or source-recovery response is returned, including rejection
- **THEN** it is marked no-store and cannot be reused as protected data or permission evidence for another session.
