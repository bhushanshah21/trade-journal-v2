# Plan: ui-restyle

Status: draft for review. No application code is written until this plan is approved.
Depends on: `ui-fixes` (the 10 fixes from the screenshot review, being built on `feature/ui-fixes`). Build this on `feature/ui-restyle`, branched from `main` after `feature/ui-fixes` is merged. It comes before `dashboard` and `pnl-calendar`, so both are built with the new look.

## Goal
Make TradeJournal look like a modern trading dashboard and make it easier to use, without changing the stack or what any page does. The app stays a .NET 10 Blazor Web App on MudBlazor with the same pages, routes, components, data and server rules. What changes is the theme (colours in light and dark, type, spacing, corners, depth), the app shell (navigation, top bar, user menu), and how each page arranges what it already shows: a page header, grouped stat tiles, clean dense tables, tidy filter bars, consistent dialogs, and layouts that work at phone width. A handful of small shared display components keeps every page consistent and gives the dashboard and P&L calendar ready-made building blocks.

## Design sources
- **UI UX Pro Max** (the open-source Claude Code skill `nextlevelbuilder/ui-ux-pro-max-skill`, MIT). Its data files and rules were read directly; its search script was not run, and the skill is not added to this repo (see Out of scope). What this plan takes from it:
  - Product profile **"Financial Dashboard"** (keywords portfolio, trading, pnl): style "Data-Dense Dashboard" with "Minimalism & Swiss Style"; colour mood "dark background, red/green indicators, trust blue"; "high contrast, accuracy paramount"; anti-patterns "light mode as the only default", "slow rendering", "ornate design", "AI purple/pink gradients" (from the Fintech rule).
  - Its Financial Dashboard palette (slate neutrals, background `#020617`, card `#0E1223`, muted text `#94A3B8`, border `#334155`, green `#22C55E`, red `#EF4444`), used as the base for the dark theme below.
  - "Data-Dense Dashboard" style: KPI row on top, 12-column grid, 8 to 16px gaps, compact cards, sticky table headers, hover tooltips, loading states. "Bento" card grids are rejected by the skill for dense tables and real-time data, so they are used only for tile groups.
  - Type pairing "Minimal Swiss" (Inter only, weight variations) recommended for dashboards and admin panels, and "Modern Dark Cinema" (Inter) listed for fintech and trading.
  - Priority rules 1 to 10: contrast 4.5:1 for text in both themes (3:1 only for large text and non-text UI), visible focus, labelled icon buttons, 44×44px touch targets on touch screens, no horizontal page scroll, checks at 375, 768, 1024 and 1440px, base text at least 12px, semantic colour tokens instead of raw hex in components, reduced motion respected, visible labels and errors next to the field, predictable navigation, legends and tooltips on charts, and colour never the only signal.
  - Chart guidance: line or area for trends over time (the equity curves), bars for category comparisons and distributions (R distribution, breakdowns), bullet or progress for a figure against a limit (risk used), heat map for calendar intensity (P&L calendar later).
  - The skill has no trading-specific rules, so trading conventions below (green up, red down, signed numbers, R multiples, tabular figures) come from common trading dashboard practice.
- **The 90 screenshots** of every current screen in light, dark, hide-$, phone and admin views, and the 10 issues found in them (being fixed by `ui-fixes`).
- The existing plans, in particular `dashboard.md` and `pnl-calendar.md`, whose UI sections will use the components this plan adds.

## Assumptions and out of scope
Decisions already made: keep .NET 10, Blazor interactive server and MudBlazor 9 (currently 9.15.0); change style only; the 10 `ui-fixes` issues are fixed first, on their own branch, and this plan builds on that work instead of redoing it.

