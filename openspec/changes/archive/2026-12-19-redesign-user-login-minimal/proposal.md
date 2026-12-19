# Proposal

## Why

The current user login page (`frontend/app/pages/login.vue`, ~1,005 lines) is visually noisy, relies on hardcoded dark hex colors (`#070709`, `#0c0c0e`, `#131317`, white `bg-grid-dots`) that degrade Light mode fidelity, and displays fabricated telemetry (`94%`, `68%`), simulated code blocks, decorative icons on nearly every control, and dead `href="#"` legal links. Worse, its localized copy contradicts the real backend implementation by referencing GitHub OAuth, FIDO2 hardware keys, and a 15-minute Magic Link even though DeepPace only supports Google OAuth2 and 6-digit email OTP codes valid for 10 minutes.

Redesigning `/login` around a clean, minimalist, single-column centered card—already prototyped and verified on Doop canvas `DeepPace — Design System` (`FQShkCQg5A`, frames `4NLC0He1zq` Desktop and `TLans-a25G` Mobile)—reduces cognitive friction, restores full Dark/Light token parity, aligns UI copy with actual authentication behavior, and removes legacy Studio Cockpit drift.

## What Changes

- **Minimalist Single-Column Centered Layout**: Remove the left telemetry showcase column (fabricated `94%`/`68%` progress bars, `DEEPPACE_PRACTICE.TS` code simulation, `SM-2 ACTIVE RECALL` badge) and render a single centered authentication card (`max-w-[420px]`) on both Desktop and Mobile.
- **Semantic Theme Parity & Clean Canvas**: Replace hardcoded dark hex surfaces, multi-color blur blobs, dot-matrix grid, and decorative hairline lines with semantic tokens (`bg-slate-50 dark:bg-canvas`, `bg-white dark:bg-canvas-subtle`, `border-slate-200 dark:border-white/[0.08]`, `bg-brand-600`) and a single subtle brand radial glow that renders cleanly in both Dark and Light modes.
- **Floating Preferences & Logo Integration**: Remove the full-width bordered top header bar and place compact `LocaleSelector` and `ThemeToggle` controls floating in the top-right corner. Display the `AppLogo` mark only (`show-wordmark` omitted, icon only) centered above the card heading to avoid duplicating the "DeepPace" wordmark.
- **Link-Based Mode Switching (No Tabs)**: Remove the 3-tab segmented switcher (`Sign In | Register | Recover`). Open directly on the Sign In form; switch to Password Reset via `"Forgot password?"` beside the Password label, and switch between Sign In and Sign Up via a bottom link (`"Don't have an account? Sign up"` / `"Already have an account? Sign in"`).
- **Functional-Only Icon Policy**: Keep only functional icons (official Google SVG logo, password visibility `Eye`/`EyeOff` toggle, `AlertCircle` error alert, `ArrowLeft` back button). Remove leading icons inside inputs (`>_`, `User`, `Key`, `Lock`, `Mail`), icons inside submit buttons, the `↵ RETURN` badge, the `RotateCcw` tab icon, the `Info` advisory icon, the `Mail` OTP notice icon, and the `Shield` footer badge.
- **Google OAuth Across Both Sign In & Register**: Show the full-width `"Continue with Google"` button at the top of both `login` and `register` modes above a concise `"Or"` divider, and hide it cleanly when `googleClientId` is not configured.
- **Natural Typography & Accurate Bilingual Copy**: Switch form labels and email/name/password inputs from uppercase `font-mono` jargon to natural sans-serif typography (reserving `font-mono` strictly for the 6-digit OTP code input). Update `en.json` and `vi.json` copy to accurately describe Google OAuth and 6-digit 10-minute OTP codes, removing GitHub OAuth, FIDO2, Magic Link (15-min), and `"DEV CREDENTIALS"` references.
- **Clean OTP, Recovery, Remember Me & Legal Notice**:
  - Keep a single wide, centered 6-digit OTP input (`inputmode="numeric"`, `autocomplete="one-time-code"`) for both registration verification and password reset.
  - Remove the outdated yellow GitHub/FIDO2 advisory notice from the forgot-password screen.
  - Keep the `"Remember me"` checkbox (default `true`) in `login` mode with a concise label.
  - Remove the `"SECURE & ENCRYPTED AUTH"` / `ZERO-KNOWLEDGE` badge and render a single plain-text Terms & Privacy Policy line beneath the card (no dead `href="#"` links, balanced line wrapping on mobile).
- **No Backend or API Contract Changes**: All endpoints (`/api/v1/auth/login`, `/register`, `/register/verify`, `/forgot-password`, `/reset-password`, `/google`, `/resend-otp`), JWT/refresh-token policies, OTP validation rules, and route middleware invariants remain unchanged.

## Capabilities

### New Capabilities
<!-- None -->

### Modified Capabilities
- `auth`: Replace the legacy 2-column Studio Cockpit login layout, 3-tab segmented switcher, telemetry showcase, bordered header bar, and inaccurate Magic Link/GitHub/FIDO2 copy requirements with the minimalist single-column centered card, link-based mode switching, functional-only icons, cross-mode Google OAuth placement, and accurate OTP/OAuth copy. App shell isolation, OTP/password security, remember-me persistence, route guards, and error handling remain unchanged.

## Impact

- **Doop Design System**: Already updated on canvas `DeepPace — Design System` (`FQShkCQg5A`):
  - `User Login — Desktop (1280×800)` (`4NLC0He1zq`)
  - `User Login — Mobile (390×844)` (`TLans-a25G`)
- **Frontend**:
  - `frontend/app/pages/login.vue` (rewrite template/styles using semantic tokens and minimalist structure; keep existing auth logic intact)
  - `frontend/app/i18n/locales/en.json` and `frontend/app/i18n/locales/vi.json` (`auth.*` copy updates for accuracy and concise tone)
  - `frontend/tests/pages/login.spec.ts` (update obsolete assertions tied to removed Studio Cockpit chrome, 3-tab switcher, and `↵ RETURN` badge; add behavioral contract checks for link-based switching, Google button visibility gating, remember-me payload, and OTP flows)
- **Backend / Database / Admin**: None. `/admin/login` remains untouched.
- **OpenSpec**: Delta spec at `openspec/changes/redesign-user-login-minimal/specs/auth/spec.md` aligns `openspec/specs/auth/spec.md` with the approved redesign and removes outdated TechDaily/GitHub/Magic Link drift.
