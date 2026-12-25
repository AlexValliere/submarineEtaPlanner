# Changelog

## Unreleased

- **Resend after** in **Settings → Forecast** now says how long you really take to send a submarine again, for example **You usually resend after 6h 30m**. It comes from the returns Submarine Tracker recorded. Days you skip every week count, rare long breaks such as holidays do not. A link fills the time in. Nothing changes until you save, because every date moves with it.
- When leveling submarines and farmers wait very different times, the settings page shows both. **Leveling** and **Income → Forecast** have a line when the setting is far from what the submarines on that page do.
- **FC setup** shows the usual wait of a submarine where you give it its own delay.

## 1.3.3

- Before the first FC, every fleet page now says how to get one: turn on Submarine Tracker, log in on a character of the FC, then open **Submersible Management** in its workshop. Steps you have done are ticked off.
- **Missing an FC?** below the lists in **Fleet** and **FC setup** gives the same steps. It also names FCs you have a character in that Submarine Tracker does not know. In **Fleet** it says when FCs are hidden, with a link to show them.
- **Log in as** no longer starts empty. When it is not known who carries the tanks, it names the character Submarine Tracker last saw with the submarines, also if you hide names there. Point at a name to see where it comes from.

## 1.3.2

- **Ready to farm** counts the submarines an FC still has to build. With fewer than four, the date used to be for the ones you have, often weeks too early. **Leveling** shows each missing submarine, when its slot opens and when it gets there. The number comes from **Parts → Planned FCs**, which is four unless you changed it. If you keep an FC at three, plan three there.
- With a limit under **Longest voyage**, a voyage that unlocks something may now take longer when no voyage within the limit gets there. A 24-hour limit kept fleets on the first map, about 240 days from rank 1 to 90 instead of 145. Choose **Keep the limit** in **Settings → Forecast** for the old way. Without a limit nothing changes, and farming routes never had one.
- The settings page says how many sectors are too far for your limit when they open, and until which rank. Point at the line for the list.
- SubmarineTracker's records are found on Linux, Steam Deck and Mac, and when the launcher keeps its files in a folder of your choice. A path you entered in **Settings → Advanced** still comes first.
- The download includes the license texts of the plugin and of the libraries it uses.

## 1.3.1

- Tanks you enter yourself now go down with every send that SubmarineTracker records. **FC setup** shows how many are left, and asks for a new count when it cannot follow them. A number entered in an earlier version has no date, so enter it once more.
- Fuel now counts the submarines that level beside your farmers: the refill date, the sends left, the safety stock and **Fuel to buy** all include the voyages planned for them.
- A farmer you collected but have not sent again keeps its last route, so its FC stays in **Fuel to buy** and in the income forecast without a pin.
- **Parts** no longer asks farmers to go back to a leveling build. They keep what is fitted, unless you chose a farming build for the FC or your build profile changes at the target rank or later.
- Leveling no longer avoids a good route because two submarines are already trying the unlock on it. Forecasts can come out several days earlier.
- Closing the window during a calculation no longer pauses automatic updates. The calculation starts again when you open it.

## 1.3.0

Every page is reworked around what to do next. Your settings, plans, favorites and recorded stock are kept.