How this relates to the other UI work:
- **`ui-fixes` owns behaviour and correctness**: phone-width overflow, the trades table overflowing its card, days to expiration, number formats (money with currency code, R with 2 decimals, no seconds, ISO dates for contracts), stats page layout bugs, journal card width, filter control heights, the auto style label, closed-trade figures, duplicate errors, red Delete buttons, snackbar position and the default portfolio. This plan keeps all of that, reuses its format helpers, and adds a check (criterion 24) that none of it regresses. Where this plan restyles the same screen, it changes how it looks, not the rules `ui-fixes` put in.
- **`dashboard` owns the new home page's content and logic.** This plan does not build the dashboard. It gives the dashboard its tokens and the shared components (`PageHeader`, `StatTile`, `SectionCard`, `PnlText`, `StatusChip`, `EmptyState`), and restyles today's home page only lightly, because the dashboard replaces it. The dashboard's UI section should use these components when it is built; its domain, application and acceptance criteria are unchanged.
- **`pnl-calendar`** uses the same tokens for its day colours (profit, loss, neutral, mixed) so the calendar matches the rest of the app.

Defaults chosen for this plan (change any of them in review):
- **Visual direction: "clean data dashboard".** Slate neutrals, one trust blue accent, green for profit and red for loss, flat surfaces with thin borders instead of drop shadows, rounded corners, compact spacing, sentence case everywhere (no all-caps buttons or tabs). No gradients, glass effects or decorative images.
- **Theme mode follows the device on first visit and remembers the user's choice.** The skill recommends dark by default for financial dashboards; following the device gives dark to anyone whose computer or phone is set to dark, and light to the rest. The choice (Light, Dark, Device) is kept in the browser's local storage, not on the server, so it needs no migration and no audit. It applies to the signed-in pages and the sign-in pages alike.
- **Font: Inter**, self-hosted from `wwwroot/fonts` (variable font, SIL Open Font License), replacing the Roboto link to Google Fonts, so no font request leaves the app. All numbers use tabular figures (`font-variant-numeric: tabular-nums`) so columns line up.
- **Density: compact.** 14px body text, 13px table text (never below 12px), 40px tall inputs and buttons on desktop, 44px on touch screens, 44px table rows, 8px spacing grid.
- **Numbers read the same way everywhere**: profit in green with a `+` sign and an up arrow, loss in red with a `−` sign and a down arrow, zero in the default text colour; R as `+2.02R`; percentages as `+6.58%`. Colour is never the only signal. The wording and decimals come from the `ui-fixes` format helpers.
- **Navigation: a left sidebar grouped into sections**: Overview (Home, later Dashboard and Calendar), Trading (Trades, Journal, Stats), Setup (Portfolios, Labels, Settings) and Admin (Users, App settings, Audit trail, admins only). Account, theme and Sign out move into a user menu at the top right. On wide screens the sidebar can collapse to icons only (its state is remembered in local storage); on tablets and phones it opens over the page and closes after a tap.
- **Top bar**: the page's own header moves into the content area; the top bar holds the menu button, the app name and logo mark, a "New trade" button (signed-in users), an "Amounts hidden" chip when hide $ is on (it links to Settings; it is an indicator, not a new toggle), and the user menu.
- **Page header on every page**: title, a one-line description or breadcrumb for detail pages (for example "Trades / AAPL"), and the page's actions on the right. On phones the actions move under the title, and the less used ones go into a "More" menu.
- **Stat tiles are grouped** instead of one long run of equal boxes: on the trade page, Result (net P&L, P&L %, R, account %), Position (open shares or contracts, avg entry, avg exit, holding time), Risk (initial risk, risk %, size %, active stop) and Costs (gross P&L, fees). Tiles show the label, the value, and where useful a small secondary line.
- **Tables**: dense MudDataGrid and MudTable with a sticky header, no outer shadow, hover highlight, right-aligned numbers, the symbol as the first column in bold, status as a small chip, tags limited to two chips plus "+N" with the rest in a tooltip. Columns that matter less (for example Style, Avg exit) can be hidden at narrower widths; `ui-fixes` decides which columns fit, and this plan only styles them.
- **Phone width**: lists become stacked rows (symbol, status chip, P&L and R on the first line; dates and portfolio on the second) instead of a scrolling table, filters fold into a "Filters" button that opens a panel with a count of active filters, and dialogs open full screen.
- **Charts stay MudChart.** They get the theme's colours, lighter grid lines, axis labels in the muted text colour, and profit and loss colours for bars on either side of zero. No new chart library.
- **Icons stay Material icons** (MudBlazor's set), in the outlined or rounded style, used consistently. No emoji as icons.
- **Motion**: short transitions only (150 to 200ms on hover, focus and drawer), none when the device asks for reduced motion. No number animations.

Out of scope: any change to what a page computes, stores or allows; new pages or features (the dashboard, the P&L calendar, a hide-$ toggle in the top bar, keyboard shortcuts, a command palette); a new chart or component library, Tailwind or any other CSS framework; live prices or real-time updates (the skill's "real-time" rule doesn't apply yet); user-chosen accent colours or themes; storing the theme choice on the server; vendoring the UI UX Pro Max skill into `.claude/skills` for the agents (it can be added later if wanted, as its own change); the admin audit viewer's JSON layout beyond spacing and type.

## Domain changes
None. No entities, value objects or invariants change.

## Application changes
None. No commands, queries, DTOs, validators or authorization checks change. Pages keep calling the same queries and commands and receive the same DTOs.

## Infrastructure changes
None: no EF configuration, migration, index or audit change.
- **Audit coverage: not affected.** Nothing new is stored on the server. The theme choice and the sidebar's collapsed state live in the browser's local storage, are not user data the server knows about, and so are not audited. Every change a user can make on a restyled page goes through the same audited commands as today.

## UI changes

### Theme and tokens (`Components/Layout/AppTheme.cs`, `wwwroot/app.css`)
- `MudTheme` with both palettes. Values are the starting point; the contrast test (criterion 3) has the final say.

| Token | Light | Dark |
|---|---|---|
| Background | `#F8FAFC` | `#020617` |
| Surface (cards, tables, dialogs) | `#FFFFFF` | `#0E1223` |
| Surface raised (hover, menus) | `#F1F5F9` | `#1A1E2F` |
| Lines and dividers | `#E2E8F0` | `#1E293B` (inputs `#334155`) |
| Text primary | `#0F172A` | `#F8FAFC` |
| Text secondary | `#475569` | `#94A3B8` |
| Primary (trust blue) | `#2563EB` | `#60A5FA` |
| Profit (Success) | `#15803D` | `#22C55E` |
| Loss (Error) | `#DC2626` | `#F87171` |
| Warning (past expiration, no stop) | `#B45309` | `#FBBF24` |
| Info (planned status) | `#0369A1` | `#38BDF8` |
| Secondary (neutral actions) | `#475569` | `#94A3B8` |

  The purple secondary goes, following the skill's "no AI purple" rule for finance. Profit green is a shade darker in light mode than the skill's `#22C55E`, because that green on white is below 4.5:1 for text.
- App bar and drawer use the surface colour with a bottom or right border, in both themes (today the light app bar is near black).
- `LayoutProperties`: default border radius 10px for cards and dialogs, 8px for inputs, buttons and chips; drawer 248px wide, 64px when collapsed to icons; app bar 56px.
- `Typography`: Inter for everything; page title 24px semibold, section title 16px semibold, tile value 22px semibold with tabular figures, tile label 12px medium in the secondary text colour, body 14px, table 13px, caption 12px; buttons and tabs in sentence case (`TextTransform = "none"`), medium weight.
- Shadows: cards and tables are flat with a 1px border; only menus, popovers and dialogs keep a soft shadow.
- `app.css`: `@font-face` for Inter; `tabular-nums` on tables, tiles and any `.tj-num`; a visible 2px primary focus ring on every focusable element (`:focus-visible`), never removed; `prefers-reduced-motion` turns transitions off; thin themed scrollbars inside tables; helper classes for profit, loss and neutral text that read the palette's CSS variables (`--mud-palette-success` and so on), so no component uses a raw hex colour. The leftover Bootstrap rules from the template (`.form-floating`, `.darker-border-checkbox`) are removed if nothing uses them.
- `App.razor`: the Google Fonts Roboto link is replaced by the self-hosted font; a `meta name="theme-color"` per mode.

### Theme mode
- `MainLayout` and `AccountLayout` read the saved choice from local storage (`app.js`) on first render; with none saved, they use `MudThemeProvider`'s device preference and follow it when it changes.
- The user menu has Light, Dark and Device. Choosing one saves it and applies it at once.
- No server call and no setting row: the existing per-user Settings page is unchanged.

### App shell (`MainLayout.razor`, `NavMenu.razor`, `AccountLayout.razor`)
- Sidebar sections and items as under Assumptions, with the current page highlighted by a filled background and the primary colour. Labels (`/journal/labels`) gets its own nav item under Setup instead of being reachable only from the journal; the route doesn't change.
- Sidebar variants: wide screens (≥1280px) persistent with a collapse button; 960 to 1279px collapsed to icons by default with tooltips; below 960px a temporary drawer over the page that closes when a link is tapped.
- Top bar as under Assumptions. The user menu shows the email, Account, the theme choice and Sign out (the Sign out form post stays as today).
- Snackbars at the bottom right on wide screens and bottom centre on phones, above nothing important (keeps the `ui-fixes` fix for the Sign out overlap).
- Content area: `MaxWidth.ExtraLarge` stays, with 24px padding on desktop and 16px on phones.
- `AccountLayout` (sign in, register, account pages): a centred card, 400px wide on desktop and full width on phones, with the logo mark, on the background colour.

### Shared display components (`Components/Shared/Ui/`)
Small wrappers around MudBlazor components so every page looks the same. They only display what they are given; none calls a query or decides what is hidden.
- `PageHeader`: `Title`, optional `Subtitle` or breadcrumb items, an `Actions` fragment; stacks on phones.
- `SectionCard`: an outlined `MudPaper` with a title, optional actions and optional dense mode; replaces the ad hoc `MudPaper Class="pa-4"` blocks.
- `StatTile`: `Label`, `Value` (string already formatted), optional `Secondary`, optional `Tone` (profit, loss, neutral, warning), optional `Icon`, optional `Href`, and `Hidden` (shows "Hidden" with an eye-off icon). Used by the trade page, stats, the current home summary, portfolios, and later the dashboard.
- `StatTileGroup`: a titled group of tiles in a responsive grid (4 per row on wide screens, 2 on tablets and phones).
- `PnlText`: a formatted figure with its sign, arrow icon and profit or loss colour, or "Hidden"; an `aria-label` reads it as words ("profit 208.00 US dollars").
- `StatusChip`: Planned, Open, Closed, Expired and so on, with one colour per status from the palette, plus the "Past expiration" and "No stop" warning chips.
- `EmptyState`: icon, title, one line of text and a primary action; replaces the plain text empty messages.
- `LabelChips`: up to two tag or mistake chips plus "+N" with a tooltip listing the rest.
- `FilterPanel` layout for `JournalFilterBar`: the first row of main filters always visible, "More filters" for the rest, a row of active filter chips with a clear button for each, and on phones everything behind a "Filters (N)" button. The filters, their URL keys and the "Same filter in" links don't change.

### Page by page: before and after
- **Sign in, register, not found, forbidden, error** (01 to 04, 19, 20). Before: a plain form on a bare page under a black bar. After: the centred card on the themed background with the logo mark, field errors under each field (as today), a full-width primary button, and friendly 404 and 403 pages using `EmptyState`.
- **Home** (10, 50, 86). Before: a welcome line and four boxes on an empty page. After: `PageHeader` with the greeting, the month tiles as a `StatTileGroup`, and the quick links as buttons. Kept small on purpose: the dashboard replaces this page.
- **Portfolios** (11, 21 to 23, 51 to 53). Before: a plain grid and dialogs. After: `PageHeader` with New portfolio; a card per portfolio in a grid showing name, currency, starting balance ("Hidden" when hidden) and trade count, with Edit and Delete in a menu; "Show deleted" shows deleted ones faded with a "Deleted" chip; the empty state offers "Create your first portfolio". The grid view stays available on wide screens if the developer finds cards don't fit the existing columns; either way the same data and actions.
- **Trades list** (12, 54 to 59, 87, 93). Before: a tall filter block with mismatched controls and a wide table with stacked tags. After: `PageHeader` (title, trade count, New trade, Show DTE and Show deleted as a compact options menu), the `FilterPanel`, and a dense table: bold symbol with the option contract underneath in secondary text, status chip, direction as a small "Long" or "Short" label with an arrow, `LabelChips`, right-aligned numbers, P&L $ and P&L % with `PnlText`, R. On phones, stacked rows. Empty and "no match" states use `EmptyState` with "Clear filters".
- **New trade** (13, 29, 30, 30b, 41, m07). Before: one long form. After: the same fields in `SectionCard` groups (Trade: portfolio, instrument, symbol or contract, direction, style, setup; Plan: planned entry, stop, targets; Notes and labels), two columns on wide screens and one on phones, a sticky action bar at the bottom with Cancel and Save, and an error summary at the top after a failed save that links to each field (the field errors stay next to the fields).
- **Trade page** (31, 60 to 76, 94, 95). Before: a row of status chips, 14 equal tiles and separate cards with their own Save buttons. After: `PageHeader` with the symbol or contract, the status and direction chips, the portfolio, and actions (Add fill, Add exit, Close as expired where allowed, a "More" menu with Delete); the grouped `StatTileGroup`s under Assumptions with R and net P&L larger; tabs in sentence case (Fills, Stop history, Targets, Details, Contract for options) in one card; the fills table with the side as a coloured "Buy" or "Sell" label; screenshots as a tidy thumbnail grid. How tags, targets and details are saved is whatever `ui-fixes` settles; this plan only styles it.
- **Fill, exit, close as expired, edit and delete dialogs** (32 to 34, 40, 68, 69, 71, 98). Before: default dialogs. After: a title with the trade's symbol, fields in one column, the calculated preview (for example the exit's P&L) in a small highlighted box, primary action on the right, Cancel as a text button, Delete and other destructive actions in the error colour, full screen on phones.
- **Journal** (14, 80, 96, m08). Before: narrow cards with a lot of empty space. After: cards grouped by day with a sticky day header showing the day's count, total R and net P&L; each card shows symbol, status, direction, setup, `LabelChips`, R and P&L with `PnlText`, the rating as stars, and the first line of notes; the card width from `ui-fixes` stays.
- **Stats** (15, 84, 85, 88, 97). Before: tiles in an uneven grid, long tables and default charts. After: `PageHeader`, the `FilterPanel`, the headline `StatTileGroup` (trades, win rate, net P&L, profit factor, expectancy, total R, max drawdown), the figures table and the by-currency table as `SectionCard`s side by side on wide screens, the equity curves themed (R curve in primary blue, $ curve per currency), the R distribution with loss bars in red and profit bars in green, and the breakdowns as themed tabs with dense tables.
- **Labels** (16, 81 to 83). Before: a plain list. After: a `SectionCard` per kind (Tags, Mistakes) with each label as a row showing its chip and trade count, Rename and Delete in a row menu; `EmptyState` when there are none.
- **Settings and account** (17, 18, 90). Before: plain form rows. After: `SectionCard`s ("Privacy": hide dollar amounts with its explanation; "Account": email and password links), switches aligned with their labels and help text under them.
- **Admin** (a01 to a06). Before: default tables. After: the same tables in the dense style with `PageHeader`s; the audit trail's filters in the `FilterPanel` layout, the action as a coloured chip (Create, Update, Delete, Login, Failed login), and the entry dialog with before and after JSON side by side on wide screens, stacked on phones.
- **Phone width** (m01 to m12). Before: pages wider than the screen (fixed in `ui-fixes`). After: the temporary drawer, stacked list rows, the Filters button, full-screen dialogs, 44px touch targets and the page actions under the title.

