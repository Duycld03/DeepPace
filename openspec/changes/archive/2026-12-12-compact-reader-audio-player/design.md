# Design: Compact Single-Row Reader Audio Player & Multi-Voice Popover

## Context
See `proposal.md` for motivation and Doop reference frames (`FQShkCQg5A`: `hh_eNyw943`, `Mbyuf8I3qP`, `aON7TJTnsH`, `oLe0n6kCOw`).

Currently `ReaderAudioPlayer.vue` renders an always-expanded 2-row container (~112–131px tall) containing both a 4-button engine switcher, explicit labels on `Auto Next` and `Sleep Timer`, a standalone `AppSelect` voice dropdown, and an always-visible `"Using System / Ready to read via browser voice"` status area. All core TTS logic, caching, fallback, sleep timer fade-out, and media session integration already live in `useSliceAudio.ts` and `ReaderAudioPlayer.vue`.

## Goals / Non-Goals

**Goals:**
- Reduce vertical idle footprint under chapter `<h1>` from ~115–131px to a ~44–46px single-row strip matching Doop `hh_eNyw943`.
- Keep all existing audio capabilities (`Auto`, `System`, `Cloud`, `Device`, per-language voice preference, `Auto Next`, `Sleep Timer`, `Speed`, seek scrubber, download/synthesis progress, and error Cloud fallback) accessible without regressions.
- Handle large OS `System` voice lists (20–50+ voices) cleanly inside a fixed-width (`320px` / viewport-clamped), height-bounded (`max-h-[210px]`), searchable popover (`Mbyuf8I3qP`).
- Extract the floating Engine & Voice popover into a focused subcomponent (`ReaderAudioPopover.vue`) so `ReaderAudioPlayer.vue` stays maintainable and modular per `vue-best-practices`.

**Non-Goals:**
- Changing `useSliceAudio.ts` audio synthesis/streaming/IndexedDB caching architecture.
- Modifying backend endpoints or DTOs.
- Moving `ReaderAudioPlayer` out of its inline position beneath `<h1>` in `read/[bookId].vue` or `DocReaderPane.vue`.

## Decisions

1. **Component Decomposition (`ReaderAudioPlayer.vue` + `ReaderAudioPopover.vue`)**
   - **Choice**: Extract the teleported Engine & Voice selector popover (engine segmented control, compute device badge, conditional `> 6` voice search box, bounded scrollable list, outside-click & Escape dismissal, viewport clamping/flip positioning) into `frontend/app/components/reader/ReaderAudioPopover.vue`, communicating via explicit props/emits (`Props Down / Events Up`).
   - **Rationale**: `ReaderAudioPlayer.vue` is already ~846 lines; extracting the popover keeps template and focus/keyboard logic clean, self-contained, and independently testable alongside existing `ReaderAudioPlayer.spec.ts` suites.
   - **Alternative considered**: Keeping the popover inline inside `ReaderAudioPlayer.vue` — rejected due to existing SFC size and risk of mixing popover geometry code with audio continuation/sleep timer logic.

2. **Popover Trigger & Multi-Voice Scaling**
   - **Choice**: Replace the 4 inline engine pills + standalone voice `AppSelect` with a single 30–32px pill (`[ENGINE_TAG] [Voice Label] [ChevronDown]`). Opening it renders `<Teleport to="body">` clamped to `max-w-[calc(100vw-1rem)]`, `w-[366px]`. Show a sticky filter input only when `voices.length > 6`, cap the scrollable list at `max-h-[210px]`, and keep the popover open when switching engines while auto-closing when picking a voice row, pressing `Escape`, or clicking outside.
   - **Rationale**: Avoids `AppSelect` double-nesting or cluttering the bar with 4 engine buttons, scales cleanly to 50+ OS voices, and keeps `Device` engine free of a redundant voice list while displaying the GPU/CPU compute badge inside the popover header.
   - **Alternative considered**: Opening the native `<select>` or modal (`AppModal`) — native `<select>` is prohibited by `AGENTS.md`, and a modal is overly heavy for quick voice switching mid-read.

3. **Responsive Scrubber & Conditional Status Sub-Bar**
   - **Choice**:
     - Desktop (`>= 640px`): when `duration > 0`, show the `<input type="range">` scrubber and `mm:ss / mm:ss` inline between the Voice trigger and right utility icons inside the same 46px strip.
     - Mobile (`< 640px`) and active diagnostic/loading/error states (any viewport when `isLoading`, `status === 'error'`, Web Speech `duration === 0 && playing`, or `isStreamingIncomplete`): render a slim conditional sub-bar beneath the primary strip so idle reading remains strictly single-row (`44–46px`) while active seeking, 0–100% progress, and `"Switch to Cloud"` recovery never clip on 390px screens.
   - **Rationale**: Preserves Doop's clean `44–46px` idle footprint without sacrificing OpenSpec's mandatory mobile seekability or actionable error recovery.

4. **Compact Icon Utilities (`Auto Next` & `Sleep Timer`)**
   - **Choice**: Render `Auto Next` and `Sleep Timer` as compact icon buttons (`min-w-[30px]`, accessible `aria-label` + `aria-pressed` / `aria-expanded` + `title`). When `sleepTimer` is active, append the live countdown (`14:59`) or localized short end-of-slice badge next to the moon icon; hide `Sleep Timer` dropdown menu inside the existing click-outside handler cleanly.

## Risks / Trade-offs
- **Existing unit tests expecting immediate visible engine buttons (`audio_engine_cloud`, `audio_engine_system`) without opening a popover** → Audit `frontend/tests/components/reader/ReaderAudioPlayer.spec.ts` and update test interactions to open the unified Engine & Voice popover before toggling engines or picking voices, keeping all behavioral, continuation, sleep timer, and fallback assertions intact.
- **Playwright Dual-Gate verification on both desktop (`1440×900`) and mobile (`390×844`)** → Run Playwright against mocked `/read/demo-book` in both idle, open-popover (with 20+ mock system voices), and active playing states to visually verify zero overflow and clean popover placement.
