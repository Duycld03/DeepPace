## ADDED Requirements

### Requirement: Minimalist Authentication Surface and Shell Isolation
The platform SHALL isolate guest auth routes (`/login`, `/register`, `/forgot-password`, `/reset-password`) from `<AppHeader>`, `<AppSidebar>`, `<AppCommandPalette>`, and `<main>`, keeping `<AppToastContainer />` mounted, `<NuxtPage />` keyed on `route.fullPath` without transitions, and rendering `/login` on a semantic canvas with floating top-right locale/theme controls.

#### Scenario: Unauthenticated redirect to login completely replaces previous page view
- **GIVEN** the user is viewing a protected route when session expiration occurs
- **WHEN** the client initiates navigation to `/login?redirect=/`
- **THEN** the outgoing page component, `<AppHeader>`, `<AppSidebar>`, and `<main>` are unmounted from the DOM
- **AND** the minimalist centered login surface mounts as the sole root view with floating EN/VI and theme controls in the top-right corner.

#### Scenario: Client redirect to login cleanly unmounts application shell DOM
- **WHEN** a user or client middleware navigates from a protected route to `/login`
- **THEN** `isAuthPage` transitions to `true` and the entire application shell branch is unmounted from the DOM.

#### Scenario: Strict single-language display without bilingual slash text
- **WHEN** user views `/login` with active locale set to Vietnamese (`vi`) or English (`en`)
- **THEN** all labels, placeholders, links, and buttons render exclusively in the active locale via `@nuxtjs/i18n` with no bilingual slash concatenation.

#### Scenario: Mobile viewport responsiveness
- **WHEN** the user views `/login` on a mobile screen (`390×844`)
- **THEN** the card spans full available width with clean horizontal padding (`px-4`), all inputs and buttons enforce at least 44px touch height, and zero horizontal overflow occurs.

### Requirement: Minimalist Link-Based Auth Mode Navigation
The `/login` surface SHALL switch between `login`, `register`, and `forgot-password` modes without a tab bar or segmented mode switcher. The default view SHALL present Sign In directly, exposing `"Forgot password?"` beside the password label and mode-switch links (`"Sign up"` / `"Sign in"`) at the bottom of the card while preserving entered email values across transitions.

#### Scenario: User switches from sign-in to register via bottom link
- **WHEN** an unauthenticated visitor clicks the `"Sign up"` link at the bottom of the card
- **THEN** the form switches to registration mode displaying Full Name, Email, Password, and Confirm Password inputs
- **AND** any email address already entered is preserved.

#### Scenario: User opens password reset from login form
- **WHEN** an unauthenticated visitor clicks `"Forgot password?"` beside the Password label
- **THEN** the form switches to forgot-password mode displaying the email input and a `"Back to sign in"` action
- **AND** no segmented tab bar is rendered.

### Requirement: Functional-Only Iconography and Natural Input Typography
The `/login` card SHALL render only functional icons (Google brand mark, password visibility toggle, error alert indicator, and back-navigation arrow). Decorative leading icons inside text inputs, submit-button icons, keyboard return badges (`↵ RETURN`), and security attestation badges SHALL be omitted. Labels and standard inputs SHALL use sans-serif typography, reserving monospace strictly for the 6-digit OTP input.

#### Scenario: Visitor inspects login form controls
- **WHEN** a visitor loads `/login` in either English or Vietnamese
- **THEN** Email and Password inputs contain no leading decorative icons and render in sans-serif typography
- **AND** the primary submit button displays concise text only without an arrow icon or `↵ RETURN` badge
- **AND** the password visibility toggle renders as a centered compact button with a bounded keyboard focus ring.

#### Scenario: Visitor enters a 6-digit OTP code
- **WHEN** the user enters the OTP verification sub-step for registration or password reset
- **THEN** a single centered 6-digit numeric input renders in monospace with `inputmode="numeric"` and `autocomplete="one-time-code"`.

### Requirement: Accurate Copy and Plain-Text Legal Notice
All `/login` UI copy in `en` and `vi` SHALL match the implemented authentication capabilities: Google OAuth and 6-digit email OTP codes valid for 10 minutes. References to GitHub OAuth, FIDO2 hardware keys, 15-minute Magic Links, or developer-only credential labels SHALL be removed. The Terms & Privacy Policy line beneath the card SHALL render as balanced plain text without dead `href="#"` links until real legal pages exist.

