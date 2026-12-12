## ADDED Requirements

### Requirement: Searchable Multi-Voice Audio Settings Popover
The reader audio player SHALL expose a compact unified trigger (`[Engine · Voice]`) that opens a viewport-clamped floating popover hosting the engine switcher (`Auto`, `System`, `Cloud`, `Device`), active compute device indicator (`GPU` or `CPU` in `Device` mode), and bounded scrollable voice selector (`max-height: 210px`) with inline filtering whenever more than 6 voices exist for the active engine.

#### Scenario: Many system voices render sticky search filter and bounded scroll list
- **WHEN** the active engine has more than 6 matching voices (e.g., 24 browser system voices) and the user opens the Engine & Voice popover
- **THEN** the popover renders a sticky voice search filter input above a scrollable voice list capped at `210px` height
- **AND** typing a query filters the visible voice rows immediately without changing the popover width or expanding page height.

#### Scenario: Small voice list omits search input
- **WHEN** `Cloud` engine is active with 2 curated voices for the slice language and the user opens the popover
- **THEN** the popover displays the selectable voice rows without rendering the search filter input.

#### Scenario: On-device engine hides voice picker and shows compute badge
- **WHEN** `Device` engine is active inside the popover
- **THEN** no multi-voice picker list is rendered
- **AND** the popover header displays the active compute device badge (`GPU` or `CPU`) when reported by the synthesis worker.

#### Scenario: Switching engine keeps popover open while picking a voice closes it
- **WHEN** the user opens the Engine & Voice popover and clicks a different engine mode (`Auto`, `System`, `Cloud`, or `Device`)
- **THEN** the active engine updates without closing the popover so the user can inspect or pick a voice immediately
- **AND** when the user selects a specific voice row, presses `Escape`, or clicks outside the popover, the popover closes.

## MODIFIED Requirements

### Requirement: Reader Audio Playback Controls

The `/read/[bookId]` reader SHALL provide an audio playback control that lets the user listen to the current slice's narration, available only when the current slice is AI-formatted (hidden or disabled otherwise). Playback SHALL support play, pause, and position seeking across all engine modes (Cloud, Device, and System).

1. **Universal Scrubber Slider**: The reader audio player SHALL render an interactive seekable scrubber slider for all active engine modes whenever slice narration is ready or playing (`duration > 0`) — inline in the main bar on desktop (`>= 640px`) and inside a compact conditional sub-bar on narrow mobile viewports (`< 640px`).
2. **System Mode Scrubber & Seeking**: In System TTS mode (`engineMode === 'system'`), the player SHALL compute an estimated total duration and real-time elapsed time from sentence lengths and speech speed, rendering the scrubber slider and elapsed/total time (`mm:ss / mm:ss`). Users SHALL be able to drag or click the slider to seek to any sentence in the slice without restarting from the beginning.
3. **Action Labels**: The play/pause toggle button SHALL render concise, balanced action labels symmetrical across playback states and locales on tablet/desktop viewports (`"Listen"` / `"Pause"` in English and `"Nghe"` / `"Tạm dừng"` in Vietnamese), while hiding text labels cleanly via container/responsive rules on compact mobile viewports (`< 36rem`) with full descriptive `aria-label` attributes.

The reader SHALL offer a **playback speed** control spanning 0.5x to 2.0x applied client-side to the `<audio>` element's `playbackRate` **without re-synthesizing audio**; the selected speed SHALL persist across sessions and slices.

The audio player controls layout SHALL ensure that the primary playback controls (play/pause toggle, unified Engine/Voice popover trigger) and compact utility controls (icon-only auto-advance toggle, icon-only sleep timer trigger showing badge/countdown only while active, and speed selector) remain fully visible and contained within the player card boundaries on mobile viewports down to 360px width during both idle and active states, preventing any control from overflowing or being pushed outside the card.

The playback control API surface SHALL encapsulate playback state (status, current time, duration, speed, volume, and quota) directly within the reader audio orchestrator composable. Generic library or document stores SHALL NOT maintain dead audio quota fields or unused audio fetch actions. The playback control SHALL NOT expose unused pitch adjustments, unreferenced storage keys, or redundant toggle abstractions.

