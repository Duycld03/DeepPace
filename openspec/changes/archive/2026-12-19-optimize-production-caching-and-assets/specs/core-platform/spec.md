## ADDED Requirements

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

## MODIFIED Requirements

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