- **Fleet** replaces **Operations**. FCs are grouped by what happens next: **Ready now**, your return window, then **Later**. Each takes one line with its submarines in return order, when everyone is back, who to log in as and how many sends the fuel covers. Favorites stay at the top of their group.
- Click an FC for what to do on that visit, each submarine's route, the leveling date and the fuel left. Hover for builds, exact times and purchase amounts.
- The new sidebar shows the FCs ready for a visit, unfinished setup, unsaved changes, recorded gil and how recent the forecasts are, from every page. Click the gil amount to open **Income → Balances**.
- **Timeline** replaces **Agenda**. Every FC is a line on one clock. Point at a time to see how many submarines would be ready, on how many FCs, and what waiting a little longer adds. Click to keep a time, or step from return to return with the arrows.
- **Leveling** shows each FC as a line to its target rank with a dot per submarine, and the date it can start farming. The date stays while a new forecast is calculated.
- Open a submarine in **Leveling** for its way to the target. Repeats of a route are one step, each unlock is named where it happens, and a build is underlined where the parts change. Nothing scrolls sideways anymore.
- **Unlocks** starts with where to go next: the sector to visit, what it can discover, what that leads to and who is already on the way. Routes to a submarine slot come first, then routes to a new map.
- Point at a sector in **Unlocks** for what it takes and the chance of discovering it. The new **List** view shows sectors by name, and the maps show how many each has left. A returned submarine you have not collected still counts as trying.
- **Income** has three views: **Earned**, **Forecast** and **Balances**. Each starts with one amount and a sentence that explains it, then lists the FCs with a bar each. Click a heading to sort and an FC for its submarines.
- Point at an FC in **Earned** to light up its part of every bar in the chart, or at a bar for its date and the FCs that brought in the most.
- **Forecast** shows a day, 30 days and a year side by side, next to what the same submarines earned over the last 90 days. Open an FC to see which returns each estimate comes from.
- **Balances** says which FC chests and characters have not been counted yet. **Count** replaces **Include**.
- Gil and submarine parts each have their own color, apart from what needs you.
- Large numbers no longer show **?** between thousands when Windows uses a French number format.
- **Fuel to buy** replaces **Shopping list**.
- **Parts**, once **Inventory**, has three views: **To craft**, **In storage** and **Planned FCs**. The first two start with every part on one board, hull types down the side and hull, stern, bow and bridge across. Point at an FC to light up its share, or pick a part to see only the FCs that need it.
- **To craft** says which submarines can be refitted with parts you already have. Open an FC for where those parts are and each submarine's build before and after. Switch between **Next change** and **Every change**.
- **In storage** shows what is in each FC chest, in bags and with retainers, when it was last seen, and which FCs were never looked into.
- **Planned FCs** replaces **Watchlist**. Set the number of submarines by clicking their places in the row, and choose a farming build part by part instead of typing a code.
- **FC setup** is now a list beside an editor. An amber dot marks an FC with something missing, and its page lists what, with links. The eye in the list hides or shows an FC.
- Click a farming route to change it. Pick the stops and the planner puts them in the shortest order. The route window also shows the fuel and time, and why a stop is out of reach.
- Setup edits update the fuel result before you save. **Save** and **Discard** appear only when something differs from what is saved.
- **Settings** has three views instead of six tabs: **Forecast**, **Builds** and **Advanced**. Nothing changes until you choose **Save**. The bar for it appears once something differs, and names what you changed.
- Drag the target rank along a line of all your submarines to see how many would level or farm, and who would change sides. A **Default** link stands beside every setting you changed, and FCs with their own values are named where it matters.
- **Builds** shows your build profile as one line from rank 1 up, with your submarines above it. Drag an edge to move a change and pick parts by hull, stern, bow and bridge. Ranges can no longer overlap or leave gaps, and there are no codes to type.
- **Advanced** checks whether Submarine Tracker's file is there while you type its path, and says how long your slowest FC took next to the time limit.
- Times read the same in **Fleet** and **Leveling**: the clock today, the weekday within a week, then the date.
- Removed the sort menus in **Fleet** and **Leveling**, the **Time left / Local return** switch, **Compact rows** and the filter in **Leveling**. Each list has one order, waits and clock times appear where each is useful, and rows are compact already. Your role filter and return window are kept.
- Removed the role filter in **Income**, which hid leveling FCs from what you earned until you changed it, so your total can be higher than before. Also gone are the sort menu, the forecast chart, whose bars were all the same rate, and the buttons that hid the charts. An **Income** link now opens the FC in the list instead of hiding the others. Your period, sort order and approximation choice are kept.
- Removed **Craft list** as a separate view, since **To craft** now shows the total and each FC together. **Missing only** is gone too: FCs where nothing changes are named in one line under the list. **Ignore for crafting** is now **Craft for it**, ticked unless you ignored the FC before. Your planned FCs, fleet sizes, farming builds and storage counts are kept.
- Removed the separate voyage limit for each strategy in **Settings**. **Longest voyage** now sets it for both. Also gone is **Manual override** for unknown voyages, which did the same as the warning, and the confirmation before a reset, since **Discard** takes it back. Voyage details now wait for **Save** like everything else there. Your saved settings are kept.

## 1.2.21

- In **Inventory → Watchlist**, select **Ignore for crafting** for any FC to exclude its shortages from **Next change**, **Full profile** and **Craft list**. Its stored parts stay visible and other pages are unchanged.

## 1.2.20

- New FCs in **Inventory → Watchlist** default to four submarines. Existing plans keep their saved fleet size.

## 1.2.19

- **Inventory** counts submarine parts in character bags, FC chest tabs and retainer inventories. Each character’s bags update automatically on their home world and still count after logout. Use **Next change** or **Full profile** to see which parts are missing after accounting for fitted parts, reuse and recorded stock.
- **Inventory → Craft list** totals missing parts across visible watched FCs. Switch between next changes and the full profile, show each FC’s share and copy the list.
- **Farming build** in **FC Setup** and **Inventory → Watchlist** overrides the farming parts planned for one FC. Pick a fitted build or enter a code, including modified parts. Recorded equipment, income and fuel projections stay unchanged.
- **Inventory → Watchlist** lets you plan one to four submarines before your FC has a house or workshop. Add an FC from a character or create a plan by name and link it later. Tracked submarines replace planned slots automatically. Removing an FC from Inventory preserves its stock records and keeps it off the watchlist across refreshes.
- Home-world logins now save the FC tag even when the planner is closed and the FC is outside the watchlist. **Add a known FC…** can show that tag after you switch characters.
- **Settings → Build profile** warns about invalid codes and overlapping or reversed rank ranges.