#### Scenario: Visitor opens forgot-password mode
- **WHEN** a visitor views the forgot-password form in English or Vietnamese
- **THEN** the copy accurately states that a 6-digit reset code valid for 10 minutes will be sent if the email is registered
- **AND** no GitHub OAuth, FIDO2, or Magic Link advisory box is displayed.

#### Scenario: Visitor reads legal notice beneath the card
- **WHEN** a visitor views `/login` on Desktop or Mobile
- **THEN** a single concise plain-text Terms & Privacy Policy notice appears beneath the card with no clickable `href="#"` placeholders.

## MODIFIED Requirements

### Requirement: Responsive Viewport-Bounded Authentication Card
The authentication surface at `/login` SHALL render a minimalist, single-column, viewport-bounded authentication card adhering to the DeepPace design system semantic tokens across both Dark and Light themes:

1. **Card Geometry & Centering**:
   - The authentication card SHALL be centered horizontally and vertically within the viewport (`min-h-dvh flex flex-col items-center justify-center px-4 py-16`).
   - The card width SHALL be constrained to `w-full max-w-[420px]` using semantic surface tokens (`bg-white dark:bg-canvas-subtle border border-slate-200 dark:border-white/[0.08] rounded-2xl shadow-xl`) with no hardcoded dark-only hex palette overrides.
   - The card header SHALL display the `AppLogo` icon mark only (without adjacent wordmark text) centered above the localized heading and concise subtitle.
2. **Mode Transitions Without Tabs**:
   - Switching between `login`, `register`, and `forgot-password` SHALL occur via inline/bottom links with zero horizontal overflow or layout blowout.
   - In `login` mode, a concise `"Remember me"` checkbox (checked by default) SHALL remain visible above the primary submit button.
3. **Responsive Input Groups & Touch Targets**:
   - Form inputs (Email, Password, Name, Confirm Password, OTP) and primary action buttons SHALL enforce minimum 44px touch heights (`h-11` / `min-h-[44px]`), body/input sizing of at least `text-sm` on mobile and `text-base` on desktop, and clear focus rings (`focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20`).
4. **Consistent Password Visibility Toggle Focus Styling**:
   - Password and Confirm Password visibility toggle buttons SHALL maintain consistent vertically centered positioning (`top-1/2 -translate-y-1/2 right-3`).
   - When navigated via keyboard (Tab), the focus indicator on password visibility toggle buttons SHALL render as a bounded, compact focus ring (`rounded-md focus-visible:ring-2 focus-visible:ring-brand-500`) that does not stretch across the container height or clip outside the input's rounded container.

#### Scenario: User visits login page on desktop
- **WHEN** user navigates to `/login` on desktop (`1280×800` or `1920×1080`)
- **THEN** the single authentication card (`max-w-[420px]`) is vertically and horizontally centered on the clean semantic canvas
- **AND** all controls fit comfortably within the viewport without requiring scrolling.

#### Scenario: User switches between login and registration modes
- **WHEN** user clicks the `"Sign up"` or `"Sign in"` link at the bottom of `/login`
- **THEN** the form inputs transition smoothly between login and registration fields without horizontal overflow or layout blowout
- **AND** existing valid email input is preserved across modes.

#### Scenario: User visits login page in Light or Dark mode
- **WHEN** user toggles between Light and Dark theme on `/login`
- **THEN** the canvas, card surface, borders, inputs, divider, and floating preference controls adapt cleanly via semantic tokens with high contrast.

#### Scenario: User tabs through password field to visibility toggle
- **WHEN** user focuses the password input on `/login` and presses the Tab key to navigate to the visibility toggle button
- **THEN** the password visibility toggle button displays a clean, compact focus ring centered within the input field
- **AND** the focus ring does not stretch vertically to the top and bottom borders of the input container
- **AND** the focus ring does not produce sharp rectangular corner clipping outside the input container's rounded border.

#### Scenario: User toggles password visibility via keyboard
- **WHEN** the password visibility toggle button is focused via keyboard navigation and the user presses Enter or Space
- **THEN** the password input switches between masked (`password`) and plaintext (`text`) modes
- **AND** the `:aria-label` updates dynamically to reflect the current state (`Show password` or `Hide password`).