While the language model is downloading, the reader SHALL display the download progress as an accurate whole-number percentage in the inclusive range **0 to 100** inside the conditional status sub-bar; it SHALL NOT display a value greater than 100% or otherwise mis-scaled. While synthesizing after download, the reader SHALL display a synthesis progress state.

All audio control labels, speed labels, popover filters, and download/synthesis progress messages SHALL render localized text (en/vi) from the i18n catalog, and the catalog SHALL contain strictly active user-facing audio keys without orphaned keys for unrendered pitch settings or unused drill progression hints. The controls SHALL follow the reader's responsive typography and `whitespace-nowrap shrink-0` layout invariants across both locales. The reader SHALL NOT use native browser dialogs for audio state; status is conveyed via in-page controls and `useToast()`.

#### Scenario: User plays the current slice narration
- **WHEN** a user viewing an AI-formatted slice activates the play control
- **THEN** the reader synthesizes (or loads cached) audio for the slice's language voice, loads it into the `<audio>` element, and begins playback with seek support.

#### Scenario: Download progress is shown as a value between 0 and 100 percent
- **WHEN** the narration model is downloading and the reader shows the download percentage
- **THEN** the displayed value is a whole number between 0 and 100 inclusive (for example `42%`), never a mis-scaled value such as `10000%`.

#### Scenario: User changes playback speed during playback
- **WHEN** a user sets the playback speed to 1.5x while audio is playing
- **THEN** the `<audio>` element's `playbackRate` updates to 1.5 immediately without re-synthesizing, and the speed preference is persisted.

#### Scenario: Speed preference persists across sessions
- **WHEN** a user who previously selected 1.25x returns to the reader in a later session
- **THEN** the reader restores 1.25x playback speed as the active preference.

#### Scenario: Concise play/pause button labels across locales
- **WHEN** audio is idle or paused in the Vietnamese locale on tablet/desktop viewports
- **THEN** the play/pause button renders visible text "Nghe"
- **WHEN** playback is active in the Vietnamese locale on tablet/desktop viewports
- **THEN** the play/pause button renders visible text "Tạm dừng"
- **WHEN** playback is active in the English locale on tablet/desktop viewports
- **THEN** the play/pause button renders visible text "Pause"
- **AND** on narrow mobile viewports (`< 36rem`), the icon button preserves the full localized `aria-label`.

#### Scenario: Playback controls contained within player card on mobile viewports
- **WHEN** viewing the audio narration controls on a mobile viewport (360px–390px width) during idle or active playback in either English or Vietnamese
- **THEN** all controls in the primary strip—including the play/pause toggle, unified Engine/Voice trigger, auto-advance button, sleep timer button, and playback speed button—remain fully visible inside the player card boundary without horizontal clipping or pushing elements outside the container.

#### Scenario: User seeks within System TTS narration
- **WHEN** System TTS narration is active on a slice with 10 sentences
- **AND** the user drags the scrubber slider to the 50% position (sentence 5)
- **THEN** the active utterance is canceled without triggering slice completion
- **AND** playback resumes immediately from sentence 5
- **AND** the displayed elapsed time reflects the updated sentence offset.

#### Scenario: Scrubber visibility in System TTS mode
- **WHEN** System TTS engine is selected and slice narration is loaded (`duration > 0`)
- **THEN** the seekable scrubber slider track is visible and interactive (inline on desktop, in the conditional sub-bar on mobile)
- **AND** duration is calculated as greater than zero
- **AND** elapsed time updates as each sentence is narrated.

#### Scenario: Audio playback controls contain only active user interactions
- **WHEN** a user opens the reader audio player on an AI-formatted slice
- **THEN** the player strip renders Play/Pause, the unified Engine & Voice popover trigger, playback speed, icon auto-advance, and icon sleep timer
- **AND** no pitch adjustment controls, redundant idle two-line status banner, or orphaned UI hooks are rendered.

#### Scenario: Audio quota state is encapsulated in the playback orchestrator
- **WHEN** the reader queries or evaluates cloud audio narration quota
- **THEN** the request and state management occur directly within the reader audio composable
- **AND** the general library store (`useLibraryStore`) does not maintain redundant quota state or fetch actions.

#### Scenario: Clean i18n audio catalog without dead keys
- **WHEN** inspecting the reader localization messages in English and Vietnamese
- **THEN** all defined audio message keys map directly to active player controls, popover search/states, toasts, or progress indicators.

