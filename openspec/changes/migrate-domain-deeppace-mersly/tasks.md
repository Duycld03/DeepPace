# Tasks

## 1. Infrastructure & Reverse Proxy (Nginx, SSL, Docker Compose)

- [x] 1.1 Update `nginx/nginx.conf` to serve `deeppace.mersly.com` as the primary HTTPS server block, redirect HTTP and legacy HTTPS (`deeppace.duckdns.org`, `techdaily.duckdns.org`) via `301` to `https://deeppace.mersly.com$request_uri`, keep `/etc/letsencrypt/live/deeppace.duckdns.org/` cert paths, and add Cloudflare `set_real_ip_from` + `real_ip_header CF-Connecting-IP`; verify syntax with `nginx -t` (or Docker `nginx:alpine` config test)
- [x] 1.2 Update `scripts/issue-ssl-deeppace.sh` to expand `--cert-name deeppace.duckdns.org` with `--expand` covering `deeppace.mersly.com`, `deeppace.duckdns.org`, and `techdaily.duckdns.org`; verify shell syntax with `bash -n scripts/issue-ssl-deeppace.sh`
- [x] 1.3 Update `docker-compose.1gb.yml`, `docker-compose.prod.yml`, and `.env.example` so `Cors__AllowedOrigins` defaults to `https://deeppace.mersly.com` while keeping `https://deeppace.duckdns.org` and `https://techdaily.duckdns.org`; verify compose YAML parses cleanly via `docker compose -f docker-compose.1gb.yml config -q` and `docker compose -f docker-compose.prod.yml config -q`

## 2. Backend (Api)

- [x] 2.1 Update fallback CORS origins and `ForwardedHeadersOptions` (`KnownIPNetworks.Clear()`, `KnownProxies.Clear()` for Docker/Cloudflare proxy chain) in `backend/src/DeepPace.Api/Program.cs` to include `https://deeppace.mersly.com` and `https://deeppace.duckdns.org` alongside `https://techdaily.duckdns.org`; verify build and test suite pass via `dotnet test backend/DeepPace.sln`

## 3. Frontend & SEO

- [x] 3.1 Update `frontend/nuxt.config.ts` (`og:url`, `og:image`, `twitter:image`, `canonical`, Schema.org JSON-LD `url`), `frontend/public/sitemap.xml`, `frontend/public/robots.txt`, and `frontend/tests/config/seo-metadata.spec.ts` to use `https://deeppace.mersly.com`; verify `npm run lint`, `npm test`, and `npm run build` pass in `frontend/`

## 4. Documentation & OpenSpec Sync

- [x] 4.1 Update `README.md` (live production badge/link, `CORS_ALLOWED_ORIGINS`, Google Cloud Console OAuth origins) and sync delta specs into `openspec/specs/core-platform/spec.md` and `openspec/specs/seo-and-crawlers/spec.md`; verify `openspec validate migrate-domain-deeppace-mersly` passes

## Workflow follow-up

- Run `sudo ./scripts/issue-ssl-deeppace.sh` on the VPS after pushing `main`, confirm Cloudflare SSL mode is `Full (Strict)`, and register `https://deeppace.mersly.com` in Google Cloud Console OAuth & Google Search Console.
- Archive the change with `/openspec-archive-change` once production deployment and live checks succeed.
