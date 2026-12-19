# Tasks

## 1. Doop Design System Approval

- [x] 1.1 Update `User Login — Desktop (1280×800)` (`4NLC0He1zq`) and `User Login — Mobile (390×844)` (`TLans-a25G`) on Doop canvas `FQShkCQg5A` with the minimalist centered card and verify `inspect_frame` reports `problemCount: 0`
- [x] 1.2 Create sibling Doop desktop frames for `User Sign Up` (`_WWA8Ij4lX`), `User Forgot Password` (`dScBGGZ3M5`), and `User OTP Reset` (`TrIlGGxdUZ`) on `User App Screens` and verify `inspect_frame` reports `problemCount: 0`

## 2. Frontend — Localization Copy (`en` & `vi`)

- [x] 2.1 Update `auth.*` keys in `frontend/app/i18n/locales/en.json` and `frontend/app/i18n/locales/vi.json` for natural concise labels, Google OAuth (`Continue with Google`), `"Or"` divider, `"Remember me"`, `"Sign up"` / `"Already have an account?"` links, plain-text Terms & Privacy notice, and accurate 6-digit 10-minute OTP password reset copy (removing GitHub OAuth, FIDO2, Magic Link 15-min, and `"DEV CREDENTIALS"` phrasing); verify JSON parses cleanly and both locales contain matching keys

## 3. Frontend — Minimalist Authentication Page (`login.vue`)

- [x] 3.1 Read required frontend skills (`vue-best-practices`, `nuxt`, `pinia`, `vueuse-functions`, `vitest`, `antfu-design`) before editing `frontend/app/pages/login.vue`
- [x] 3.2 Refactor `frontend/app/pages/login.vue` template and styles to match the approved Doop frames: single centered card (`max-w-[420px]`), semantic Dark/Light tokens with one subtle radial glow, floating top-right `LocaleSelector` and `ThemeToggle`, icon-only `AppLogo`, link-based mode switching (no tab bar), Google OAuth button + `"Or"` divider in both `login` and `register` modes gated by `Boolean(config.public.googleClientId)`, functional-only icons, sans-serif labels/inputs (`font-mono` reserved for the single centered 6-digit OTP input), concise `"Remember me"` checkbox in `login` mode, no yellow GitHub/FIDO2 advisory box, and balanced plain-text Terms & Privacy notice beneath the card; verify all existing auth handlers (`login`, `registerRequest`, `registerVerify`, `forgotPassword`, `resetPassword`, `resendOtp`, `googleLogin`, redirect sanitization, password visibility aria-label toggles) remain intact
- [x] 3.3 Update `frontend/tests/pages/login.spec.ts` to replace obsolete Studio Cockpit markup/copy assertions (`DEEPPACE`, `SM-2 ACTIVE RECALL`, `deepPace.getDailySlice`, `↵ RETURN`, `auth.recovery_tab_title`, `auth.zero_knowledge_badge`, bordered `<header>`) with behavioral tests covering link-based switching, form payloads (`rememberMe`), validation boundaries, Google OAuth visibility gating (configured vs. unconfigured) across both `login` and `register` modes, 2-step OTP register and password-reset flows, password visibility toggle + aria-label updates, and `app.vue` shell isolation; verify `npm test -- tests/pages/login.spec.ts` passes

## 4. Verification & Dual-Gate Acceptance

- [x] 4.1 Run full frontend Vitest suite (`npm test` inside `frontend/`) and verify 100% pass rate (Gate 1)
- [x] 4.2 Capture and visually inspect headless Chromium screenshots of `/login` across Desktop (`1440×900` or `1280×800`) and Mobile (`390×844`) for Sign In, Sign Up, Forgot Password, and OTP Reset states in both Dark/Light themes and EN/VI locales, confirming zero clipping, wrapping collisions, or dead voids, and present the screenshots as verification proof (Gate 2)
- [x] 4.3 Verify OpenSpec change structure with `openspec validate redesign-user-login-minimal` and confirm no backend or `/admin/login` files were modified

## Workflow follow-up

- Review the implementation and screenshots with the user, then archive the change via `/openspec-archive-change` once accepted.