## 1.2.18

- Choose which character wallets count in **Income → Balances**. Under **Unassigned wallets**, check **Include** to count a character without an FC in your overall balance. You can also exclude a wallet without deleting its record.

## 1.2.17

- **FC Setup** rechecks the selected character and fuel storage status before forgetting a stored fuel count. Automated tests now open the dialog, cancel it and confirm removal with an offline character.
- Added regression tests for forecast ranges, route order and range limits, mixed-fleet filters, income history, and upgrades from older settings.
- Release checks now verify the packaged plugin, manifest and route data, along with the installer files staged for publication.

## 1.2.16

- **Unlocks** uses less memory when filtering the map with **Remaining only**. When another sector must be discovered first, the leveling forecast names the sector to visit on the way to the next submarine slot.
- Unchanged fleets reuse their forecasts when a farming or paused submarine is idle below the target rank. Active voyages still count toward discoveries.
- **Income → History** reports unavailable history if a recorded return date is invalid. The Lifetime chart can still open.
- The planner leaves fuel and balance files from newer versions untouched. Repeated fuel read failures no longer flood the log.
- If the saved leveling strategy is invalid, the planner restores **Recommended** and keeps the target rank.

## 1.2.15

- **Income** shows three summary cards above a tighter FC list with right-aligned amounts. The smaller **Balance** shortcut still opens balances for all visible FCs.
- **Projection** groups exact and previous-rank counts in the farming subs card. Expand **How estimates work** for assumptions. The chart starts collapsed unless you have a saved preference. History keeps its own chart setting.
- Expand an FC to see shared builds, routes and cycle times once above the submarine rows. Differences stay visible in the table. **History** puts first and last returns under **Salvage dates**.

## 1.2.14

- **Unlocks** opens in **Tree** view. Amber arrows highlight discoveries you can attempt now. Hover to trace a path, click to pin it, or switch to **Map** to see the same sector in its geographical position.
- **Remaining only** keeps unfinished branches and their departure sectors visible in the tree. The layout turns vertical in narrow windows.
- Discovery paths now show repeated visits to a shared source. On Map 5, **L → N, L → Q** means you need to return to L after discovering N.

## 1.2.13

- **Agenda** in Operations shows returns that are ready now and those due within your chosen window. The columns stay aligned as you scroll. Expand a submarine to see its current and next routes.
- **Shopping list** totals the tanks to buy for 1, 3, 6 or 12 months across matching farming FCs. Each FC keeps its own safety stock and surplus. Excluded fleets show a reason.
- **Check stock** flags counts recorded before a known departure. Use **Update stock** to enter a manual count or log in as the fuel holder. FC Setup now supports a separate collection delay for each farmer.
- The planner rechecks pinned routes before recommending a send or estimating fuel and income. Mixed fleets respect Farming and Paused assignments. An unconfirmed return prompts a workshop check.
- Leveling reports how many simulations reached the target and explains incomplete estimates. Income History distinguishes unavailable history, no returns and recorded zero gil.
- Fixed the confirmation dialog for forgetting fuel observations. Fuel and balance records show when a save will retry or a file needs attention.
- Reused fleet and fuel calculations between frames. Large history reads now process one voyage at a time and respond to cancellation.

## 1.2.12

- Operations remembers your choice of **Time left** or **Local return**. The default **Time left** shows total remaining hours and minutes, including trips longer than a day. **Local return** replaces `+1` with day labels such as **Tomorrow**.
- Blue marks voyages underway and bright cyan highlights submarines returning within the selected window. Turn on **Compact rows** in Operations to fit more fleets on screen.

## 1.2.11

- **Tanks to buy** in Operations and FC Setup estimates additional ceruleum for 1, 3, 6 or 12 calendar months. Each estimate accounts for individual departure schedules, available stock and reserves.
- Changing a pinned route no longer uses the new route's duration to date a voyage already at sea. The planner withholds purchase estimates when it cannot verify stock or a farming schedule is incomplete.
- Collapsed Operations rows show individual return times. Select **Returning within** and **Show return timeline** to see arrivals across FCs in order, including simultaneous returns.
- Operations keeps filters visible while scrolling when space permits. Operations and Leveling keep independent searches and scroll positions, and the FC selectors in FC Setup and Unlocks are searchable.

## 1.2.10

- Operations and Leveling identify earlier forecasts kept after a timeout and show when they were calculated. Retry progress replaces the previous error while the planner reads data.
- A failed route search identifies the affected submarine and any active duration cap. Incomplete forecasts no longer look like finished voyages.
- Idle paused submarines no longer count as immediate actions. Active trips still count toward returns and collections. Submarines excluded from leveling no longer show an estimated leveling range.

