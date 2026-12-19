# Change: Optimize Production Caching and Route-Scoped Assets

## Why
Live production profiling of `https://deeppace.mersly.com` (running the 1 GB RAM profile in `docker-compose.1gb.yml`) revealed two high-impact, zero-infrastructure-cost inefficiencies contributing to slow page loads and unnecessary origin requests:
1. Build-hashed i18n bundles (`/_i18n/<hash>/<locale>/messages.json`, 76.8 KB raw / 24.8 KB gzip) are currently served with `Cache-Control: max-age=10` and `cf-cache-status: DYNAMIC`, forcing browsers and edge proxies to repeatedly hit the constrained 1 GB origin VPS for immutable static localization payloads.
2. Google Identity Services (`https://accounts.google.com/gsi/client`, 287.7 KB uncompressed / 107.5 KB gzip) is injected globally in `app.head.script` across every route, even though it is only consumed on `/login` when `googleClientId` is configured.

Additionally, `nginx/nginx.conf` lacks an explicit `location /_i18n/` block and explicit `Cache-Control` enforcement on `/_nuxt/` and `/favicon.svg`.

## What Changes
- **Nuxt & Nitro Caching (`frontend/nuxt.config.ts`)**:
  - Add `routeRules['/_i18n/**']` returning `Cache-Control: public, max-age=31536000, immutable`.
  - Remove the global `https://accounts.google.com/gsi/client` entry from `app.head.script`.
- **Nginx Reverse Proxy Caching (`nginx/nginx.conf`)**:
  - Add `location /_i18n/` proxying to `frontend_upstream` with `proxy_hide_header Cache-Control`, explicit `Cache-Control: public, max-age=31536000, immutable`, and full security headers preserved.
  - Explicitly enforce `proxy_hide_header Cache-Control` and `Cache-Control: public, max-age=31536000, immutable` on `location /_nuxt/` while preserving existing COEP/CORP and security headers.
  - Add `location = /favicon.svg` with `Cache-Control: public, max-age=86400` and security headers preserved.
- **Route-Scoped Google Identity Services Loader (`frontend/app/pages/login.vue`)**:
  - Dynamically load `https://accounts.google.com/gsi/client` on mount exclusively on `/login` when `config.public.googleClientId` is non-empty and `window.google.accounts` is not yet initialized.
  - Guard against duplicate `<script>` tags if `/login` is remounted, remove listeners cleanly on unmount, and avoid injecting the script when `googleClientId` is empty or on any non-login route.
- **Tests (`frontend/tests/pages/login.spec.ts`)**:
  - Add unit tests verifying dynamic script injection on `/login` (configured client ID, unconfigured client ID, idempotency on remount, and initialization on script `load`).

## Out of Scope
- Changing VPS region/instance tier or `docker-compose.1gb.yml` memory limits.
- Converting authenticated routes to `ssr: false` (requires separate hydration/middleware audit against `SessionAdmissionBoundary` and `AdminAuthorizationBoundary`).
- Modifying backend API behavior, database queries, or Gemini model configuration.
- Configuring Cloudflare Dashboard Cache Rules for `.json` (documented as a follow-up manual ops step).

## Impact
- Affected specs: `core-platform` (asset caching and Google OAuth client loading behavior).
- Affected code: `frontend/nuxt.config.ts`, `frontend/app/pages/login.vue`, `frontend/tests/pages/login.spec.ts`, `nginx/nginx.conf`.
- Zero breaking changes to authentication, COEP/CORP isolation on `/read/**`, or SEO metadata.