### Requirement: Glitch-Free Full-Width Google Authentication Trigger
The 1-click Google OAuth button SHALL render as an integrated, full-width element above the `"Or"` divider in both `login` and `register` modes whenever `googleClientId` is configured, eliminating iframe visual artifacts and logo bounding-box overflow.

1. **Visibility & Hover Stability**:
   - The Google Sign-In button SHALL span 100% width of the card's inner content area (`w-full h-11`) with clean SVG geometry and smooth hover transitions.
   - When `config.public.googleClientId` is empty or unconfigured, the Google Sign-In button and its `"Or"` divider SHALL NOT render.
   - The button SHALL display localized copy (`"Tiếp tục với Google"` in VI, `"Continue with Google"` in EN).
2. **Authentication Flow Continuity**:
   - Clicking the Google button SHALL trigger the Google OAuth2 token client account selection popup (`select_account`) or fallback One Tap prompt and submit credentials to `/api/v1/auth/google`.

#### Scenario: User hovers over Google Sign-In button
- **WHEN** user hovers over the Google Sign-In button
- **THEN** the background transitions smoothly to a hover shade
- **AND** the Google logo remains cleanly bounded with zero white box clipping or corner overflow.

#### Scenario: User views Google button in both login and register modes
- **WHEN** `googleClientId` is configured and the user views `/login` in either `login` or `register` mode
- **THEN** the full-width Google Sign-In button appears above the `"Or"` divider with clean SVG boundaries.

#### Scenario: Google button is hidden when Client ID is unconfigured
- **WHEN** `googleClientId` is empty or unset
- **THEN** neither the Google Sign-In button nor the `"Or"` divider renders on `/login`.

#### Scenario: User clicks Google Sign-In button
- **WHEN** an unauthenticated visitor clicks the Google Sign-In button on `/login`
- **THEN** the system triggers Google's OAuth2 account selection popup directly without iframe clipping.

## REMOVED Requirements

### Requirement: Dev-Learning Studio Authentication Surface & Shell Isolation
**Reason**: Bundles the obsolete 2-column Studio Cockpit layout, telemetry/ping top bar, compliance footer, GitHub OAuth references, and `CONSENSUS_PROMISE.TS` code showcase with valid shell isolation rules.
**Migration**: Replaced by `Minimalist Authentication Surface and Shell Isolation` (retaining full shell isolation, route keying, toast container mounting, and single-language i18n rules).

### Requirement: Studio Cockpit Account Recovery & 3-Tab Segmented Mode Switcher
**Reason**: The 3-tab segmented switcher, redundant `"Recover"` tab, inaccurate 15-minute Magic Link and GitHub/FIDO2 advisory notice, and `ZERO-KNOWLEDGE` badge clutter the login card and misrepresent the implemented 6-digit OTP and Google OAuth flows.
**Migration**: Replaced by `Minimalist Link-Based Auth Mode Navigation` and `Accurate Copy and Plain-Text Legal Notice`.

### Requirement: Studio Auth Cockpit Canvas & Ambient Ambiance
**Reason**: The dot-matrix grid, multi-color blur blobs, hairline guide lines, and 2-column split canvas conflict with the minimalist redesign and break Light theme contrast via hardcoded white dot opacity.
**Migration**: Replaced by the clean semantic canvas and single subtle brand radial glow defined in `Minimalist Authentication Surface and Shell Isolation`.

### Requirement: Clean Studio Header & Language Controls
**Reason**: The full-width bordered top header bar adds unnecessary chrome on a single-card centered login page and duplicates the DeepPace brand identity.
**Migration**: Replaced by floating top-right `LocaleSelector` and `ThemeToggle` controls with the `AppLogo` mark placed inside the card header (see `Minimalist Authentication Surface and Shell Isolation`).

### Requirement: Left Telemetry Stage with Metrics & Code Simulation
**Reason**: Hardcoded progress bars (`94%`, `68%`), `SM-2 ACTIVE RECALL` badge, and simulated `DEEPPACE_PRACTICE.TS` code snippets are fabricated static decoration that add visual noise without real user value on a login gate.
**Migration**: Removed entirely; `/login` uses a focused single-column centered card.