## 1.2.9

- Income History reuses recorded salvage totals between returns. Changes to the selected period, visible fleets or tracker data refresh the totals, as do returns entering or leaving the period.
- The History view skips unused fuel and route breakdowns. Daily averages continue to follow elapsed time.

## 1.2.8

- Recommended and Custom each use their own voyage duration cap, including for FC strategy overrides.
- When a forecast groups several identical trips, the submarine row shows the next trip’s EXP and projected rank. The expanded forecast keeps the totals.
- Remaining voyages now include a known leveling voyage until collection is recorded.

## 1.2.7

- Fuel records survive temporary read failures. Failed writes are retried without discarding pending changes.
- A missing or unreadable tracker database now shows a refresh error and a retry action. Only a successful empty read clears a previously loaded fleet list.

## 1.2.6

- A failed simulation no longer turns its stop time into a readiness date. You can still see useful voyage previews and completed submarine estimates.
- Changing a target, strategy, assignment or tracked fleet data prevents an old estimate from appearing under the new plan, including during a refresh or after cancellation.

## 1.2.5

- The plugin version is shown at the bottom of the sidebar, or in the ship icon's tooltip when the sidebar is compact.
- When SubmarineTracker has not recorded any submarines yet, every page explains this and links to the database location setting, instead of showing empty lists, a misleading "No fleets match these filters", or a blank FC Setup page.
- Pages no longer shift when SubmarineTracker saves: while automatic updates run, the header status reports pending tracker data instead of a temporary banner. The banner still appears when automatic updates are paused.
- Fixed Leveling showing internal names such as `ImmediateExpOnly` for an FC's strategy override; it now uses the same names as FC Setup.

## 1.2.4

- Forecasts update automatically while the window is open: once SubmarineTracker's data stops changing for about 10 seconds, only the affected FCs are recalculated. Automatic updates pause after a failed or cancelled refresh until the next successful one.
- Added **Forget** to wallet rows in Income → Balances to remove an outdated character wallet, such as an alt that left the FC. Only the local snapshot is deleted; the wallet is recorded again if that character logs in.
- Frequent wallet and FC chest gil changes are now saved at most every 30 seconds instead of on every change. Character, FC, and logout changes are still saved immediately.
- Forecast status now comes from explicit calculation results, so rewording a warning can no longer change whether a forecast is shown as complete, partial, or timed out.
- Unloading the plugin now waits up to 2 seconds for a running calculation to stop.
- Removed unused legacy dashboard code and updated MessagePack to 3.1.12 and System.Data.SQLite to 2.0.5.

## 1.2.3

- Fixed character wallets remaining unassigned when the game provides an FC ID and character tag but leaves the FC name empty.
- Repair previously unassigned wallets on the next valid home-world observation, without resetting recorded balances.
- Preserve the existing world, character-tag, and FC-ID checks and add regression coverage for missing names and automatic association recovery.

## 1.2.2

- Added `/seta balance-debug` to identify the check preventing a character wallet from being associated with an FC.
- Show the latest observation time, both sources of home/current world IDs, FC tag/name availability, proxy IDs, and the recorded wallet association in chat and the plugin log.
- Added regression coverage for association decisions and diagnostic freshness. Existing association rules and saved balance data are preserved.

## 1.2.1

- Added a persistent Known recorded gil total in the window header, covering character wallets and FC chests across all visible FCs.
- Click the header total to open Income → Balances for all visible FCs. Hover for the separate wallet/chest amounts, observation coverage, and freshness details.
- Keep the total independent of Operations search, role, and attention filters, identify partial coverage, and move the block below the title at narrow widths.

## 1.2.0

- Added Income → Balances with separately recorded character wallets and FC chest gil, per-FC totals, and observation times.
- Record gil locally while characters are played and FC chests are open, using the existing fuel-observation approach without an AutoRetainer dependency.
- Show FC chest gil as a regular row alongside characters in each expanded balance table. Unknown balances remain distinct from recorded zeroes, and incomplete totals are labelled.

## 1.1.5

- Restored compact Operations rank groups such as `[R84·88·90·90]` in the original interface font.
- Removed leading-space padding and the fixed-width font override, which made the rank labels too large.

## 1.1.4

- Padded each Operations fleet-header rank to three characters with leading spaces, such as `[R 84· 88· 90·144]`.
- Rendered the compact rank group in a fixed-width font so each submarine's rank and the separators align across fleet rows.

## 1.1.3

- Added a compact rank group such as `[R84·88·90·90]` beside Role in Operations fleet headings, visible even when the FC is collapsed.
- Hovering over the heading shows each submarine's name, current rank, and role in the same stable submarine ID order as the rank group.
- Narrow windows wrap the rank group onto the heading's second line alongside return and fuel information.

