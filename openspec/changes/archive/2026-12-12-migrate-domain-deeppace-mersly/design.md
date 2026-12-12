# Design

## Context

`deeppace.mersly.com` is already DNS-configured via Cloudflare Proxy (`104.21.20.249`, `172.67.195.45`, `2606:4700:3031::ac43:c32d`) pointing to the existing Google Cloud VPS (`34.171.8.99`). Meanwhile, `deeppace.duckdns.org` and `techdaily.duckdns.org` resolve directly to `34.171.8.99`. Live probing confirms Cloudflare passes `http://deeppace.mersly.com/.well-known/acme-challenge/*` straight to Nginx port 80 without forcing an HTTPS redirect, allowing standard Certbot HTTP-01 webroot issuance.

See `proposal.md` for motivation and `specs/` for behavioral requirements.

## Goals / Non-Goals

**Goals:**
- Serve `https://deeppace.mersly.com` as the canonical DeepPace production origin across Nginx, backend CORS, Nuxt SEO metadata, and static crawler assets.
- Keep all legacy `deeppace.duckdns.org` and `techdaily.duckdns.org` links functional via TLS-terminated HTTP 301 permanent redirects preserving `$request_uri`.
- Ensure zero-downtime CI/CD rollouts even if GitHub Actions deploys updated `nginx.conf` before Certbot is re-run on the VPS.
- Restore real client IP addresses from Cloudflare `CF-Connecting-IP` headers so Nginx rate limiting and access logs remain accurate.

**Non-Goals:**
- Replacing Cloudflare Proxy with Cloudflare Tunnel (`cloudflared`) or migrating hosting away from the existing VPS.
- Chunked/resumable multipart upload refactoring for >100 MB PDFs behind Cloudflare Free proxy.
- Automated remote execution of Google Cloud Console OAuth or Cloudflare dashboard settings (provided as an explicit post-deploy runbook).

## Decisions

### 1. Expand Existing Certificate Lineage (`/etc/letsencrypt/live/deeppace.duckdns.org/`)
- **Choice:** Keep `ssl_certificate` and `ssl_certificate_key` paths under `/etc/letsencrypt/live/deeppace.duckdns.org/` in `nginx/nginx.conf`, and update `scripts/issue-ssl-deeppace.sh` to issue with `--cert-name deeppace.duckdns.org --expand -d deeppace.mersly.com -d deeppace.duckdns.org -d techdaily.duckdns.org`.
- **Rationale:** Switching the filesystem path to `/etc/letsencrypt/live/deeppace.mersly.com/` would cause `deeppace_nginx_prod` to crash-loop if CI/CD (`git push main`) deploys `nginx.conf` before the operator runs Certbot on the VPS. Expanding the existing cert keeps Nginx booting cleanly and upgrades TLS coverage in place once `issue-ssl-deeppace.sh` runs.
- **Alternative Considered:** Issuing a separate cert under `/etc/letsencrypt/live/deeppace.mersly.com/` — rejected due to rollout coupling and crash-loop risk.

### 2. Dedicated Legacy Redirect Server Block & Canonical Server Block
- **Choice:** Route `http://` (port 80, excluding `/.well-known/acme-challenge/` and Google verification probe) and `https://` (`server_name deeppace.duckdns.org techdaily.duckdns.org;`) with `return 301 https://deeppace.mersly.com$request_uri;`, while dedicating the primary `listen 443 ssl; server_name deeppace.mersly.com;` block to DeepPace upstream routing and security headers.
- **Rationale:** Preserves valid TLS handshakes on legacy `duckdns.org` URLs (avoiding `NET::ERR_CERT_COMMON_NAME_INVALID`) and transfers search equity and user bookmarks cleanly to `deeppace.mersly.com`.

### 3. Cloudflare Real-IP Restoration in `nginx/nginx.conf`
- **Choice:** Configure `set_real_ip_from` for official Cloudflare IPv4 and IPv6 CIDR ranges together with `real_ip_header CF-Connecting-IP;` inside the `http {}` block of `nginx/nginx.conf`.
- **Rationale:** Without real-IP restoration, `$binary_remote_addr` resolves to Cloudflare edge IPs, causing all users hitting `auth_limit` (`10r/m`), `ai_limit` (`10r/m`), and `api_limit` (`60r/s`) to share a single rate-limit bucket. Direct traffic from `duckdns.org` is unaffected because `set_real_ip_from` only trusts Cloudflare CIDRs.

### 4. Multi-Origin CORS Configuration
- **Choice:** Set `Cors__AllowedOrigins__0` fallback to `https://deeppace.mersly.com` and retain `Cors__AllowedOrigins__1: "https://deeppace.duckdns.org"` and `Cors__AllowedOrigins__2: "https://techdaily.duckdns.org"` in `docker-compose.1gb.yml` and `docker-compose.prod.yml`, plus matching defaults in `.env.example` and `Program.cs`.
- **Rationale:** Prevents transient CORS failures for cached clients or preflight checks during migration while keeping `https://deeppace.mersly.com` as the primary origin.

## Risks / Trade-offs

- **[Risk] Cloudflare SSL Mode set to `Flexible` causes `ERR_TOO_MANY_REDIRECTS`** -> **Mitigation:** `Flexible` connects to VPS port 80, which issues a `301 https://deeppace.mersly.com$request_uri`. Operator runbook explicitly requires running `scripts/issue-ssl-deeppace.sh` on the VPS and setting Cloudflare SSL/TLS mode for `deeppace.mersly.com` to `Full (Strict)`.
- **[Risk] Cloudflare Free plan enforces 100 MB request body cap and 100s HTTP timeout** -> **Mitigation:** Document in deployment notes; remote PDF ingestion (`ImportRemotePdf`) remains unaffected by client-to-Cloudflare upload body limits.
- **[Risk] Google Sign-In (`gsi/client`) fails on `https://deeppace.mersly.com` until Google Cloud Console is updated** -> **Mitigation:** Include exact Authorized JavaScript Origins and Redirect URIs in the post-deploy checklist.

## Migration Plan

1. Merge and push repository changes to `main` (CI builds images and deploys `nginx.conf`, compose config, backend, and frontend to VPS).
2. SSH into VPS (`34.171.8.99`), pull `main`, and run `sudo ./scripts/issue-ssl-deeppace.sh` to expand the Let's Encrypt SAN certificate with `deeppace.mersly.com` and reload Nginx.
3. Verify Cloudflare DNS/SSL setting for `deeppace.mersly.com` is `Full (Strict)`.
4. Add `https://deeppace.mersly.com` and `https://deeppace.mersly.com/login` to Google Cloud Console OAuth credentials, and add `https://deeppace.mersly.com` property in Google Search Console.
5. Verify HTTPS access, 301 redirects from `deeppace.duckdns.org` and `techdaily.duckdns.org`, and Google Login on `https://deeppace.mersly.com`.