### Role access
Unchanged. The Admin section shows only for admins, as today; every route keeps its current authorization.

### Hidden $ behaviour
Not affected on the server: the DTOs are unchanged, and money fields still arrive as null when hide $ is on. The restyle only changes how "Hidden" looks: `StatTile`, `PnlText` and table cells show "Hidden" with an eye-off icon in the secondary text colour, never a blurred or CSS-hidden number (there is no number in the page to hide). The new "Amounts hidden" chip in the top bar shows while the setting is on. Percentages, R and size keep showing as today.

## Acceptance criteria
1. Given the app, when it is built, then it still targets .NET 10 and MudBlazor 9, no new NuGet or npm package is added to `src/`, and no Domain, Application or Infrastructure file changes.
2. Given a first visit on a device set to dark mode, when any page opens, then it is dark; on a device set to light, it is light; when the user picks Light, Dark or Device in the user menu, then the page switches at once and the choice is still applied after a reload and on the sign-in page.
3. Given the light and dark palettes in `AppTheme`, when the contrast test runs, then primary and secondary text, profit, loss, warning and info text on both background and surface are at least 4.5:1, and borders of inputs and chips and the focus ring are at least 3:1.
4. Given any page, when it loads, then text uses Inter from `wwwroot/fonts`, no request goes to `fonts.googleapis.com`, and numbers in tables and tiles use tabular figures.
5. Given a keyboard user, when they tab through the shell and any page, then every link, button, field, tab and row action shows a visible focus ring and can be reached in the visual order.
6. Given a screen 1440px wide, when a signed-in user opens any page, then the sidebar shows the sections Overview, Trading and Setup (and Admin for admins only) with the current page highlighted, and the collapse button collapses it to icons, which is remembered after a reload.
7. Given a screen 375px wide, when the user opens the menu and taps a link, then the drawer closes and the page opens; the top bar shows the menu button, the app name, New trade and the user menu, and nothing overlaps.
8. Given hide $ is on, when any signed-in page opens, then the top bar shows "Amounts hidden", which links to Settings; when it is off, the chip isn't shown.
9. Given the user menu, when it opens, then it shows the signed-in email, Account, the theme choice and Sign out, and Sign out signs the user out as today.
10. Given each page listed under "Page by page", when it opens, then it has a `PageHeader` with its title and actions, and its sections use `SectionCard`.
11. Given a closed winning trade with net P&L +1,252.00 USD and R 2.02, when its row, tile and journal card show, then each shows "+1,252.00" or "USD +1,252.00" (per the `ui-fixes` formats) and "+2.02R" in the profit colour with an up arrow; a losing trade shows "−" with a down arrow in the loss colour; zero shows no colour and no arrow; each has an accessible label with the sign in words.
12. Given the trade page of a closed stock trade, when it opens, then the tiles show in the groups Result, Position, Risk and Costs, the actions Add fill, Add exit and More (with Delete) are in the header, and the tabs read "Fills", "Stop history", "Targets" and "Details" in sentence case.
13. Given a trade with four tags, when it shows in the trades list or the journal, then two chips show followed by "+2", and the tooltip lists the other two.
14. Given the trades list at 1440px, when it loads with the sample data, then the header row stays in view while scrolling, numbers are right-aligned, and no column is cut off (with `ui-fixes`' column choice).
15. Given the trades list, journal, stats and audit trail at 375px, when they open, then the filters are behind a "Filters" button that shows the number of active filters, and the list shows stacked rows instead of a table.
16. Given an active filter such as Status = Open, when the filter panel shows, then a chip "Status: Open" shows with a remove button, and removing it clears that filter and updates the URL as today.
17. Given any dialog at 375px, then it opens full screen; at 1440px it opens centred with the primary action on the right and Cancel as a text button; destructive actions use the error colour.
18. Given the new trade form is saved with missing required fields, then an error summary shows at the top with a link to each field, and each field still shows its own error.
19. Given the stats page, when it shows the equity curves and the R distribution, then the lines use the primary colour, bars below zero use the loss colour and bars above zero the profit colour, grid lines are in the divider colour, and the charts follow the theme in dark mode.
20. Given no portfolios, no trades, no journal entries, no labels or no filter matches, when the page opens, then it shows an `EmptyState` with an icon, a title, one line and the right action (for example "Create your first portfolio").
21. Given hide $ is on, when the trade page, trades list, journal, stats, portfolios and home open, then every withheld amount shows "Hidden" with an eye-off icon, the page markup contains none of the amounts (as the existing hidden-amount tests check), and %, R and size still show.
22. Given the device asks for reduced motion, then the drawer, hover and focus transitions are off.
23. Given touch widths (below 960px), then buttons, icon buttons, chips with actions and table row actions are at least 44×44px to tap.
24. Given every issue fixed by `ui-fixes`, when its checks run on the restyled app, then they still pass (no horizontal scroll at 375px on the listed pages, trades table within its card, days to expiration, number formats, stats layout, journal cards, filter heights, the auto style label, closed trade figures, single target error, red Delete, snackbar position, default portfolio).
25. Given the sign-in page at 375px and 1440px in light and dark, then it shows the centred card with the logo mark, and wrong password and empty field errors show as today.
26. Given a user, when they use any restyled page, then every create, update and delete still writes the same audit rows as before, and changing the theme or collapsing the sidebar writes none and makes no server call.
27. Given the repo, when `dotnet build -warnaserror` and `dotnet test` run, then both pass, the architecture tests still pass, the existing E2E flows pass (selectors kept or updated), and no secret is committed.

## Test plan
- Web.Tests (bUnit):
  - `AppThemeContrastTests`: computes WCAG contrast ratios from the `AppTheme` palette values for every pair in criterion 3, in light and dark (3).
  - Shared components: `StatTile` (value, tone, icon, link, Hidden), `PnlText` (sign, arrow, colour class, zero, Hidden, aria-label), `StatusChip` colours per status, `LabelChips` (+N and tooltip), `EmptyState`, `PageHeader` actions, `FilterPanel` active chips and counts (11, 13, 16, 20, 21).
  - Shell: nav sections by role, the Admin section hidden for users, the "Amounts hidden" chip on and off, user menu items, theme choice calls the local storage interop and switches `IsDarkMode` (2, 6, 8, 9).
  - Pages: the trade page's tile groups and header actions (12); each listed page renders a `PageHeader` and its empty state (10, 20); new trade error summary links (18); stats chart series colours from the palette (19); hidden amounts show "Hidden" and none of the numbers, reusing the existing hidden-amount tests with the new markup (21).
  - A check that no `.razor` file under `Components/Pages` contains a raw hex colour or an inline `Style=` with a colour (the skill's "no raw hex in components" rule; part of 3 and 10).
- E2E (Playwright):
  - Visual pass: retake the screenshot set at 375, 768, 1024 and 1440px in light and dark, with and without hide $, saved as test artifacts for review (not pixel-compared).
  - No horizontal scroll (`document.documentElement.scrollWidth <= innerWidth`) at 375px on home, portfolios, trades, a stock trade, an option trade, new trade, journal, stats, labels, settings and the admin pages (7, 15, 24).
  - Theme: emulate dark and light colour schemes, pick a theme in the user menu, reload, and check the sign-in page (2, 25).
  - Keyboard: tab through the shell and the trade page and check focus is visible on each stop (5).
  - Drawer: collapse and reload at 1440px; open, tap a link and see it close at 375px (6, 7).
  - Reduced motion emulated: transitions report 0s (22).
  - Touch target sizes measured at 375px on the trades list and trade page (23).
  - No request to `fonts.googleapis.com` (4).
  - The existing flows (auth, portfolios, trades, options, journal, audit) still pass, with selectors updated where markup moved; every existing `data-testid` is kept (26, 27).
- Infrastructure.Tests: none new; the existing audit tests prove audit behaviour is unchanged (26).
- Domain.Tests and Application.Tests: none new; no code there changes (1).
- CI (27): existing workflow, no changes needed.

## Ordered task list
1. Add the Inter font files and `@font-face`, replace the Roboto link, and rewrite `AppTheme` with the light and dark palettes, typography, layout properties and shadows; add `AppThemeContrastTests`.
2. Update `app.css`: tabular figures, focus ring, reduced motion, themed scrollbars, profit, loss and neutral classes on palette variables; remove unused template rules.
3. Add theme mode: device preference on first visit, Light, Dark and Device saved in local storage via `app.js`, applied in `MainLayout` and `AccountLayout`; bUnit tests.
4. Rebuild the app shell: sectioned sidebar with collapse and responsive variants (remembered in local storage), the new top bar with New trade, the "Amounts hidden" chip and the user menu, snackbar placement; bUnit tests.
5. Add the shared display components (`PageHeader`, `SectionCard`, `StatTile`, `StatTileGroup`, `PnlText`, `StatusChip`, `EmptyState`, `LabelChips`) with bUnit tests.
6. Restyle `JournalFilterBar` into the `FilterPanel` layout with More filters, active filter chips and the phone Filters button; bUnit tests.
7. Restyle the trades list: header, table styling, phone stacked rows, empty and no-match states.
8. Restyle the trade page: header and actions, tile groups, tabs, fills and stop tables, screenshots grid.
9. Restyle the new trade form and all trade dialogs (fill, exit, close as expired, edit, delete) with the error summary and full-screen phone dialogs.
10. Restyle portfolios (cards or dense grid, dialogs, show deleted) and labels.
11. Restyle the journal (day groups, cards) and the stats page (tiles, tables, chart colours, breakdown tabs).
12. Restyle home, settings, account, sign in, register, not found, forbidden and error pages with `AccountLayout`'s card.
13. Restyle the admin pages (users, app settings, audit trail and its entry dialog).
14. Add the raw-hex check, the E2E checks (no horizontal scroll, theme, keyboard focus, drawer, reduced motion, touch sizes, no font request), update moved selectors, and retake the screenshot set in light, dark, hide $ and phone width for review.

## Audit and hidden-$ summary
- Audited: nothing new. No server state is added. The theme choice and sidebar state are kept in the browser only. Every change a user makes on a restyled page still goes through the existing audited commands.
- Hidden $: not affected on the server; DTOs are unchanged and money fields stay null when hidden. The restyle only changes how "Hidden" is drawn (text with an eye-off icon) and adds an "Amounts hidden" indicator chip in the top bar. Percentages, R and size still show.

## Risks
- **Overlap with `ui-fixes`.** Both touch the same pages. Building on `main` after `feature/ui-fixes` merges avoids conflicts; criterion 24 re-runs its checks. If `ui-fixes` is delayed, this waits rather than branching from an unmerged branch.
- **E2E selectors.** Moving headers, actions and filters changes markup. Keeping every `data-testid` limits the breakage; task 14 updates the rest.
- **MudBlazor styling limits.** Some looks (chart grid colour, data grid sticky header in dark mode, chip sizes) depend on MudBlazor's CSS variables. Where a theme property doesn't exist, a small rule in `app.css` using `--mud-palette-*` variables is the fallback, never inline colours.
- **Dark mode on first visit** may surprise users who are used to the light look. The user menu makes switching one click, and the choice is remembered.
- **Local storage only** means the theme choice doesn't follow the user to another browser or device. Storing it as a user setting would need a migration and an audited setting change; it can be added later.
- **Portfolio cards vs grid.** Cards read better but show fewer columns. The plan allows the dense grid on wide screens if cards lose information; the reviewer picks in the build.
- **Scope creep.** A restyle invites "while we're here" changes to behaviour. Anything that changes what a page computes, stores or allows goes to its own plan; reviewers reject it here.
- **Font file size.** The Inter variable font is about 300 KB; subsetting to Latin and `font-display: swap` keeps first paint fast.