## 1.1.2

- Removed redundant standalone exact/approximate breakdown lines beneath FC rows in Income → Projection, reducing list height and scrolling.
- Estimate basis remains available in the expanded submarine table and tooltips. Header figures, overall summary, and chart coverage are preserved.

## 1.1.1

- Added a labelled previous-rank approximation in Income → Projection when exact matching history is insufficient, with an enabled-by-default saved toggle.
- Prefer exact own or pooled history before compatible history from the immediately previous rank. Every selected sample still requires 10 returns from the last 90 days; separate insufficient samples are never combined.
- Show exact/approximate coverage, reference-rank and stat details, and chart provenance. Approximations automatically switch to exact matching when enough new history is available.

## 1.1.0

- Added Income → Projection with 30/90/365-day estimates from current farming routes, builds, and collection delays.
- Estimate voyage earnings from the last 90 days of matching history, requiring 10 returns and pooling other visible FCs when needed. Include zero-gil returns and identify unavailable or partial estimates.
- Added daily/monthly projection charts, sample provenance, and independently saved projection preferences. Existing History behavior and settings are preserved.

## 1.0.2

- Added the year to compact fuel refill deadlines in Operations summaries and tooltips so deadlines in the next calendar year are unambiguous.
- Preserved localized dates, local-time conversion, fuel calculations, and existing settings.
- Added regression coverage for the compact refill deadline format.

## 1.0.1

- Fixed inflated daily income averages for newly farming FCs by using a minimum averaging period of 24 hours for submarine, FC, and summary totals.
- Clarified the averaging period in Income tooltips, summary labels, and the user guide. Recorded totals and existing settings are preserved.
- Added regression coverage for first-day returns, period filters, fractional elapsed days, and mixed new and established fleets.

## 1.0.0 — first stable release

- Marks the feature-complete 1.0 milestone, shaped by player use and in-game validation.
- Brings together Operations, Leveling, Unlocks, Income, FC Setup, and Settings in a consistent, responsive graphite-and-teal interface.
- Includes fleet attention filters, leveling and probabilistic unlock forecasts, recorded salvage income and charts, farming routes, ceruleum fuel planning, and independently saved FC visibility controls.
- Preserves existing settings and fleet preferences; this milestone requires no configuration reset.
- Refreshes the README for installation and first steps, with detailed behavior and forecasting assumptions preserved in the user guide.

## 0.5.55.0

- Added independently saved FC visibility controls to FC Setup, including a compact all-FC manager and Show all recovery action.
- Excluded hidden FCs from Operations, Leveling, Unlocks, Income, totals, charts, warnings, and forecast work while preserving their tracker data and planner preferences.
- Added a recoverable all-hidden empty state and kept incremental refreshes from restoring stale hidden-FC results.

## 0.5.54.0

- Fixed expanded Leveling FC tables clipping the fourth submarine row at scaled UI sizes.
- Accounted for the selectable row spacing while retaining horizontal scrolling, row expansion, and the surrounding page layout.

## 0.5.53.0

- Fixed Operations' submarine expand/collapse arrows appearing as unsupported characters with some body fonts.
- Draw the arrows independently of font glyphs, with name wrapping measured in the remaining column width. Row clicks, tooltips, and expansion behavior are unchanged.

## 0.5.52.0

- Replaced Operations' Returning today counter with a rolling return window, defaulting to 4 hours.
- Added an adjacent 1h / 2h / 4h / 8h / 24h selector that saves automatically across plugin restarts and remains available with no matching returns.
- Kept counts, fleet filtering, and submarine highlights consistent as time advances, including across midnight and daylight-saving changes; already collectible submarines remain in Ready to collect.
- Grouped the counter and selector for narrow layouts and kept the count highlighted separately from the duration.

## 0.5.51.0

- Refreshed all six pages with a consistent graphite and teal palette, including the native window, menus, dialogs, tables, and focus states.
- Added managed heading and summary-value fonts based on the user's Dalamud font, retaining body text and table density.
- Refined navigation, selected filters, status labels, current-voyage progress, and primary Save actions.
- Aligned settings and FC controls on wider windows, with stacked labels and help on narrower windows; aligned route-picker actions and wrapped long explanations.
- Standardized tooltip width and wrapping, including long Unlocks paths and exact Income chart details.
- Preserved existing features, data semantics, configuration, routes, calculations, and saving behavior.

## 0.5.50.0

- Added a compact recorded-income chart below Income's summary cards, following the existing period, fleet filters, and FC scope.
- Added daily bars for short periods and weekly/monthly grouping for longer histories, with exact totals and coverage on hover.
- Distinguished recorded zero gil from days without entries and unavailable tracker history. Marked today and partially included calendar periods as incomplete, with local-calendar and daylight-saving handling.
- Cached chart aggregation independently of forecasts, invalidating on history, scope, period, timezone, and time-boundary changes.
- Made chart visibility an automatically saved display preference; collapsing the chart skips its history aggregation.