### Requirement: Free-Tier Voice Selection and Polished Presentation

Cloud narration SHALL provide supported Neural2/WaveNet female and male choices for Vietnamese and English inside the unified Engine & Voice popover. Local narration SHALL have no voice picker. The unified Engine & Voice trigger SHALL retain a compact 30–32px control height, rounded shape, and vertical alignment with the Listen button inside the single-row strip.

The compact single-row strip SHALL govern idle presentation across mobile (390px), constrained split-pane containers (~550px), and unconstrained desktop viewports (1440px+), expanding a slim secondary sub-bar only when actively playing, scrubbing (`duration > 0`), loading, or displaying an actionable error with recovery controls. Voice labels inside the trigger SHALL truncate safely (`min-w-0 truncate`) without overflowing narrow containers.

Frontend and backend SHALL enforce English/English and Vietnamese/Vietnamese voice compatibility. Preferences SHALL remain partitioned by language, and incompatible backend voice requests SHALL retain the `VOICE_LANGUAGE_MISMATCH` validation response.

Copy SHALL remain localized, descriptive, and free of hype labels such as "AI Audio" or "Google AI" and lightning-bolt iconography.

Engine and voice selections SHALL respect playback intent. While paused or idle, selection SHALL stop obsolete work and update preferences, voices, and available cached metadata without synthesis or autoplay. While playback is intended, an actual engine change SHALL start the selected narration at the beginning of the slice. Choosing a different voice SHALL not reuse an incompatible checkpoint. An explicit recovery action from an error state SHALL constitute a new playback request.

#### Scenario: Zero layout shift when toggling between Cloud and Device engines
- **WHEN** engine selection changes inside the popover without starting active download/error states
- **THEN** the primary single-row player strip remains fixed at its compact 44–46px height without control collisions or height jumps.

#### Scenario: Voice selector matches Listen button height
- **WHEN** the unified Engine & Voice trigger is visible on the compact primary strip
- **THEN** its trigger retains the compact 30–32px height and vertical alignment of the Listen button.

#### Scenario: Switching to Cloud engine on English slice selects English voice
- **WHEN** a reader with a saved Vietnamese voice chooses Cloud for an English slice
- **THEN** an English voice is selected, never the saved Vietnamese voice.

#### Scenario: Voice preferences persist independently per language
- **WHEN** different English and Vietnamese voices are saved
- **THEN** returning to either language restores its own preference.

#### Scenario: Backend rejects voice ID conflicting with chunk language
- **WHEN** an English slice is requested with a Vietnamese Cloud voice
- **THEN** the backend retains its HTTP 400 `VOICE_LANGUAGE_MISMATCH` response.

#### Scenario: Free-tier voice selection for Vietnamese slice
- **WHEN** Cloud is selected for Vietnamese
- **THEN** the curated Vietnamese female `vi-VN-Neural2-A` and male `vi-VN-Neural2-D` choices remain available inside the popover.

#### Scenario: Free-tier voice selection for English slice
- **WHEN** Cloud is selected for English
- **THEN** the curated English female `en-US-Neural2-F` and male `en-US-Neural2-D` choices remain available inside the popover.

#### Scenario: UI copy and icons avoid buzzwords
- **WHEN** the toolbar is displayed
- **THEN** labels remain descriptive and no hype prefix or lightning-bolt icon is introduced.

#### Scenario: Switching engine mode while paused does not autoplay
- **WHEN** a paused user chooses another engine or voice with no cached audio inside the Engine & Voice popover
- **THEN** preference and voice list update immediately without making a synthesis request, starting a download, or triggering playback.

#### Scenario: Switching engine mode while playing transitions seamlessly
- **WHEN** an actively listening user selects another effective engine inside the Engine & Voice popover
- **THEN** the previous engine stops and the selected engine begins the current slice from the start without slice advancement.

#### Scenario: Switching to Cloud while inactive loads Cloud audio state
- **WHEN** a paused user chooses Cloud
- **THEN** available cached metadata can be presented without playback
- **AND** a cache miss remains idle until the user requests playback.

#### Scenario: Voice selector remains readable and un-truncated on mobile when idle
- **WHEN** the mobile player (390px) is idle with Cloud or System selected
- **THEN** the unified Engine & Voice trigger remains clearly readable with safe truncation boundaries rather than collapsing into an ambiguous tiny stub.

