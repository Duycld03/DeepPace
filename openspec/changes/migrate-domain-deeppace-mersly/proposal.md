# Proposal

## Why

DeepPace currently serves production traffic under `https://deeppace.duckdns.org` (with a 301 redirect from `https://techdaily.duckdns.org`). We have acquired a cleaner custom subdomain `deeppace.mersly.com` (already DNS-proxied through Cloudflare to the existing Google Cloud VPS) and want to promote `https://deeppace.mersly.com` to the primary canonical domain while preserving all existing `duckdns.org` links via permanent HTTP 301 redirects.

## What Changes

- Promote `https://deeppace.mersly.com` as the primary canonical production domain across Nginx reverse proxy, Let's Encrypt SAN SSL issuance, backend CORS defaults, Docker Compose configurations, SEO metadata, `sitemap.xml`, `robots.txt`, and documentation.
- Retain `deeppace.duckdns.org` and `techdaily.duckdns.org` as permanently redirected (`HTTP 301`) legacy hosts targeting `https://deeppace.mersly.com$request_uri` so existing links remain operational, and keep both legacy origins in backend CORS configuration during client migration.
- Configure Cloudflare proxy real-IP restoration (`set_real_ip_from` for Cloudflare IPv4/IPv6 ranges and `real_ip_header CF-Connecting-IP`) in `nginx/nginx.conf` so rate limiting and access logs evaluate actual client IPs rather than Cloudflare edge IPs.
- Expand the existing Let's Encrypt multi-domain SAN certificate (`/etc/letsencrypt/live/deeppace.duckdns.org/`) via `scripts/issue-ssl-deeppace.sh` to include `deeppace.mersly.com`, `deeppace.duckdns.org`, and `techdaily.duckdns.org`, preserving zero-downtime certificate path compatibility during CI/CD rollouts and supporting Cloudflare `Full (Strict)` SSL.

## Capabilities

### New Capabilities

_(none)_

### Modified Capabilities

- `core-platform`: Update canonical production domain to `deeppace.mersly.com`, keep `deeppace.duckdns.org` and `techdaily.duckdns.org` permanently redirected (301) and allowed in CORS, expand Let's Encrypt SAN SSL issuance (`--cert-name deeppace.duckdns.org --expand`), and add Cloudflare real-IP restoration in Nginx.
- `seo-and-crawlers`: Update canonical URLs, Open Graph/Twitter metadata, Schema.org JSON-LD `url`, `sitemap.xml`, and `robots.txt` references from `https://deeppace.duckdns.org` to `https://deeppace.mersly.com`.

## Impact

- **Reverse Proxy & SSL**: `nginx/nginx.conf`, `scripts/issue-ssl-deeppace.sh`
- **Container & Backend Config**: `docker-compose.1gb.yml`, `docker-compose.prod.yml`, `.env.example`, `backend/src/DeepPace.Api/Program.cs`
- **Frontend & SEO**: `frontend/nuxt.config.ts`, `frontend/public/sitemap.xml`, `frontend/public/robots.txt`
- **Documentation & Specs**: `README.md`, `openspec/specs/core-platform/spec.md`, `openspec/specs/seo-and-crawlers/spec.md`
- **External Manual Operations (Post-Deploy)**: Certbot SAN expansion on VPS, Cloudflare SSL mode verification (`Full (Strict)`), Google Cloud Console OAuth origin update (`https://deeppace.mersly.com`).