## 0.5.49.0

- Centered the Gross gil, Recorded average/day, and Voyages headings within Income fleet columns.
- Centered each column's number group while retaining a shared right edge across FCs, including values with fewer digits.

## 0.5.48.0

- Kept Income fleet FC tag and World columns sized to their text instead of stretching into the spare space.
- Spread Gross gil, Recorded average/day, and Voyages evenly across the remaining width, preserving aligned headings and values and wrapping in narrow windows.

## 0.5.47.0

- Fixed expanded Income tables squeezing submarine names to a few letters near the minimum fitting width.
- Reserved cell padding and borders when sizing responsive tables and deciding when horizontal scrolling is needed.
- Made Income detail columns adjust automatically to the current window, with more compact numeric columns and no inherited manual column widths.

## 0.5.46.0

- Restored Operations fleet column titles and separate, aligned FC tag and world columns.
- Aligned Income numeric headings with their values, restored separate FC tag and world columns, and replaced oversized proportional columns with content-based widths.
- Shared column boundaries between legends and fleet rows, retaining compact wrapped layouts in narrow windows.

## 0.5.45.0 — compact interface refresh

- Reduced the decorative header, wrapped narrow controls and explanatory text, and softened table styling.
- Simplified Operations to submarine, status, return, route, and action, with expandable planning details and a narrow layout.
- Added attention filters for collection, today's returns, low fuel, and missing farming setup.
- Added independently saved FC stars and contextual Setup, Unlock map, Income, and Fuel setup shortcuts, with safe handling of staged FC edits.
- Condensed fuel into expandable summaries, retained collapsed-FC warnings, and cached route/fuel presentation calculations.
- Added persistent sector selection, cross-map search, prerequisite links, and remaining-sector filtering.
- Simplified Income FC headers while retaining the expanded statistics and existing gross-income calculations.
- Standardized saving labels and documented automatic saving. The optional income chart is deferred.

## 0.5.44.0

- Right-aligned Income gil and voyage values, removed Gross gil highlighting, and shortened the average column header.

## 0.5.43.0

- Filled trailing space in the Income and FC Setup tables while preserving their compact and scrollable layouts.

## 0.5.42.0

- Tightened the Operations and Leveling submarine tables with a compact Rank header and a route column that fills spare width.

## 0.5.41.0

- Moved Income build-and-rank details to four aligned Sub #1–4 columns at the end of each FC row.

## 0.5.40.0

- Removed the unstable observed run rate from Income and kept one recorded daily average based on each selected FC set's shared history coverage.

## 0.5.39.0

- Aligned the Core library, test suite, plugin, and CI build environment on .NET 10.

## 0.5.38.0

- Limited Income voyage counts, per-voyage averages, and history coverage to returns containing tracked salvaged accessories so earlier leveling voyages do not dilute farming income.

## 0.5.37.0

- Added individual return countdowns to submarine state cells in expanded Leveling fleet rows.

## 0.5.36.0

- Added individual return countdowns to submarine state cells in expanded Operations fleet rows.

## 0.5.35.0

- Repositioned Submarine ETA Planner as a Free Company fleet-operations tool across its README and installer metadata.

## 0.5.34.0

- Improved sector unlock tooltips and tables with concise FC-relative remaining paths beginning at the latest accessible prerequisite.

## 0.5.33.0

- Improved sector unlock maps with deterministic graph-aware positioning that keeps nodes readable while retaining approximate geographic orientation.

## 0.5.32.0

- Added FC-specific sector unlock maps with live unlocked, explored, discoverable, locked, and active-attempt states, complete unlock paths, and cross-map connections.

## 0.5.29.0

- Added player-friendly fuel forecasting, responsive content-aware table columns, compact FC route displays with full-name tooltips, a validated farming-route picker, and persistent FC Setup actions.

## 0.5.28.0

- Added staged FC ceruleum source and reserve controls with FC-scoped live and timestamped local observations, immediate stale-safe runway previews, and confirmed local snapshot removal.

## 0.5.27.0

- Forecasted ceruleum runway from live, manual, or schedule-compatible last-observed stock, with grouped departure simulation, reserve-aware refill deadlines, and explicit stale-stock warnings.

## 0.5.26.0

- Added recurring farming dispatch-cycle projections with per-submarine collection-delay overrides, next-departure timing, and explicit tracking of already-paid current voyages.

## 0.5.25.0

- Resolved each farming-role submarine's effective repeated route from its pinned route or current ordered SubmarineTracker route, with explicit build, sector, fuel, and duration validation warnings.

## 0.5.24.0

- Persisted manually observed character ceruleum inventories locally with throttled atomic writes, character and FC identity updates, timestamp refreshes, and corrupt-file recovery.

