# Tasks: Optimize Production Caching and Route-Scoped Assets

## 1. Frontend
- [x] 1.1 Add `routeRules['/_i18n/**']` with `Cache-Control: public, max-age=31536000, immutable` in `frontend/nuxt.config.ts`.
- [x] 1.2 Remove global `https://accounts.google.com/gsi/client` entry from `app.head.script` in `frontend/nuxt.config.ts`.
- [x] 1.3 Dynamically and idempotently load `https://accounts.google.com/gsi/client` on mount in `frontend/app/pages/login.vue` only when `googleClientId` is configured and `window.google.accounts` is absent, with `onBeforeUnmount` listener cleanup.
- [x] 1.4 Add unit tests in `frontend/tests/pages/login.spec.ts` covering dynamic injection when configured, skipping injection when unconfigured, script reuse across remounts, and initialization on script `load`.

## 2. Infrastructure (Nginx)
- [x] 2.1 Add `location /_i18n/` in `nginx/nginx.conf` with `proxy_hide_header Cache-Control`, `Cache-Control: public, max-age=31536000, immutable`, and all security headers preserved.
- [x] 2.2 Enforce `proxy_hide_header Cache-Control` and `Cache-Control: public, max-age=31536000, immutable` on `location /_nuxt/` in `nginx/nginx.conf`, preserving existing COEP/CORP and security headers.
- [x] 2.3 Add `location = /favicon.svg` in `nginx/nginx.conf` with `Cache-Control: public, max-age=86400` and all security headers preserved.

## 3. Verification
- [x] 3.1 Run `npm test`, `npm run lint`, and `npm run typecheck` (or `npm run build`) in `frontend/`.
- [x] 3.2 Validate `nginx/nginx.conf` syntax via `nginx -t` (Docker `nginx:alpine` with temporary self-signed cert files so local config parsing is verified).
- [x] 3.3 Run `openspec validate optimize-production-caching-and-assets --strict` (if CLI supports) and confirm `tasks.md` completion.
- [x] 3.4 Document follow-up manual Cloudflare Cache Rule for `/_i18n/*` in the final handoff response.
