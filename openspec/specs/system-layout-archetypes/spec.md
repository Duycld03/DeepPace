# System Layout Archetypes Specification

## Purpose
Defines the three canonical system layout archetypes (`StudioLayout`, `MasterDetailLayout`, and `BoardLayout`) that govern page-level view composition across DeepPace, ensuring responsive viewport bounding, slot-based composability, and balanced engineering cockpit density (8/10) on standard 1080p desktop displays without dead black voids or unconstrained single-column stretching.

## Requirements

### Requirement: Studio Layout Archetype
The web frontend SHALL provide a reusable layout component `StudioLayout` (`frontend/components/layout/StudioLayout.vue`) designed for focused learning, drills, and active practice sessions.
1. **Geometry & Viewport Bounding**:
   - The layout container SHALL be bounded to viewport height (`min-h-[calc(100vh-3.5rem)] sm:min-h-[calc(100vh-3.75rem)]`) with zero nested double-scrollbars.
   - The desktop layout SHALL split horizontally into two distinct columns:
     - **Main Action Stage (`#main`)**: Occupies 65% to 70% width (`w-full lg:w-[68%]`) providing a comfortable, centered stage for the primary interactive card, reader slice, or drill challenge.
     - **Telemetry & Context Dock (`#dock`)**: Occupies 30% to 35% width (`hidden lg:flex lg:w-[32%]`) as a dedicated rail for session progress, keyboard shortcut cheatsheets, SM-2 scheduling metrics, and source document context quotes.
2. **Slots & Fallbacks**:
   - The component SHALL expose named slots: `#header` (optional breadcrumb or session controls), `#main` (required primary interaction), `#dock` (required telemetry and auxiliary widgets), and `#footer` (optional sticky bottom actions).
   - On mobile viewports ($< 1024\text{px}$), the main action stage SHALL expand to full width (`w-full`), while dock items SHALL stack below or render as a collapsible bottom drawer.

#### Scenario: Rendering Studio Layout on Desktop 1080p
- **WHEN** an engineer opens a practice session using `StudioLayout` on a 1920x1080 viewport with available width $\ge 1280\text{px}$
- **THEN** the main action stage renders on the left column (68% width), the telemetry dock renders on the right column (32% width), and neither column causes horizontal or vertical page overflow.

#### Scenario: Responsive Fallback on Mobile Screens
- **WHEN** a user accesses a `StudioLayout` page on a mobile screen ($< 1024\text{px}$)
- **THEN** the main interaction stage occupies 100% of the screen width, and the dock elements stack sequentially below the primary stage.

---

### Requirement: Master-Detail Layout Archetype
The web frontend SHALL provide a reusable layout component `MasterDetailLayout` (`frontend/components/layout/MasterDetailLayout.vue`) designed for multi-section settings, user profile management, and account configuration.
1. **Rail & Panel Architecture**:
   - The layout SHALL provide a persistent sub-navigation rail (`w-full md:w-64 shrink-0`) on the left, containing section tabs, category badges, and active state pill indicators.
   - The layout SHALL provide an expansive content panel (`flex-1 min-w-0`) on the right, organizing form fields and settings into responsive multi-column grids rather than long single-column stacks.