## 0.5.23.0

- Added a framework-thread-only, read-only reader for the logged-in character's ceruleum tank inventory, identity, home world, and free company ID.

## 0.5.22.0

- Added read-only fuel-stock observations and deterministic manual, selected-character, and automatic resolution without summing inventories across characters.

## 0.5.21.0

- Added historical ceruleum tank totals, tanks per voyage, gross gil per tank, and gross gil aggregation by deterministic route signature.

## 0.5.20.0

- Corrected farming fuel configuration by adding an explicit stock-source mode and a forward migration from configuration version 12 to 13.

## 0.5.19.0

- Separated historical recorded income averages from observed submarine run rates, corrected FC and global aggregation for staggered tracking start dates, and added explicit UI labels and sorting for both metrics.

## 0.5.18.0

- Read canonical voyage history from SubmarineTracker and derived the existing recorded-salvage summaries from those observations without changing operational ETA cache fingerprints.

## 0.5.17.0

- Added canonical historical voyage observations and pure grouping of submarine loot rows with deterministic sectors, salvage totals, and inconsistent-stat warnings.

## 0.5.16.0

- Added route ceruleum fuel and ordered operational profiles with explicit unknown-sector reporting.

## 0.5.15.0

- Added staged per-submarine assignment and pinned farming route controls to FC Setup, including route validation and catalog-name previews.

## 0.5.14.0

- Replaced English action strings in Core projections with typed recommended actions, centralized their UI wording, and made explicit Farming and Paused recommendations role-aware.

## 0.5.13.0

- Honored mixed submarine assignments in ETA simulations so only leveling targets receive future routes or determine FC completion, while relevant farming and paused voyages can still apply shared unlock effects.

## 0.5.12.0

- Passed role-aware submarine scope through ETA calculations and invalidated cached forecasts when assignments change without changing simulator behavior.

## 0.5.11.0

- Added explicit per-submarine leveling, farming, and paused roles with mixed-role FC summaries and filtering.

## 0.5.10.0

- Added versioned farming configuration storage for submarine assignments, pinned routes, fuel holders, manual tank inventory, reserves, and per-submarine collection delays without changing planner behavior or UI.

## 0.5.9.0

- Exposed decoded numeric game Free Company IDs while preserving existing tracker BLOBs and hexadecimal settings keys.

## 0.5.8.0

- Split fleet UI pages, shared components, and custom headers into focused partial files without changing planner behavior.

## 0.5.7.0

- Refactored core fleet presentation into focused Operations and Farming modules without changing planner behavior.

## 0.5.6.0

- Compactly display fully upgraded tracker builds using community notation (for example, `S+C+U+S+` becomes `SCUS++`) throughout Operations, Leveling, and Income.
- Keep partial upgrades and planned-build codes unchanged.

## 0.5.5.0

- Restored current tracked submarine build codes to Operations and Leveling detail tables and fleet-header tooltips.
- Added current build-and-rank context to Income headers and submarine detail rows for easier fleet-income comparison.
- Kept Income headers on one compact line and clarified that build and rank values reflect the current tracker snapshot.

## 0.5.4.0

- Added All fleets, Leveling, and Farming filters to Income, with Farming as the default aggregate view.
- Added a rolling one-year income period while preserving existing saved Lifetime selections.
- Simplified Income labels to Gil / day, Gil / voyage, and Voyages, with clearer current-mode and historical-data guidance.

## 0.5.3.0

- Corrected Operations sorting so actions affect only the actions-first order, while farm-ready ETA and FC name follow their selected keys.
- Brought Leveling fleet headers and submarine tables up to the aligned, responsive Operations layout and restored complete per-submarine voyage forecasts with route-purpose explanations.
- Added aligned Income metrics, compact one-to-four-row detail tables, and stable FC expansion while live gil/day values change.

## 0.5.2.0

- Replaced the redundant Returning soon view with All fleets, Leveling, and Farming filters.
- Simplified submarine states and combined current and projected ranks into one compact column.
- Replaced percentile terminology with plain-language expected and likely readiness dates.

## 0.5.1.0

- Restored aligned Operations header columns and current-voyage progress backgrounds.
- Simplified collapsed fleet rows to rank-only rosters with details shown only after expansion.
- Combined state and next-action guidance and sized expanded tables to their one-to-four submarine rows.

## 0.5.0.0

- Replaced Dashboard with favorite-first Operations and added fleet-wide Leveling, Income, and FC Setup screens.
- Added per-FC target-rank and leveling-strategy overrides with isolated incremental recalculation.
- Added action guidance, route EXP and rank projections, complete submarine rosters, fleet completion ranges, and persistent view controls.
- Added voyage-level salvage history and 7/30/90-day and lifetime gross-gil reporting, including valid zero-salvage returns.
- Consolidated the existing configuration pages into one Settings screen with internal tabs.

