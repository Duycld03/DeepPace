# Tasks: Compact Single-Row Reader Audio Player & Multi-Voice Popover

## 1. Frontend Components

- [x] 1.1 Create `frontend/app/components/reader/ReaderAudioPopover.vue` (`<Teleport to="body">`, `w-[366px] max-w-[calc(100vw-1rem)]`, auto-flip placement, `Escape` & outside-click dismissal, pinned `Auto | System | Cloud | Device` header keeping the popover open on engine switch, `GPU`/`CPU` compute badge, sticky search filter rendered only when `voices.length > 6`, `max-h-[210px] overflow-y-auto` scrollable list omitted in `Device` mode, and auto-close on voice selection) and verify its interactions via Vitest assertions in `frontend/tests/components/reader/ReaderAudioPlayer.spec.ts`.
- [x] 1.2 Refactor `frontend/app/components/reader/ReaderAudioPlayer.vue` primary strip into a compact single-row `44–46px` bar directly beneath `<h1>` (`Listen`/`Pause` toggle with `30–32px` height and icon-only fallback below `36rem`, unified `[Engine · Voice]` trigger with `min-w-0 truncate`, desktop inline scrubber when `duration > 0`, icon-only `Auto Next` and `Sleep Timer` with badge/countdown shown only when active, and speed cycle `1x`, removing the redundant idle two-line status banner, standalone `AppSelect`, and inline 4-button engine switcher) and verify behavioral state contracts in `frontend/tests/components/reader/ReaderAudioPlayer.spec.ts`.
- [x] 1.3 Implement the conditional secondary sub-bar in `frontend/app/components/reader/ReaderAudioPlayer.vue` (hidden when idle with `duration === 0`, expanding only for `< 640px` active playback/scrubbing, download/synthesis progress `0–100%` or `K/N`, or error recovery with a `Switch to Cloud` CTA) and verify loading/error/scrubber states in `frontend/tests/components/reader/ReaderAudioPlayer.spec.ts`.

## 2. Localization (i18n)

- [x] 2.1 Add active EN/VI keys in `frontend/app/i18n/locales/en.json` and `frontend/app/i18n/locales/vi.json` for the unified Engine & Voice trigger, voice search filter placeholder, empty filtered-voice message, and accessible `aria-label`/`title` strings for icon-only buttons, keeping no dead audio i18n keys and verifying localized rendering in Vitest (`en` and `vi` suites).

## 3. Dual-Gate Verification

- [x] 3.1 Execute `cd frontend && npm test` after updating all components, localization keys, and behavioral Vitest suites (`ReaderAudioPlayer.spec.ts` without CSS utility class assertions) and confirm 100% pass rate (Gate 1).
- [x] 3.2 Execute headless Chromium Playwright visual inspection on `/read/demo-book` across Desktop (`1440×900`) and Mobile (`390×844`) in both `en` and `vi` locales covering idle compact strip, open multi-voice popover with 20+ mock system voices, and active playback sub-bar with `scrollWidth <= clientWidth` and screenshot verification (Gate 2).
