# Design: Production Caching and Route-Scoped Assets

## Context
Baseline measurements taken on `https://deeppace.mersly.com` (running `docker-compose.1gb.yml` behind Cloudflare):
- `/_i18n/591f6bde/en/messages.json`: 76.8 KB uncompressed / 24.8 KB gzip, served with `Cache-Control: max-age=10`, `cf-cache-status: DYNAMIC`, and a per-request `Last-Modified` header.
- `/_nuxt/entry.w64AQftc.css`: 177.5 KB uncompressed / 28.1 KB gzip, already served with `Cache-Control: public, max-age=31536000, immutable` by Nitro.
- `https://accounts.google.com/gsi/client`: 287.7 KB uncompressed / 107.5 KB gzip, loaded globally via `app.head.script` in `frontend/nuxt.config.ts` across all routes even though it is only referenced in `frontend/app/pages/login.vue`.

## Decisions

### 1. Dual-Layer Immutable Cache Headers (`nuxt.config.ts` + `nginx/nginx.conf`)
- **Decision**: Set `Cache-Control: public, max-age=31536000, immutable` in both Nitro `routeRules['/_i18n/**']` and Nginx `location /_i18n/` (with `proxy_hide_header Cache-Control`). Repeat the same explicit header enforcement on `location /_nuxt/` and add `location = /favicon.svg` (`max-age=86400`).
- **Why**:
  - `@nuxtjs/i18n` emits build-hashed URLs (`/_i18n/<hash>/<locale>/messages.json`), making them safe for immutable 1-year caching.
  - Because `add_header` inside an Nginx `location` block suppresses inherited `server`-level `add_header` directives, every new `location` block explicitly repeats the five security headers (`Content-Security-Policy`, `X-Content-Type-Options`, `Referrer-Policy`, `Strict-Transport-Security`, `Permissions-Policy`).
  - Keeping `routeRules['/_i18n/**']` aligned in Nuxt ensures consistent behavior even outside Nginx.
- **Note on Cloudflare Edge Caching**: Cloudflare does not cache `.json` responses by default. Once this change is deployed, adding a Cloudflare Cache Rule matching URI Path starts with `/_i18n/` (Edge TTL: 1 year / respect origin header) will flip `cf-cache-status` from `DYNAMIC` to `HIT`. Browser caching improves immediately without any dashboard change.

### 2. Idempotent Dynamic Google GSI Loader on `/login`
- **Decision**: Remove `https://accounts.google.com/gsi/client` from global `app.head.script` in `frontend/nuxt.config.ts` and dynamically inject the script inside `frontend/app/pages/login.vue` only when:
  1. `config.public.googleClientId` is truthy, and
  2. `window.google?.accounts?.oauth2` and `window.google?.accounts?.id` are not already available.
- **Idempotency & Lifecycle**:
  - Look up `document.querySelector('script[src="https://accounts.google.com/gsi/client"]')` before creating a new `<script>` element so remounts never duplicate the tag.
  - Attach a `load` listener to invoke `initGoogleAuth()` and stop the fallback poll; detach the listener in `onBeforeUnmount`.
  - Retain the bounded `useIntervalFn` poll only while waiting for an already-present script whose `load` event may have fired before attachment.
  - Cleanly abort on unconfigured `googleClientId`, preserving the existing warning log and UI hiding contract.

## Risks / Trade-offs
- **Slightly later GSI script start on cold `/login` visit**: Because the script loads on client mount rather than HTML `<head>` parse, Google Sign-In readiness on a cold `/login` load starts after hydration (~50–200ms later). Email/password login is unaffected and actually faster, and all authenticated pages avoid 107.5 KB gzip + third-party DNS/TLS overhead.
- **Duplicate `add_header` blocks in `nginx/nginx.conf`**: Matches the existing pattern used in `location /read/` and `location /_nuxt/` to preserve strict security headers without relying on external snippet files that could complicate container volume mounts.
