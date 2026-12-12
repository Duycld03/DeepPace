## MODIFIED Requirements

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
