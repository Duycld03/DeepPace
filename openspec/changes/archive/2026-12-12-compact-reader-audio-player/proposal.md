# Proposal: Compact Single-Row Reader Audio Player & Multi-Voice Popover

## Why

In `/read/[bookId]` and `/today`, `ReaderAudioPlayer` currently occupies ~112–131px of vertical space directly beneath the chapter `<h1>` heading because it always renders two full stacked rows: four wide segmented engine buttons (`Auto | System | Cloud | Device`), explicit text labels for utilities (`Auto Next`, `Sleep Timer`), a standalone voice dropdown, and a redundant two-line idle status banner (`"Using System"` / `"Ready to read via browser voice"`). This pushes the opening paragraph noticeably down the screen on both desktop and 390px mobile viewports.

Meanwhile, consolidating Engine and Voice selection into one compact popover trigger also requires handling OS `System` TTS environments where 20–50+ browser voices match the document language without letting the menu overflow the screen.

## What Changes

- **Single-Row Compact Idle Strip (`46px` desktop / `44px` mobile)**:
  - Consolidate the permanently visible 2-row card into a single compact strip directly under `<h1>`: Play/Pause button (`Listen`/`Nghe`, icon-only on narrow `<36rem` mobile with localized `aria-label`), unified `[Engine · Voice ▾]` popover trigger, inline scrubber on desktop when media is loaded/playing, icon-only `Auto Next` and `Sleep Timer` buttons (showing compact badge only when Sleep Timer is active), and speed cycle button (`1x`).
  - Remove the redundant idle `"Using System"` / `"Ready to read via browser voice"` banner.
- **Conditional Mobile & Status Sub-Bar**:
  - Keep idle state strictly single-row (`44px`), and expand a slim secondary micro-bar only during active playback/scrubbing, model download/synthesis progress (`0–100%` / `K/N`), or actionable error recovery (`Switch to Cloud` fallback).
- **Unified Audio Engine & Multi-Voice Popover (`ReaderAudioPopover` pattern)**:
  - Clicking `[Engine · Voice ▾]` opens a viewport-clamped `<Teleport to="body">` popover (`w-[366px]`, `max-w-[calc(100vw-1rem)]`) with a pinned `Auto | System | Cloud | Device` switcher, active compute badge (`GPU`/`CPU` in Device mode, session persistence/resume indicators), and bounded voice selection (`max-h-[210px] overflow-y-auto`).
  - Switching Engine inside the popover keeps the popover open for immediate inspection or voice picking; choosing a voice, pressing `Esc`, or clicking outside dismisses it.
  - When more than 6 voices are present (typical OS `System` voice lists), render a sticky search filter input (`Filter voices...`) above the scrollable list; omit search for `<= 6` items (`Cloud`) and omit the voice list for `Device` (single built-in voice per language).
- **Doop Design Parity**: Align `ReaderAudioPlayer.vue` with the already-approved compact frames on Doop `FQShkCQg5A` (`hh_eNyw943`, `Mbyuf8I3qP`, `aON7TJTnsH`, `oLe0n6kCOw`).

## Capabilities

### New Capabilities
<!-- None; this refines an existing capability boundary -->

### Modified Capabilities
- `audio-narration`: Update `Multi-Engine Audio Narration Toolbar Layout`, `Free-Tier Voice Selection and Polished Presentation`, and `Reader Audio Playback Controls` to standardize the 44–46px compact single-row toolbar, conditional active/mobile sub-bar, and searchable bounded multi-voice Engine/Voice popover while preserving all TTS engines, seeking, fallback, quota, sleep timer, and i18n invariants.

## Impact

- **Frontend Components**: `frontend/app/components/reader/ReaderAudioPlayer.vue` (and an optional extracted child component e.g. `ReaderAudioPopover.vue` if warranted by SFC size/clarity).
- **Localization**: Active EN/VI keys in `frontend/app/i18n/locales/en.json` and `vi.json` (filter placeholder, empty voice filter state, accessible aria labels for icon buttons, keeping existing clean i18n catalog rules).
- **Frontend Tests**: `frontend/tests/components/reader/ReaderAudioPlayer.spec.ts` (update behavioral tests for unified Engine/Voice popover interactions, multi-voice search filtering, conditional sub-bar scrubber/loading/error states, without asserting CSS utility classes).
- **Backend / API / DB**: None (zero backend changes; zero store or composable API breaking changes).