#### Scenario: Dedicated full-width scrubber row on mobile during playback
- **WHEN** narration is loaded or actively playing (`duration > 0`) on mobile (`< 640px`)
- **THEN** the conditional secondary sub-bar renders the full-width seekable timeline and timestamps beneath the primary strip
- **AND** Listen/Pause, unified Engine & Voice trigger, and compact utility controls remain accessible above it.

#### Scenario: Voice selector does not vanish during mobile playback
- **WHEN** Cloud or System playback starts on mobile
- **THEN** the unified Engine & Voice trigger retains usable width and remains visible on the primary strip.

#### Scenario: Desktop single-row layout remains unchanged
- **WHEN** the player is rendered on desktop or inside a constrained split pane
- **THEN** the compact single-row strip remains usable without horizontal clipping, hosting the scrubber inline on desktop whenever narration duration is known.

### Requirement: Multi-Engine Audio Narration Toolbar Layout
The reader audio narration toolbar SHALL render using a compact single-row primary strip (~44–46px idle height) with a conditional active sub-bar that guarantees zero visual element collisions, zero text overlapping, and zero button clipping across mobile (390px), constrained split-pane containers (~550px), and unconstrained desktop viewports (1440px+).
1. **Primary Strip (Compact Single Row)**:
   - The primary Play/Pause button SHALL display an icon and concise localized text on tablet/desktop ("Nghe" / "Listen" when idle or paused; "Tạm dừng" / "Pause" when actively playing), collapsing cleanly to icon-only on narrow `< 36rem` containers.
   - A unified `[Engine · Voice]` popover trigger button SHALL display the resolved/preferred engine badge (`AUTO`, `SYSTEM`, `CLOUD`, or `DEVICE`) and active voice/engine label, opening the floating `Auto | System | Cloud | Device` and voice popover.
   - On desktop viewports (`>= 640px`), when audio duration is known (`duration > 0`), the middle flex track SHALL host the inline seekable slider and timestamp (`currentTime / duration`).
   - Utility controls (icon-only Auto-advance toggle, icon-only Sleep Timer dropdown showing badge/countdown only while active, and Speed cycle button) SHALL be grouped compactly on the right side of the strip.
2. **Conditional Active & Status Sub-Bar**:
   - In idle state without active media/loading/errors, no second row or redundant multi-line `"Using System / Ready"` banner SHALL be rendered.
   - A slim secondary sub-bar SHALL appear dynamically only when at least one active condition holds: mobile (`< 640px`) media playback/seekable state (`duration > 0` or Web Speech active banner), model download / sentence synthesis progress (`status === 'loading'`), or narration failure (`status === 'error'` with optional Cloud fallback recovery button).
3. **Debug Tier Badge Removal**:
   - The internal debug cascade tier badge (`Bậc: {tier}` / `Tier: {tier}`) SHALL NOT be rendered in the DOM or visible user interface.

#### Scenario: Compact single-row bar rendered while idle
- **WHEN** the reader opens an AI-formatted slice before starting playback on either mobile (390px) or desktop (1440px)
- **THEN** only the single ~44–46px primary strip is rendered without a second row or multi-line idle status text.

#### Scenario: Conditional sub-bar appears on mobile during active playback or loading
- **WHEN** the user starts narration or downloads an on-device voice model on mobile (390px), or encounters a playback error on any viewport
- **THEN** the slim secondary sub-bar expands beneath the primary strip to show the seekable slider + `mm:ss / mm:ss` (when `duration > 0`), localized loading progress (`0–100%` or `K/N`), or error text + `"Switch to Cloud"` recovery CTA.

#### Scenario: Audio player rendered inside constrained split-pane container
- **WHEN** the reader is viewed in a constrained container such as the Daily Studio two-pane layout (~550px width)
- **THEN** all primary strip controls and any active sub-bar controls remain fully visible and accessible without horizontal scrollbars, text clipping, or overlapping controls.

#### Scenario: Play button text reflects active playback state
- **WHEN** audio playback starts using either Cloud TTS, On-Device TTS, or Web Speech API
- **THEN** the main play button label dynamically updates to "Tạm dừng" (or "Pause" in English locale) on tablet/desktop viewports, updates its `aria-label` across all viewports, and updates back to "Nghe" (or "Listen") upon pause or completion.