2. **Elimination of Side & Bottom Voids**:
   - The layout container SHALL utilize `max-w-7xl` or full-width fluid bounds, eliminating $> 400\text{px}$ horizontal dead margins on 1080p desktop displays.
   - The page hosting a `MasterDetailLayout` SHALL bound the layout to the full available viewport region as a flex column with a resolved height (the page wrapper is a full-height flex column inside the app shell's scrollable `<main>` region), so the layout card's `flex-1` stretches to fill the region and NO empty vertical void appears below the card on 1080p desktop displays.
   - The layout container SHALL NOT be constrained by a narrower fixed cap (such as `max-w-5xl`) that reintroduces horizontal side voids.
3. **Content Anchoring**:
   - Content within the `#content` panel SHALL be anchored to the top-left of the panel; additional sections SHALL append downward within the panel's own scroll region (`overflow-y-auto`) rather than resizing or centering the card.
   - Form fields MAY retain a readable maximum width and SHALL remain left-aligned; any remaining empty space SHALL sit inside the filled card rather than as dead canvas outside it.
4. **Slots**:
   - The component SHALL expose named slots: `#header` (title, description, and status badges), `#nav` (category rail navigation), and `#content` (active settings or configuration surface).
5. **Full-Bleed (Flush) Variant**:
   - The component SHALL support an optional full-bleed mode (a `flush` prop) that drops the card chrome (rounded corners, border, shadow, backdrop blur) and paints the base canvas surface, so the layout fills its container to all four edges when the host page removes its outer padding. The default (non-flush) mode SHALL retain the `glass-card` chrome for other consumers.
   - When rendered full-bleed directly adjacent to the global application sidebar, the layout SHALL remain visually distinct from that sidebar via surface-elevation contrast and/or a hairline divider, so the two navigation columns do not read as a single merged menu.
   - Sub-navigation category icons SHALL be visually distinct from the page/header icon; no icon SHALL be duplicated between the page header and the active category tab.

#### Scenario: Settings Navigation via Master-Detail Layout
- **WHEN** an engineer visits a settings surface using `MasterDetailLayout`
- **THEN** the category rail is pinned on the left with distinct section icons, the active panel displays on the right, and no awkward horizontal empty margins surround the interface.

#### Scenario: No bottom or side void on 1080p desktop
- **WHEN** a user views a `MasterDetailLayout` settings surface (e.g. `/settings`) on a 1920x1080 viewport with content shorter than the viewport
- **THEN** the layout card fills the full available height and width of the content region, its content stays anchored top-left, and no empty vertical void appears below the card and no $> 400\text{px}$ horizontal margin appears beside it.

#### Scenario: Full-bleed settings surface adjacent to the global sidebar
- **WHEN** the settings surface renders in full-bleed (flush) mode on desktop, directly beside the global application sidebar
- **THEN** the surface fills all four edges with no rounded corners or outer padding, and it stays visually separated from the global sidebar (via elevation contrast plus the sidebar's divider) so the two navigation columns remain distinguishable
- **AND** the active category tab icon is not a duplicate of the page header icon

---

### Requirement: Board Layout Archetype
The web frontend SHALL provide a reusable layout component `BoardLayout` (`frontend/components/layout/BoardLayout.vue`) designed for content-dense browsing, notes archives, and document libraries.
1. **Header & Filtering Bar (`#filters`)**:
   - The layout SHALL include a sticky top toolbar supporting full-text search, keyboard shortcut badges (⌘K), horizontal tag filter chips (#Tag), view mode toggles (Grid / List), and primary action triggers.
2. **Auto-Flowing Responsive Grid (`#content`)**:
   - The main surface SHALL arrange items into an auto-flowing grid: 1 column on mobile, 2 columns on tablets/small laptops (`md:grid-cols-2`), and 3 columns on desktop displays (`xl:grid-cols-3 gap-4`).
   - The board grid SHALL evenly distribute cards across the available width without leaving empty vertical voids at the bottom when cards are populated.
3. **Slots**:
   - The component SHALL expose named slots: `#header`, `#filters`, `#content`, and `#pagination`.

#### Scenario: Browsing Saved Notes on Desktop
- **WHEN** a user views a collection of highlights or cards in `BoardLayout` on a desktop viewport ($\ge 1280\text{px}$)
- **THEN** cards are arranged in an auto-flowing 2-or-3 column grid spanning the available container width, with search and tag filters pinned at the top.

### Requirement: Bento Dashboard Layout Archetype
The web frontend SHALL provide a reusable layout component `BentoDashboardLayout` (`frontend/components/layout/BentoDashboardLayout.vue`) specifically designed for multi-widget executive cockpits and command center overviews.
1. **Asymmetric Grid Geometry**:
   - The layout container SHALL span the available desktop viewport (`max-w-7xl mx-auto`) with responsive padding (`px-3.5 sm:px-6 lg:px-8 py-3.5 sm:py-4`).
   - The desktop grid SHALL organize into a 3-column asymmetric layout:
     - **Action Stage (`#left` or `#action-stage`)**: Occupies two columns on large screens (`lg:col-span-2`) to house primary high-priority interactive cards with synchronized vertical spacing.
     - **Telemetry & Cosmos Dock (`#right` or `#telemetry-dock`)**: Occupies one column on large screens (`lg:col-span-1`) for metrics, retention heatmaps, and knowledge graph previews.
2. **Concentric Elevation and Spacing**:
   - The layout container SHALL eliminate internal dead margins between tiles, maintaining uniform gap spacing (`gap-3.5 sm:gap-4`) and equalizing vertical column boundaries.
3. **Slots**:
   - The component SHALL expose named slots: `#header` (orientation banner and greeting), `#action-stage` (primary action tiles), `#telemetry-dock` (metrics, consistency, and graph widgets), and `#footer` (optional bottom status).

#### Scenario: Rendering Bento Dashboard on Desktop Viewport
- **WHEN** an authenticated user opens an executive dashboard using `BentoDashboardLayout` on a 1920x1080 display
- **THEN** the layout renders a top orientation banner across full width, two columns of primary action tiles on the left, and one column of telemetry widgets on the right, with zero awkward horizontal dead space inside card bodies.

#### Scenario: Responsive Mobile Stacking
- **WHEN** a user accesses a `BentoDashboardLayout` on a mobile viewport ($< 1024\text{px}$)
- **THEN** all Bento tiles automatically collapse into a single vertical column arranged by priority, preserving full touch targets and zero horizontal overflow.

---

### Requirement: Unboxed Direct-Canvas Catalog Browsing Standard
The system SHALL standardize catalog and content browsing surfaces (`library.vue`, `review.vue` Tab 2: Deck Management, and `insights.vue`) on the **Unboxed Direct-Canvas Layout Archetype**, prohibiting monolithic outer wrapper cards (`BoardLayout` or giant enclosing `glass-card`) that produce double-card nesting. Functional tiers (Header/Bento stats, Filter bars, Auto-flowing 3-column grids, and Pagination) MUST sit directly on the page background canvas (`bg-slate-50 dark:bg-canvas`) within a consistent container (`max-w-7xl mx-auto`).

#### Scenario: Desktop 1080p unboxed catalog grid distribution
- **WHEN** a user accesses the library or review deck management page on a desktop viewport ($W \ge 1280\text{px}$)
- **THEN** content cards MUST distribute across a 3-column responsive auto-flowing grid (`xl:grid-cols-3 gap-4`) sitting directly on the canvas without an outer enclosing card container or nested vertical scrollbars.

#### Scenario: Mobile and tablet responsive degradation
- **WHEN** a user views an unboxed catalog browsing surface on tablet ($768\text{px} \le W < 1280\text{px}$) or mobile ($W < 768\text{px}$)
- **THEN** the grid MUST automatically collapse to 2 columns on tablet and 1 column on mobile without clipping content cards.

### Requirement: Finalized Preview UI Micro-Component Parity
The system SHALL implement production components for Phase 1 catalog surfaces matching the structural, typographical, and density specifications finalized and verified in the Playground Preview UI (`playground/temp.vue`):
1. **Book Cards (`library.vue`)**: MUST feature `p-5 rounded-2xl` hairline borders, category badge, slice bookmark counter with Bookmark icon, title, author/source URL, status pill, progress bar, format badge, and compact reading action button with `GraduationCap` icon.
2. **Flashcard Inventory Cards (`FlashcardBentoCard.vue`)**: MUST feature `p-4 rounded-xl` hairline borders, urgency badge (`Due Today` / `Mastered` / `Learning`), SM-2 algorithm metrics (`EF: x.xx • Interval: xd`), bold question, 2-line answer preview (`line-clamp-2`), source citation, and compact action controls (`Details →`, Edit, Reset, Delete).
3. **Bento Stat Cards (`FlashcardHeroCard.vue`, `MasteryGaugeCard.vue`, `ReviewForecastChart.vue`)**: MUST feature unified `min-h-[190px]` vertical rhythm, gradient hero styling with high-contrast white CTA button, semi-circular SVG mastery gauge, and 7-day mini bar chart with tooltips.

#### Scenario: Rendering flashcard inventory cards in deck management
- **WHEN** the user views flashcards in Deck Management (`review.vue` Tab 2)
- **THEN** each card MUST render with the compact, hairline-bordered layout showing urgency badge, SM-2 metrics, 2-line answer summary, and source attribution without large collapsible accordion wrappers.

### Requirement: Phase 1 Bilingual i18n Completeness & Zero Hardcoded Strings
Every user-facing label, status, counter, unit, and empty state across Phase 1 catalog browsing surfaces MUST be resolved via `$t` through comprehensive translation dictionaries in `frontend/i18n/locales/en.json` and `frontend/i18n/locales/vi.json`. Hardcoded language literals (e.g. `'In Progress'`, `'Ready'`, `'Completed'`, `'Processing'`, `'Loading flashcard library...'`, `'min'`, `'Lát cắt'`) are strictly prohibited.

#### Scenario: Switching locales on book progress status
- **WHEN** the user switches the active locale between English (`en`) and Vietnamese (`vi`)
- **THEN** book reading statuses MUST reactively display localized equivalents (e.g. "In Progress" in English vs "Đang đọc" in Vietnamese, and "Slice 8/23 (35%)" in English vs "Lát cắt 8/23 (35%)" in Vietnamese).

#### Scenario: Switching locales on flashcard urgency and time estimates
- **WHEN** the user views the review deck in Vietnamese
- **THEN** urgency badges MUST display "Đến Hạn Hôm Nay" / "Đã Thuộc" / "Đang Rèn Luyện", and the time estimate MUST display "phút" rather than "min".

### Requirement: Bilingual Action Button Density Invariant
Action buttons, tags, and badge indicators within catalog cards and filter toolbars MUST specify `whitespace-nowrap shrink-0` and hairline border styling (`border-slate-200/80 dark:border-white/[0.08]`) to prevent text wrapping and visual collisions across both English and Vietnamese locales.

#### Scenario: Viewing bilingual button labels
- **WHEN** switching between English and Vietnamese locales on any catalog surface
- **THEN** action buttons (such as "Continue Reading" / "Đọc tiếp" and "Import Document" / "Nhập tài liệu") MUST maintain single-line layout without label wrapping.

### Requirement: StudioLayout Interactive Practice Geometry Invariant
Interactive practice surfaces (`quiz.vue` Arena mode and `review.vue` Tab 1 Flashcard Session) SHALL implement the `StudioLayout` archetype (`StudioLayout.vue`), enforcing balanced engineering density (8/10) on standard 1080p desktop viewports ($W \ge 1280\text{px}$):
1. **Action Stage (`#main`)**: Occupies 65% to 70% width (`lg:w-[68%]`), providing a centered, comfortable stage bounded vertically to prevent bottom fold collisions.
2. **Telemetry Dock (`#dock`)**: Occupies 30% to 35% width (`lg:w-[32%]`), housing live session telemetry (countdown timers, progress meters, SM-2 readouts, keyboard shortcuts) without competing with the primary interaction.
3. **Zero Layout Shifts**: Answering state transitions (question selection, flipping card, answer grading) MUST NOT cause height bouncing, font weight shifts, or page scroll jumping.
4. **Mobile Responsive Degradation**: On mobile screens ($< 1024\text{px}$), the main action stage SHALL occupy 100% width, with telemetry dock elements stacking sequentially below or into a collapsible bottom drawer.

#### Scenario: Desktop 1080p StudioLayout practice distribution
- **WHEN** an engineer begins an interactive quiz or flashcard session on desktop ($W \ge 1280\text{px}$)
- **THEN** the question/flashcard action stage renders in `#main` (68% width), the telemetry dock renders in `#dock` (32% width), and neither column causes window scroll jumping or viewport overflow.

#### Scenario: Mobile viewport responsiveness
- **WHEN** an engineer uses interactive practice on a mobile screen ($< 1024\text{px}$)
- **THEN** the primary interaction fills 100% screen width and telemetry docks collapse cleanly below without clipping option choices or action buttons.

### Requirement: Canvas Layout Archetype
The web frontend SHALL define the `CanvasLayout` archetype for full-bleed exploratory and interactive spatial surfaces (such as the Knowledge Graph Explorer and Roadmap Mindmap Canvas):

1. **Geometry & Viewport Bounding**:
   - The canvas container SHALL utilize dynamic viewport units (`h-[calc(100dvh-4rem)]` or responsive height bounds) to prevent viewport clipping and double scrollbars when browser bars auto-hide on mobile devices.
   - The primary canvas rendering layer SHALL occupy 100% width and height (`w-full h-full relative overflow-hidden select-none`).
2. **Floating HUD Layer Architecture**:
   - Floating control decks (search inputs, zoom/fit controls, filter pills, mode switches) SHALL be anchored using standard z-index layers:
     - `z-10`: Background canvas watermarks and locator minimaps.
     - `z-20`: Floating HUD control bars and legend decks, utilizing `pointer-events-none` on container wrappers and `pointer-events-auto` on interactive button pods.
     - `z-30`: Loading and error state overlays with backdrop blur.
     - `z-40`: Responsive slide-over detail inspection drawers.
     - `z-50`: Top-level modal dialogs and dropdown menus.
3. **Responsive Inspection Docking**:
   - On desktop viewports (>= 768px), node and milestone telemetry SHALL render as a slide-over panel anchored to the right edge (`w-80 md:w-96`), preserving unobstructed view of the central canvas nodes.
   - On mobile viewports (< 768px), telemetry SHALL render as a bottom-sheet drawer with safe-area padding and drag-dismiss/touch-dismiss gestures.

#### Scenario: User navigates interactive canvas on desktop
- **WHEN** user interacts with a canvas surface adhering to the `CanvasLayout` archetype
- **THEN** floating HUD control bars remain accessible without overlapping central canvas nodes
- **AND** panning or zooming within the canvas does not trigger parent page scrolling.

#### Scenario: Mobile viewport drawer inspection
- **WHEN** user selects a node or card on a mobile screen (< 768px)
- **THEN** the inspect panel renders as an elevated bottom-sheet drawer
- **AND** floating legend or minimap widgets yield visual priority to the drawer without collisions.

### Requirement: Master-Detail Layout Archetype Standards
The web frontend SHALL formalize the `MasterDetailLayout` archetype (`MasterDetailLayout.vue`) for multi-category configuration and settings surfaces (e.g., `settings.vue`, account management):

1. **Sub-Navigation Rail (`#nav`)**:
   - On desktop viewports ($\ge 768\text{px}$), the sub-navigation rail SHALL render as a dedicated left sidebar (`md:w-64 shrink-0`) containing category navigation items with icons, title, and active pill styling (`bg-brand-500/10 text-brand-600 dark:text-brand-400 font-bold`).
   - The rail SHALL be visually separated from the content panel by a subtle hairline border (`border-slate-200 dark:border-white/[0.08]`).
2. **Expansive Content Panel (`#content`)**:
   - The main content panel SHALL occupy the remaining viewport width (`flex-1 min-w-0`), rendering structured form sections, input fields, and action buttons without cramped widths or dead horizontal margins.
   - Form fields SHALL utilize responsive 1-column or 2-column grid layouts with consistent vertical rhythm (`space-y-6`).
3. **Mobile Responsive Degradation**:
   - On mobile viewports ($< 768\text{px}$), the sub-navigation rail SHALL stack horizontally as top segmented category pills or a scrollable category tab bar, allowing full-width presentation of settings controls below.

#### Scenario: User navigates settings tabs on desktop
- **GIVEN** an authenticated user is on the `/settings` page on a desktop viewport ($\ge 768\text{px}$)
- **WHEN** user clicks on a category in the left navigation rail (e.g., "Notifications" or "Security")
- **THEN** the active tab updates smoothly without full page reloads
- **AND** the content panel displays the selected section's configuration controls with expansive horizontal width.

#### Scenario: Mobile viewport responsive adaptation
- **WHEN** user views `/settings` on a mobile screen (< 768px)
- **THEN** the category rail presents as a compact horizontal tab bar at the top
- **AND** the settings form fields span 100% of the screen width with comfortable touch padding.

### Requirement: Global Navigation Chrome & Header Elevation Standards
On learner routes, the global application shell components (`AppHeader.vue`, `AppSidebar.vue`) SHALL adhere to unified studio density and elevation specifications:

1. **Header Chrome (`AppHeader.vue`)**:
   - SHALL maintain a fixed compact height (`h-14 sm:h-15`) with glassmorphic backdrop blur (`bg-white/95 dark:bg-canvas/80 backdrop-blur-md`).
   - SHALL provide compact telemetry badges: Streak counter with flame badge, Quick Search trigger (`⌘K`), Theme switch, Locale selector, and user account dropdown.
   - Mobile navigation drawer SHALL slide in smoothly with safe area inset padding and backdrop dimming, closing automatically on route navigation or `Escape` key press.
2. **Sidebar Chrome (`AppSidebar.vue`)**:
   - SHALL render on desktop ($\ge 768\text{px}$) with standard width `w-64`, grouped section headers (`nav.group_learn`, `nav.group_knowledge`, `nav.group_system`), and active route indicators with high-contrast text and violet glow pills.
   - Navigation links SHALL enforce `whitespace-nowrap shrink-0` across English and Vietnamese locales.

#### Scenario: Global header rendering across viewports
- **WHEN** a user navigates across learner pages on desktop or mobile
- **THEN** `AppHeader.vue` remains pinned at the top with hairline border and glassmorphic backdrop
- **AND** interactive controls (Search, Theme, Language, Profile) remain accessible without layout jitter.

#### Scenario: Administrator navigation is isolated
- **WHEN** an authorized administrator visits `/admin` or `/admin/catalog`
- **THEN** the dedicated administrator shell replaces learner navigation and telemetry
- **AND** shared design tokens and standardized page archetypes remain in use.

---

### Requirement: Design System Showcase Header and Section Architecture
The `/showcase` page SHALL provide a top-level standardized page header banner and organized section architecture matching the platform layout archetype standards:

1. **Standardized Page Header Banner**:
   - **Left**: Icon badge (`w-10 h-10 rounded-2xl bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20`) rendering `<Component class="w-5 h-5 sm:w-6 sm:h-6" :stroke-width="1.5" />`, primary title (`$t('showcase.title')`), and subtitle (`$t('showcase.subtitle')`).
   - **Right**: Responsive quick-jump navigation pills enclosed in a refined container, linking to key showcase sections (Primitives, SM-2 Assessment, Retention Metrics, Layout Archetypes, Feedback, Iconography).
   - **Container Bound**: Enforces `max-w-7xl mx-auto space-y-8 px-4 sm:px-6 py-6`, standardizing outer margins across all viewport sizes.

2. **Bilingual Completeness**:
   - All section headers, descriptions, sample card content, and anchor controls SHALL resolve through `$t('showcase.*')` in `frontend/i18n/locales/en.json` and `frontend/i18n/locales/vi.json`, prohibiting hardcoded UI strings.

#### Scenario: User navigates showcase using header quick-jump pills
- **WHEN** an engineer visits `/showcase` on desktop or mobile
- **THEN** the standardized page header renders with the Component icon badge, title, subtitle, and anchor pills
- **AND** clicking an anchor pill smoothly scrolls the viewport to the targeted showcase section.

---

### Requirement: Production Micro-Component Showcase Coverage
The `/showcase` page SHALL provide interactive demonstrations of production micro-components used across the core platform:

1. **Base Pagination (`BasePagination.vue`)**:
   - SHALL render interactive pagination with 1-based indexing, active page pill, previous/next chevron buttons, and total item summary.
   - SHALL update active page state reactively upon button interaction and emit `@change` events.
   - SHALL demonstrate both compact and verbose summary configurations (`showSummary`, `showItemSummary`).

2. **SM-2 Assessment & Recall Buttons (`Sm2GradingButtons.vue`)**:
   - SHALL render all four SM-2 rating buttons: `Again` (Score 1, Rose), `Hard` (Score 3, Amber), `Good` (Score 4, Sky), and `Easy` (Score 5, Brand).
   - SHALL display keyboard shortcut tags (`[1]`, `[2]`, `[3]`, `[4]`) and localized interval descriptions.
   - SHALL emit `@grade` with the corresponding score upon click and surface interactive user feedback.

3. **Flashcard Inventory Cards (`FlashcardBentoCard.vue`)**:
   - SHALL render flashcard cards demonstrating all three urgency tiers (`Due Today`, `Learning`, `Mastered`).
   - SHALL display SM-2 metrics (`EF: x.xx • Interval: xd`), question text, 2-line answer preview, source citations, and action controls.

4. **Retention Analytics Bento Suite**:
   - SHALL showcase the production retention analytics cards: `MasteryGaugeCard`, `ReviewForecastChart`, `AtRiskLeechCard`, `SourceChannelRetentionCard`, and `EaseFactorDistributionCard`.
   - Cards SHALL organize into responsive bento grid rows matching the visual rhythm of the `/review` analytics hub.

#### Scenario: Interacting with BasePagination in showcase
- **WHEN** a user clicks page 3 or the next-chevron in the BasePagination showcase block
- **THEN** the pagination component emits `@change` with page 3 and updates its active state display without page reload.

#### Scenario: Testing SM-2 grading buttons in showcase
- **WHEN** a user clicks the "Easy" button or presses key "4"
- **THEN** the button triggers the grade event with score 5 and displays an interactive confirmation toast or banner.

---

### Requirement: Complete Layout Archetypes Demonstration
The `LayoutArchetypesShowcase` component and production dashboards SHALL demonstrate the `BentoDashboardLayout` with balanced engineering telemetry density and natural column flow:

1. **Four-Way Archetype Switcher**:
   - The archetype selector SHALL provide tabs for: `StudioLayout` (Flashcards Studio), `MasterDetailLayout` (Settings Master-Detail), `BoardLayout` (Notes Board), and `BentoDashboardLayout` (Executive Bento Dashboard).

2. **Bento Dashboard Layout Archetype Demo & Independent Column Flow**:
   - SHALL render `BentoDashboardLayout` with:
     - Header slot with greeting and status.
     - Action Stage (`#action-stage`) occupying 2 columns on desktop (`lg:col-span-2`) displaying primary practice cards.
     - Telemetry Dock (`#telemetry-dock`) occupying 1 column on desktop (`lg:col-span-1`) displaying consistency metrics and telemetry cards.
   - Both columns SHALL arrange their respective child cards as independent vertical flex stacks (`flex flex-col justify-start`) with consistent gap spacing (`gap-3.5 sm:gap-4`), prohibiting rigid multi-row subgrid stretching that introduces empty vertical voids inside compact telemetry cards.
   - SHALL automatically collapse into a single vertical column on tablet and mobile viewports (< 1024px) without horizontal overflow.

3. **Telemetry Dock Metric Density & Bottom Alignment**:
   - The Telemetry Dock SHALL present complementary metrics without artificial padding:
     - **Practice Streak Card**: SHALL display streak counter, SM-2 retention context, and daily time goal progress in a compact container without vertical stretching.
     - **Knowledge Radar Card**: SHALL display graph constellation metrics via a balanced 2x2 metric grid (Connected Concepts, Active Relations, Cards Due Today, Mastered Cards) and a direct navigation trigger to the 3D Cosmos view.
   - The combined natural height of the Telemetry Dock cards SHALL match the total height of the Action Stage cards, aligning flush at the bottom boundary on 1080p desktop viewports.

#### Scenario: Switching to Bento Dashboard archetype in showcase
- **WHEN** a user selects "Bento Dashboard" in the layout archetypes switcher
- **THEN** the view renders the live `BentoDashboardLayout` with a 2-column action stage and 1-column telemetry dock on desktop viewports.

#### Scenario: Telemetry cards maintain natural density without vertical void
- **WHEN** an engineer views the Home Bento Dashboard on a 1920x1080 desktop display
- **THEN** the Practice Streak Card renders in a compact format without an internal empty void
- **AND** the Knowledge Radar Card renders a 2x2 quick-stats grid displaying concepts, relations, due cards, and mastered count
- **AND** the bottom border of the Knowledge Radar Card aligns flush with the bottom border of the adjacent practice cards.

#### Scenario: Mobile viewport responsiveness
- **WHEN** a user views the Bento Dashboard on a mobile display ($< 1024\text{px}$)
- **THEN** the Action Stage and Telemetry Dock stack sequentially in a single column
- **AND** all cards preserve their full informational density with zero horizontal overflow.


### Requirement: Administrator shell design continuity
The administrator shell SHALL reuse DeepPace semantic colors, canvas and glass surfaces, typography, iconography and accessible shared components. It SHALL host the existing StudioLayout for login, BentoDashboardLayout for overview and MasterDetailLayout for catalog. Native selects, browser dialogs and an independent admin theme SHALL NOT be introduced.

#### Scenario: Administrator changes locale and theme
- **WHEN** an administrator changes English/Vietnamese locale or light/dark theme
- **THEN** login, dashboard, navigation and catalog follow the existing DeepPace theme and translated labels
- **AND** shared learner components retain their existing behavior.
