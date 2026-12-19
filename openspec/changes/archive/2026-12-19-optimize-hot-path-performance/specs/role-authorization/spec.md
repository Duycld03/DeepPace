## MODIFIED Requirements

### Requirement: Current database authorization authority
Privileged requests SHALL use the current active, non-deleted account and role grants. Browser metadata, access-token role labels and deployment allowlists SHALL NOT authorize requests. Invalid authentication SHALL return 401; verified insufficient grants SHALL return 403; unavailable authority SHALL return 503 without protected data or mutation. Mutation admission SHALL recheck current authority before commit. Bounded short-TTL in-process caching of read-only session-version validation (30–60 seconds) and administrative readiness checks (up to 5 minutes) is permitted when paired with immediate invalidation on every account-status, session-version, role, permission, or initialization mutation; HTTP `Cache-Control: no-store` headers on administrative responses and transactional database rechecks for mutation admission SHALL remain mandatory.

#### Scenario: Cached administrator metadata is forged
- **WHEN** a Learner changes stored user metadata or presents a role label not supported by database grants
- **THEN** privileged APIs remain forbidden.

#### Scenario: Permission is removed before a command commits
- **WHEN** a competing protected command changes the actor's role or suspends the actor before mutation admission
- **THEN** the stale command cannot commit under its previous authority.

#### Scenario: Role authority cannot be verified
- **WHEN** database authority is temporarily unavailable
- **THEN** the response is 503 without protected data
- **AND** the browser retains valid credentials and offers retry rather than treating uncertainty as approval or a terminal logout.

#### Scenario: Cached session validation is invalidated immediately on security mutation
- **WHEN** an account is suspended, reactivated, assigned a different role, has its sessions revoked, or changes its password
- **THEN** its cached session-authority entry is immediately evicted before subsequent requests are validated
- **AND** presenting the pre-change JWT fails with 401 without waiting for the cache TTL to expire.

#### Scenario: Cached administrative readiness check bypasses repeated schema probes
- **WHEN** repeated requests target `/api/v1/admin/*` within the readiness TTL window after a healthy check
- **THEN** readiness is served from the in-process cache without executing the six sequential schema probe queries
- **AND** any failure or unavailable state is not cached as healthy
- **AND** HTTP administrative responses continue to send `Cache-Control: no-store`.