## 0.4.17.0

- Fixed the dashboard crash caused by transient SubmarineTracker rows with a missing return time and stale route while collecting or redispatching submarines.
- Prevented those transition rows from being treated as active voyages in ETA calculations.

## 0.4.16.0

- Centered compact sidebar icons and aligned expanded navigation icons and labels consistently.

## 0.4.15.0

- Aligned FC tags, worlds, target ETAs, salvage values, and current voyages into responsive dashboard columns.
- Added a two-line FC header layout for narrow windows while preserving voyage progress and tooltips.
- Simplified ready-FC submarine tables by removing leveling-only ETA, voyage-count, and next-route columns.

## 0.4.14.0

- Fixed expanded submarine progress backgrounds drawing beyond the table and planner window when rows are clipped.

## 0.4.13.0

- Added live current-voyage progress backgrounds and next-return countdowns to FC dashboard headers.
- Added per-submarine voyage progress, countdowns, and exact timing tooltips to expanded FC tables.
- Preserved honest countdown-only states when route or build data cannot provide a reliable percentage.

## 0.4.12.0

- Added each FC's compact recorded salvage-gil total to its always-visible dashboard header.
- Added exact gross-value guidance when hovering completed and pending FC headers.
- Removed the duplicate salvage pill from expanded FC content while preserving detailed submarine breakdowns.

## 0.4.11.0

- Replaced the ambiguous future-only voyage count with an inclusive `Voyages left` lifecycle display.
- Kept underway and returned-but-uncollected voyages counted until SubmarineTracker records their actual result.
- Added clear underway, ready-to-collect, and tracker-syncing states with contextual guidance.

## 0.4.10.0

- Added per-submarine and per-FC gross NPC value totals for salvaged accessories recorded by SubmarineTracker.
- Added itemized salvage quantities, per-item prices, voyage counts, and recorded-history date ranges to dashboard details.
- Read current NPC prices from local game data while retaining verified offline fallback values.

## 0.4.9.0

- Added practical first-install defaults centered on target rank 90 and realistic turnaround timing.
- Added a confirmed all-tabs reset that stages defaults for review before Apply & refresh.
- Preserved every saved setting for existing users during upgrade.

## 0.4.8.0

- Added exact ranked route search to reuse build-specific route scoring across forecast trials.
- Replaced clear-all route caching with bounded LRU eviction and added detailed search diagnostics.
- Reduced multi-sector unlock searches to the smallest applicable route bucket.

## 0.4.7.0

- Changed voyage forecast route cells to compact sector codes.
- Kept full localized destination names available in numbered hover tooltips.

## 0.4.6.0

- Added compact current and next-route columns to the expanded FC submarine table.
- Kept full localized destination names and conditional unlock outcomes available in route tooltips.

## 0.4.5.0

- Restored median ETA and ready-now headlines for unchanged forecasts reused during incremental refreshes.
- Kept reuse visible through dashboard metrics and the expanded `Up to date` status pill.

## 0.4.4.0

- Fixed recommended-leveling forecasts getting stuck when a main-path sector had an earlier sibling unlock prerequisite.
- Applied the same ordered prerequisite handling to submarine-slot progression.
- Clarified the distinction between total voyage EXP, per-voyage EXP, and EXP/hour in route diagnostics.

## 0.4.3.0

- Added deterministic semantic fingerprints for each FC and its submarines.
- Reused unchanged complete forecasts when refreshing after SubmarineTracker database changes.
- Added up-to-date and waiting-for-SubmarineTracker states while preserving previous results.
- Kept explicit UI and `/seta refresh` actions as full recalculations.

## 0.4.2.0

- Added an MIT project license, complete SubmarineTracker notice, route-data provenance, and AI-use disclosure.
- Added compatibility warnings when live game destinations are newer than bundled route or unlock data.
- Added a real SQLite integration test for the supported SubmarineTracker schema.
- Removed WAL journal-mode negotiation from read-only database connections.
- Added reproducible route-data verification, release checklists, D17 submission guidance, and downloadable CI artifacts.
- Fixed the fallback release package to include `CalculatedData.msgpack`.

## 0.4.1.0

- Streamed FC forecasts progressively and displayed queued/calculating states immediately.
- Applied calculation deadlines independently per FC.
- Added probability convergence stopping and expanded route caching for much faster complete refreshes.

## 0.4.0.0

- Added FC-wide probabilistic sector-unlock forecasting with deterministic P10/P50/P90 estimates.
- Added concurrent unlock-attempt modeling, conditional next routes, and an editable unlock-success assumption.

## 0.3.x

- Introduced the ocean dashboard, navigation rail, cards, status treatments, and icon-led controls.
- Added `/seta` commands, dependency checks, configurable target ranks, route-name tooltips, current-voyage display, and stale-data detection.
