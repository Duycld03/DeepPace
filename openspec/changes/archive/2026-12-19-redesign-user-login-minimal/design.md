# Design

## Context

See `proposal.md` for motivation and scope. All user authentication states (`login`, `register`, `forgot-password`, and both OTP verification sub-steps) already live inside a single page component `frontend/app/pages/login.vue` backed by `useAuthStore`. Backend endpoints, JWT/refresh-token cookies, OTP validation, and `auth.global.ts` middleware guards already behave as specified in `openspec/specs/auth/spec.md`; this change is purely a frontend presentation, copy, and test-alignment redesign.

Authoritative Doop visual designs on canvas **`DeepPace — Design System`** (`FQShkCQg5A`, page `User App Screens`):
- `User Login — Desktop (1280×800)` (`4NLC0He1zq`)
- `User Login — Mobile (390×844)` (`TLans-a25G`)
- `User Sign Up — Desktop (1280×800)` (`_WWA8Ij4lX`)
- `User Forgot Password — Desktop (1280×800)` (`dScBGGZ3M5`)
- `User OTP Reset — Desktop (1280×800)` (`TrIlGGxdUZ`)

## Goals / Non-Goals

**Goals:**
- Deliver one cohesive minimalist centered card system covering Sign In, Sign Up, Forgot Password, and OTP verification across Desktop and Mobile.
- Achieve full Dark and Light theme parity using only semantic tokens (`bg-slate-50 dark:bg-canvas`, `bg-white dark:bg-canvas-subtle`, `bg-slate-100 dark:bg-canvas-elevated`, `border-slate-200 dark:border-white/[0.08]`, `bg-brand-600`).
- Keep `authStore` flows, Google OAuth2 initialization/callback, 2-step OTP timers, `rememberMe` persistence, error codes, and redirect sanitization unchanged.
- Align `en.json` and `vi.json` copy with actual backend capabilities and migrate `frontend/tests/pages/login.spec.ts` away from obsolete Studio Cockpit selectors/markup assertions toward behavioral contracts.

**Non-Goals:**
- Modifying `/admin/login` or `AdminLoginForm.vue`.
- Creating `/terms` or `/privacy` static routes.
- Changing backend API endpoints, DTOs, email templates, or database schemas.
- Splitting `login.vue` into separate routes (`/register`, `/forgot-password`); mode state continues to live inside `login.vue` so email preservation and zero-flash transitions work naturally.

## Decisions

### 1. Single-Column Centered Card vs. 2-Column Split or `StudioLayout`
- **Decision**: Use a single centered card (`w-full max-w-[420px]`) directly on `min-h-dvh bg-slate-50 dark:bg-canvas` with one subtle centered radial glow (`radial-gradient(640px 420px at 50% 42%, ...)`).
- **Rationale**: Auth is a 3–5 second single-task entry gate. Removing the left telemetry column eliminates fabricated stats (`94%`/`68%`) and code simulation noise while matching modern minimalist auth surfaces (Linear, Vercel, OpenAI).
- **Alternatives considered**: Keeping a 2-column split (rejected: still introduces redundant chrome on desktop) or adopting `StudioLayout` like `/admin/login` (rejected: `StudioLayout`'s 68%/32% dock split is sized for practice arenas, not minimalist auth entry).

### 2. Link-Based Mode Navigation vs. 3-Tab Segmented Switcher
- **Decision**: Remove the segmented tab bar. Default to `login`; trigger `forgot-password` from an inline button beside the Password label; toggle between `login` and `register` from a bottom prompt line (`"Don't have an account? Sign up"` / `"Already have an account? Sign in"`).
- **Rationale**: Eliminates duplication between the `"Recover"` tab and `"Forgot password?"` link and reduces visual weight at the top of the card.

### 3. Floating Top-Right Preferences & Icon-Only `AppLogo`
- **Decision**: Place `LocaleSelector` and `ThemeToggle` inside a compact absolute top-right container (`top-4 right-4 sm:top-6 sm:right-7`) and remove the full-width bordered `<header>`. Render `AppLogo` icon-only (`size="lg"` without adjacent wordmark text) above the card heading.
- **Rationale**: Removes top-bar visual clutter and prevents duplicating `"DeepPace"` directly above `"Sign in to DeepPace"`.

### 4. Google OAuth Visibility Gating & Placement
- **Decision**: Render the full-width `"Continue with Google"` button and concise `"Or"` divider at the top of both `login` and `register` modes, gated behind `Boolean(config.public.googleClientId)`.
- **Rationale**: Users creating an account via Google benefit from 1-click sign-up (already supported by `POST /api/v1/auth/google`), and gating prevents showing a broken button when credentials are absent (aligning with the existing `auth` spec).

### 5. Clean OTP Entry & Typography
- **Decision**: Use sans-serif labels and inputs (`text-sm sm:text-base`) throughout; reserve `font-mono` strictly for the single wide centered 6-digit OTP input (`inputmode="numeric"`, `autocomplete="one-time-code"`). Remove all decorative leading icons, submit-button icons, `↵ RETURN` hints, and the outdated yellow GitHub/FIDO2 advisory box.
- **Rationale**: Natural sans-serif improves readability for email/name/password fields while preserving tabular clarity for 6-digit codes and easy mobile SMS/email paste.

### 6. Plain-Text Legal Notice
- **Decision**: Render a single balanced plain-text Terms & Privacy Policy line beneath the card (`text-xs text-slate-500 dark:text-slate-400 [text-wrap:balance]`).
- **Rationale**: Eliminates dead `href="#"` links until real legal pages exist and avoids orphan-word wrapping on `390px` mobile screens.

### 7. Test Suite Alignment Strategy
- **Decision**: Update `frontend/tests/pages/login.spec.ts` to assert observable behavioral contracts (form payloads, validation gates, link-based mode transitions, OTP sub-step flow, Google button gating on `googleClientId`, password visibility toggle + aria-label, remember-me boolean propagation, and `app.vue` shell isolation) while deleting obsolete Studio Cockpit copy/layout assertions.
- **Rationale**: Enforces the project's testing boundary invariant (no CSS-class layout assertions / no dead cockpit text checks).

## Risks / Trade-offs

- **Existing tests coupled to old DOM/copy** → `frontend/tests/pages/login.spec.ts` checks `auth.recovery_tab_title`, `DEEPPACE`, `deepPace.getDailySlice`, `↵ RETURN`, `header`, `.glass-panel`, and `auth.zero_knowledge_badge`. Mitigated by updating the test suite in the same apply step.
- **Google OAuth button hidden in local env without `GOOGLE_CLIENT_ID`** → Mitigated by keeping the `console.warn` diagnostic and testing both configured and unconfigured states in Vitest.
- **Sign Up card height on short laptop screens (`720px–800px`)** → In `register` mode, 4 inputs + Google button can feel tall. Mitigated by tightening vertical card padding/gaps (`p-6 sm:p-7`, `gap-3.5`) and keeping `overflow-y-auto` naturally scrollable on `min-h-dvh`.
- **Light mode subtle glow visibility** → Mitigated by pairing `bg-slate-50 dark:bg-canvas` with soft brand radial opacity that stays legible without tinting card text contrast.
- **Existing unused `auth.*` i18n keys** → Leave unrelated keys untouched unless they contain inaccurate claims so diffs stay minimal and nothing outside `/login` breaks.
