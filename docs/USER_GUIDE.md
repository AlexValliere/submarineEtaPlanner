# Submarine ETA Planner user guide

Detailed behavior, forecasting assumptions, and data handling for the planner. For installation and first steps, see the [README](../README.md).

## Defaults and saved settings

Fresh installations start with target rank 90, Recommended leveling, FC-wide fleet simulation, a 120-minute collection delay, no voyage-duration cap, a 33% unlock chance, and a 20-second per-FC calculation limit. Existing saved settings are never replaced during an update.

**Reset defaults** asks for confirmation before loading defaults across every settings category. The reset remains staged so you can inspect each tab, adjust values, select **Save changes**, or use **Discard changes** without changing the saved configuration.

## Compact fleet workspace

The installed plugin version appears at the bottom of the sidebar. When the window is narrow and the sidebar shows only icons, hover the ship icon to see it. Include this version in bug reports.

Until SubmarineTracker has recorded at least one FC's submarines, fleet pages show **No submarines tracked yet** with any database warning. You can still [plan parts in Inventory](#planning-a-new-fleet). If SubmarineTracker already lists your submarines, check **Settings → Data source**.

The **Balance** shortcut in the header combines selected character wallets and FC chests across visible FCs with any unassigned wallets you include. Hidden FCs stay excluded. Operations filters and an individual FC's Income scope leave this total unchanged. Click the total to open **Income → Balances** with the individual FC scope cleared. Hover it for separate wallet and chest amounts, coverage and freshness details. At narrow widths, the shortcut moves below the title.

The header identifies partial coverage when amounts are missing. No recorded amounts display **—**, while an observed total of zero displays **0**. Its balance observations are separate from the forecast snapshot time: **Refresh** recalculates forecasts and does not make an offline wallet or closed chest current.

### Operations

**Fleet rows**, **Agenda**, and **Shopping list** share the FC, world or submarine search and the **All fleets**, **Leveling** and **Farming** filters. These select whole FCs. A mixed FC can match both roles, and searching for one submarine keeps its fleetmates visible. Sorting and attention filters apply only to **Fleet rows**.

In **Fleet rows**, expand an FC to see each submarine's status, return time, current route, proposed or pinned next route, and next action. Expand a submarine for its rank, build, assignment, expected EXP, target ETA, uncertainty and missing-data explanations. Workshop actions remain manual.

Collapsed rows keep ranks and returns in submarine ID order, even when expanded rows reorder by action. Blue marks a voyage underway. A clock and brighter cyan mark a return within the selected window. **Idle** and **Paused** indicate submarines in port. Hover over the heading to see names, ranks, roles and known returns.

Select an attention counter to filter FCs and highlight matching submarines. Select it again to clear it. **Ready to collect** and **Returning within** count submarines, including those paused during a voyage. **Low fuel**, **Check stock** and **Needs setup** count FCs with farming assignments.

**Ready** means a known voyage can be collected. If a return time is known but the route is missing, the submarine shows **Syncing** until the deadline, then **Check workshop**. Verify the return in game and wait for SubmarineTracker to update. The counter changes to **Collect or check** and includes both cases. Hover for the breakdown.

**Agenda** lists individual arrivals chronologically in **Ready now** and the upcoming window, such as **Next 4h**. A return moves to **Ready now** at its deadline. Simultaneous returns keep separate rows. Shading changes when the FC changes, preserving time order. The columns pair the two time readings, FC and world, and submarine and role. They stack in narrow windows. Hover for the full names and exact local timestamp, or click a row for routes and the next action. In Agenda, **Soon** marks the next hour even when the window is longer.

**Returning within** offers **1h, 2h, 4h, 8h or 24h** and defaults to **4h**. Fleet rows and Agenda share this rolling window. It includes returns exactly at the upper boundary and follows elapsed time across midnight and clock changes. Clearing filters preserves it.

Choose **Time left** (the default, e.g. **30h 45m**) or **Local return** (e.g. **Tomorrow 06:45**) to put that reading first. A collapsed FC shows the day once when all submarines return on the same day. **Compact rows** reduces spacing in Fleet rows and Agenda without shrinking text. It starts off and is also available in **Settings → Display**. The time mode, window and compact setting save automatically.

### FC shortcuts and fuel

Operations and Leveling keep independent searches and scroll positions. The FC selectors in FC Setup and Unlocks accept an FC tag, world or submarine name. The Operations controls stay above the scrolling list when space permits.

FC headers include independent favorite stars. Expanded groups provide **Setup**, **Unlock map**, and **Income** shortcuts for that FC. Use **Back to Operations** or **Back to Leveling** to return to the list. An Income shortcut temporarily shows one FC regardless of the saved role filter. **Show all FCs** restores the overview. Ordinary navigation retains unsaved edits. Opening a different FC's setup offers **Save changes**, **Discard changes**, or **Cancel**.

Healthy fuel appears as a short expandable summary. Low, critical, and unavailable fuel remain visible in collapsed Operations headers. Expand **Fuel details** for stock source, observation age, reserve, consumption, and refill deadlines; **Fuel setup** opens the matching settings. FCs without active farming submarines do not show a farming-fuel panel.

**Check stock** means a farming submarine departed after the last recorded count for an offline fuel holder. Log in as that character or choose **Update stock → Enter manual count**, enter the current amount and **Save changes**. **Needs setup** flags a missing stock source or unusable farming route.

**Operations → Shopping list** totals purchases for matching farming FCs over **1, 3, 6 or 12 calendar months**. Rows show the fuel holder, reserve and tanks to buy, ordered by refill deadline. Each FC keeps its own reserve and surplus. Check the included FC count and **Excluded from total** for missing estimates, reasons and setup shortcuts. If no FC qualifies, the estimate is unavailable.

**Tanks to buy** in **Fuel details** and **FC Setup → Ceruleum stock** shows how many additional tanks would cover **1, 3, 6 or 12 calendar months** for that FC. Choose one amount. Each includes the safety stock and deducts the available inventory once. A zero means the current stock covers the period. If the stock cannot be verified against known departures or a farming route is incomplete, the planner withholds the amounts.

Each estimate counts scheduled sends from now up to the corresponding UTC calendar date, excluding a send exactly at the end. Hover over the amount for the local cutoff. Voyages at sea have already been paid for. Each submarine resumes on its own schedule, with its own collection delay. Longer estimates assume the same farming assignments, routes and delays throughout. The seven-day low-fuel warning is independent of these purchase estimates.

### Other fleet pages

On **Unlocks**, search sector codes or names across all maps. In **Tree**, hover over a sector to trace its prerequisites and click to pin its details. Click it again or click empty space to clear the pin. Switch to **Map** to see the selected sector in its geographical position. The prerequisite links in the details panel can take you to another map.

Amber arrows in the tree mark discoveries you can attempt now. A cyan ring marks an attempt underway. **Remaining only** keeps unfinished branches, their departure sectors and any pinned sector visible. The filter is disabled when the map is fully unlocked or tracker progress is unknown.

Operations and Income keep **FC tag** and **World** in separate columns. Income aligns the amounts on the right, moving them below the FC name in narrow windows. Expand an FC to see its submarines. Shared details appear once above the table, and differences stay in individual columns. The table scrolls horizontally when needed.

In **History**, the cards show gross gil, the daily average and gil per salvage return. The last card counts trips with tracked salvage out of all recorded returns. Open **What counts** for the calculation rules. Expand an FC and open **Salvage dates** for the first and last salvage times of each submarine.

The History chart follows the selected fleets, FC scope and period. Short periods use daily bars, 1 year uses calendar weeks starting Monday, and Lifetime switches from days to weeks to months as its span grows. Hover a bar or gap for exact gil, recorded returns, contributing FCs and days with or without entries. Dates use local time. Today and partly included boundary periods are marked incomplete. Dots show recorded returns worth **0 gil**, while hatching marks days **without recorded returns**. Click the chart heading to collapse it. Chart visibility saves automatically.

FC visibility, favorites, and display preferences are labeled **Saved automatically**. Hidden FCs remain in FC Setup’s visibility list and selector, but are excluded from every other fleet page, total, chart, warning, and forecast. **Show all** restores every tracked FC, including when all are hidden. [Farming builds](#choosing-an-fcs-farming-build) have their own **Apply build** button. Other edits use **Save changes** and **Discard changes**. **Use global target and strategy** changes only those two FC overrides. Global **Reset defaults** remains a staged, confirmed preview.

## Progressive calculations

In **FC Setup → Submarine assignments**, **Automatic** assigns Leveling below the FC target and Farming at or above it. An explicit assignment overrides that choice. The **Leveling** page shows FCs with at least one leveling submarine. Expand a mixed FC to see every submarine's role and current trip. Farmers and paused submarines show **Excluded from leveling**. Their active voyages can still unlock sectors for the fleet.

An explicitly leveling submarine at or above target shows **Target reached**. Like a paused submarine, it has no action in port. A known voyage still appears in the return list and shows **Collect only** when ready.

The active strategy uses its own maximum voyage duration. Switching between **Recommended** and **Custom** preserves both values. An FC strategy override uses the cap for that strategy.

The Leveling and Operations rows show expected EXP and rank for a single return. The detailed forecast can group repeated trips and shows their combined EXP. Remaining leveling voyages include a known voyage in progress until SubmarineTracker records collection.

If the tracker database is missing or unreadable, the planner shows the last loaded fleets with their observation time. Check **Settings → Data source** and select **Retry refresh** once the database is available. A successful read of an empty database clears the old fleet list.

Forecasts run one visible FC at a time so a difficult fleet cannot consume the entire refresh deadline. Forecast-backed views list all visible tracked FCs immediately, mark each one as queued or calculating, and publish completed results without waiting for the remaining FCs. FCs already at the target rank are handled first, followed by leveling FCs closest to the target.

**Limits → Per-FC time limit** bounds each FC independently. When an FC times out, calculation continues with the next FC. **Keep last complete** retains a finished estimate only when the tracked fleet data and effective simulation settings still match. **Show partial** displays the latest partial result. Expand the FC in Operations or Leveling for simulation coverage, stop reasons and the date of any retained forecast. A failed route search identifies the submarine and any active duration limit.

While the window is open, the planner checks SubmarineTracker's database every few seconds. After about 10 seconds without changes, it recalculates only affected FCs. Unchanged complete forecasts appear as **Up to date**. **Waiting for SubmarineTracker** means the planner is waiting for the recorded collection, rank or unlock outcome. The planner reuses unchanged fleet and fuel calculations in memory while countdowns and return states advance.

Reloading the plugin, selecting **Refresh** or running `/seta refresh` starts a full calculation. During a refresh, **Cancel** can stop the history read or forecast while keeping compatible results. Automatic updates pause after a failed or cancelled refresh. Select **Refresh** to retry.

## Recorded income

**Income → History** shows coverage even with the chart collapsed. **History unavailable** means the planner could not read the data. Check **Settings → Data source** and refresh. **Partial history** shows the included FC count and **Known gross gil**. Expand affected FCs for details. A readable period with no returns shows **—**. Recorded returns with no tracked salvage show **0** gross gil.

The chart counts every recorded return. **Salvage returns** counts voyages containing at least one tracked accessory. **Gil / salvage return** divides gross gil by the salvage return count. For example, one return worth 100,000 gil and one empty return yield 100,000 gil per salvage return. Without any salvage returns, the daily and per-salvage averages show **—**.

Daily averages divide recorded gross gil by elapsed days since the first salvage return in the selected period, with a **24-hour minimum**. For example, an FC with 587,500 gil from its first returns shows 587,500 gil/day during the first day. After 48 hours with no further salvage, it shows 293,750 gil/day. Each FC uses its own earliest salvage return. The overall average starts with the earliest one across included FCs.

History counts valid primary and additional loot entries from SubmarineTracker's local database. Only the following eight salvage accessories contribute to gross NPC sale value.

| Item | NPC sale price |
| --- | ---: |
| Salvaged Ring | 8,000 gil |
| Salvaged Bracelet | 9,000 gil |
| Salvaged Earring | 10,000 gil |
| Salvaged Necklace | 13,000 gil |
| Extravagant Salvaged Ring | 27,000 gil |
| Extravagant Salvaged Bracelet | 28,500 gil |
| Extravagant Salvaged Earring | 30,000 gil |
| Extravagant Salvaged Necklace | 34,500 gil |

Prices are read from the installed game's item data, with the table above used as an offline fallback. The displayed amount is gross NPC sale value, not proof that the items were sold and not net profit after repairs or other expenses. It covers only voyages present in SubmarineTracker history; voyages from before the tracker recorded loot cannot be reconstructed.

## Projected income

Open **Income → Projection** to estimate gross NPC salvage value over **30, 90, or 365 days** at your current farming pace. The default horizon is **365 days**. The Income view, projection horizon, projection-chart visibility, and **Allow previous-rank approximations** toggle are **Saved automatically**, independently of staged FC or global settings. The approximation toggle is enabled by default, including when upgrading an existing configuration.

Only submarines whose effective role is **Farming** contribute. Mixed FCs include their farmers; leveling and paused submarines are excluded. The planner uses each farmer's pinned route, or its current ordered SubmarineTracker route, with its current build. The full cycle includes voyage duration plus the saved submarine collection delay, falling back to the global delay.

The estimate uses valid recorded returns from the **last 90 days**, including returns worth **0 gil**. The route's unordered sector set must match; the ordered current/pinned route determines duration. At least **10 matching returns** are required in the chosen sample. The planner chooses the first sufficient sample in this order:

1. This submarine's history matching its exact current surveillance, retrieval, and favor.
2. History matching those current stats pooled across all visible FCs.
3. This submarine's compatible history from the immediately previous rank, when approximations are enabled.
4. Compatible previous-rank history pooled across all visible FCs.

For a previous-rank approximation, the planner resolves today's parts at **current rank minus one**. Only returns recorded at that rank, with exactly those surveillance/retrieval/favor values and the same sector set, qualify. For example, a rank-144 submarine with stats **203/254/223** can use rank-143 history with **203/252/222** if that is what its current parts resolve to at rank 143. This matches recorded stats; it does not reconstruct or assert identical historical parts. The planner does not search older ranks or combine insufficient exact and previous-rank samples to reach ten. Disable the toggle to require exact current stats only.

Pooling includes this submarine's returns exactly once. Historical returns remain usable even if their submarine is now leveling or paused. Hidden FCs never contribute. An FC's Income shortcut narrows displayed totals while retaining the visible-FC comparison pool. Exact matches always take priority; an approximation automatically switches to exact matching once enough exact history is available.

Average gil per voyage is the sample's gross salvage value divided by all matching returns. Estimated gil per day divides that average by the **current** full cycle length in days; the period total multiplies by 30, 90, or 365. A previous-rank approximation reuses its historical average without adjusting for changed stats, and still uses today's speed, ordered route, and collection delay. Fractional cycles are intentional: this is a steady estimate, not an exact collection schedule. For example, four submarines averaging 100,000 gil each per 48-hour cycle produce an estimated **73 million gil over 365 days**.

Missing setup or fewer than 10 returns in every eligible sample produces an unavailable estimate, not zero income. Route changes can still leave too little history: four returns on a new route remain insufficient even when the old route has many recorded voyages. A build change, a larger rank gap, or history older than 90 days can also prevent a fallback.

The **Farming subs** card shows how many farmers have an estimate, with the exact and previous-rank counts together. An FC marked **Approx.** uses previous-rank history. **Partial** means the total excludes some farmers who lack estimates. Both can apply at once. Hover an FC for its counts or expand **How estimates work** for the assumptions.

Expand an FC for values and reasons. When every estimate matches current stats, **Exact stats** appears once above the table. Otherwise the **Basis** column identifies exact, approximate and unavailable results. Hover a submarine name, its figures or its sample count for current and sample stats, reference rank, sample dates, contributing FCs and the source of the history. Sample counts describe the returns used. They do not measure confidence in future earnings.

The Projection chart starts collapsed unless you have a saved preference. History starts open and remembers its own setting. Select **Daily estimate** for the 30- and 90-day charts or **Monthly estimate** for 365 days. Each bar distributes the same daily rate over elapsed time. An asterisk marks partial periods. The total matches the summary, including approximations. Hover a bar for its dates, amount and matching history. Dates use your local timezone and account for calendar month lengths, leap days and daylight-saving changes. The bars do not predict collection times.

The projection assumes current ranks, builds, routes, and collection delays continue; fuel is replenished; and there is no additional downtime. It is independent of current fuel stock and leveling forecast completion. Future leveling, upgrades, newly unlocked routes, manual income overrides, and expenses are not modeled. Values remain gross NPC salvage value, not proof of sales or net profit. Incomplete history can affect the estimate, and all processing stays local.

## Character wallets and FC chest gil

Open **Income → Balances** to see character wallets and FC chest gil separately, with a combined recorded total for each visible FC. Select **When balances update** for observation rules. Expand an FC for a table of each character or source, its gil, and when it was last observed. **FC chest** uses the same row layout as the characters. Favorites, FC visibility, and selected FC scope apply to this view.

**If your main has no FC**, log in on that character, click **Balance** in the header and check **Include** beside the character under **Unassigned wallets**. Its gil now counts toward **Character wallets** and **Recorded total** in the overall view. It stays separate from every individual FC total.

Wallets in visible FCs start checked. Unassigned wallets start unchecked. Clear **Include** on any wallet to stop counting it while keeping its last balance and future updates. You can change this even while logged in. Choices save automatically and follow the character across logins and FC changes. If a character joins a visible FC, its selected wallet counts once under that FC. Hiding the FC also hides its wallets and chest.

Wallet gil is observed while a character is logged in. FC chest gil is recorded only when its chest is open and ready, with a valid matching FC identity. Log into each character and open each FC chest at least once to populate the view. After switching characters or closing a chest, its last recorded amount and timestamp remain available. This uses the same local observation pattern as fuel tracking; AutoRetainer is not required.

An unobserved amount displays **—**, while a recorded empty wallet or chest displays **0**. Known recorded totals include only observed amounts, and partial coverage is identified. Coverage describes recorded characters, not the FC's full membership. Unassigned characters are shown separately and excluded from FC totals. Retainer gil, salvage income, and projected earnings are excluded from these balances.

Snapshots may have been recorded at different times. Transfers between characters and the FC chest can temporarily make their combined recorded total inaccurate until the affected balances are observed again. Use the individual observation times when assessing freshness. Opening the planner or recalculating forecasts does not make an offline balance current.

To delete an outdated wallet, select **Forget** on an offline character's row and confirm. This clears its local snapshot and **Include** choice. The next login records the wallet again with the default for its FC status. In-game gil is unaffected.

Balances are stored locally in `gil-balances.json` in the plugin configuration directory. Each character is identified by its content ID and each chest by its numeric FC ID, so observing several characters in one FC does not count the chest more than once. No balances are uploaded.

If a character stays unassigned despite being in a tracked FC, run `/seta balance-debug` while logged in on that character. It prints the latest observation time, the FC-association decision, both sources of home/current world IDs, FC tag/name availability, and the proxy and recorded FC IDs to chat and the plugin log. Share that output with a bug report to identify the failing check. This command does not change the recorded association or request game data.

FC matching does not require the game's FC name to be loaded. If a wallet was previously left unassigned for that reason, its association updates automatically when the character is on its home world with an FC tag and a valid FC ID. No balance reset is needed.

## Inventory and submarine upgrades

### Planning a new fleet

Open **Inventory → Watchlist** or choose **Manage inventory watchlist** from **FC Setup**. No house, workshop or submarine is required.

1. On a character’s home world, choose **Add current FC**. Use **Add a known FC…** to select another recorded FC by tag while the character is offline. The planner records the tag during a home-world login even with the window closed and the FC off the watchlist. If you see **FC of** followed by a character name, log in once on a member of that FC after updating. Both options match inventory and Tracker data by game FC ID, even after a tag change.
2. If the FC is still an idea, choose **Plan an FC by name** and enter its name or tag and world. This plan has no stock until you choose **Link to an FC…** and confirm the match. Two FCs can share a tag and world. Linking keeps your planned fleet size unless the selected FC already has a larger saved size.
3. **Fleet size** defaults to four submarines for new FCs, including those added by Tracker. Choose a smaller total if needed. Select **View parts** for the starter list or **Full profile** to include future upgrades. With four planned submarines and an SSSS starting build, you need four Shark hulls, four sterns, four bows and four bridges before counting stock.

As Tracker finds submarines, each takes one planned slot. With a target of four and one tracked submarine, the planner uses that submarine’s fitted parts and plans three rank 1 builds. Paused submarines also occupy a slot. **Tracked only** stops planning extra submarines. If a previously tracked fleet is missing from the current data, **Awaiting sync** keeps it from appearing as a new fleet.

**Automatically add new Tracker FCs** starts enabled. Turn it off to choose future additions yourself. Existing watchlist choices stay in place and linked FCs continue to sync. **Remove** takes an FC off the inventory watchlist across refreshes and restarts. It keeps recorded stock and Tracker data intact. You can add a known FC again. Removing an unlinked name-only plan deletes that plan.

Watchlist changes save immediately. Planned submarines affect Inventory only. FCs hidden in **FC Setup** stay hidden in part totals until you choose **Show FC**, which restores visibility on all fleet pages.

### Keeping an FC’s current builds

If an FC’s submarines use different builds and you want to keep them as they are, check **Ignore for crafting** beside the FC in **Inventory → Watchlist** or under **FC Setup → Inventory**. The choice saves immediately. The FC stays on the watchlist, and its bags, chest and retainers continue to update in **Stored parts**.

The planner skips that FC in **Next change**, **Full profile**, **Missing only** and the **Craft list**, including copied totals. Its stock stays with that FC. Fleet visibility, roles, forecasts, fuel and income are unchanged. Clear the checkbox to resume planning with the saved fleet size and farming build. When linking a plan, the resulting FC stays ignored if either entry was ignored.

### Choosing an FC’s farming build

Open **FC Setup** for a tracked FC or **Inventory → Watchlist** for any watched FC. Select **Farming build**, then **Use a fitted build…** to copy a tracked submarine's equipment, or enter a code in hull, stern, bow, bridge order. Check the part names and choose **Apply build**. **Use profile** clears the override. Both actions save immediately, independently of other FC Setup edits.

Use S for Shark, U for Unkiu, W for Whale, C for Coelacanth and Y for Syldra. A single `+` modifies the preceding part. For example, `W+SCC` has a modified Whale hull. The suffix `++` in `WSCC++` means all four parts are modified.

Automatic and planned submarines switch to the override at the FC's saved target rank. An explicit **Farming** assignment uses it immediately. Explicit **Leveling** continues to follow the saved rank profile and **Paused** keeps its fitted parts. If your profile switches to WSCC at rank 90, use a target of 90 to replace that step for an automatic submarine. The override affects parts planning only. Income, route checks and fuel estimates continue to use actual equipment.

A name-only plan keeps its farming build when linked, unless the destination FC already has its own override. In that case the existing FC's build wins.

### Combining shortages across FCs

Open **Inventory → Craft list**. **Next change only** includes each submarine’s next replacement or starter set. **Full profile** includes all remaining upgrades. The list covers visible watched FCs unless you selected **Ignore for crafting**. A search in another Inventory view leaves these totals unchanged.

Each FC uses its own fitted parts and recorded stock first. If one FC is short two Unkiu bows and another is short one, the list shows three. Spare bows in a third FC stay with that FC. Hover a part to see quantities by FC and world. **FC breakdown** toggles the individual shares on screen and in **Copy list**.

An asterisk marks FCs without a stock scan. **Up to** assumes those FCs have no spare stock. **Partial totals** means some builds or Tracker data are unavailable. Known shortages still count. Check the affected FCs in **Next change** or **Full profile** before crafting.

### Recording stock and checking upgrades

Log in on each character on their home world. **Bags** counts submarine parts in all four regular inventory pages automatically, even with the inventory and planner windows closed. The last count stays with that character's FC after logout. An Unkiu bow carried by an alt in the same FC covers one SSUS upgrade.

Open each accessible FC chest item tab and each retainer's regular inventory for a couple of seconds. The planner checks the character and the open storage together and records each source after two matching reads. Leave the storage open briefly after moving items so both sides update. If you closed it immediately, reopen it to avoid counting the same part twice.

Open **Inventory → Stored parts** and expand an FC to see hulls, sterns, bows and bridges by location. Search by character or retainer name and hover a part to see who holds it. A dash means no scan of that source type. Zero means no matching parts in the sources scanned. The planner keeps the last recorded counts for closed tabs and offline characters and retainers. Saddlebags, equipment and market listings are excluded from stored counts.

**Next change** compares Submarine Tracker's fitted parts with the build for each current rank. If the build already matches, it looks ahead to the next change. **Full profile** covers every remaining change through the game's rank cap, including farming builds. Both views use **Settings → Build profile** even with Recommended leveling. The ETA preset stays unchanged. Paused submarines keep their parts and are excluded from planning. A missing rank or incomplete set of fitted parts is flagged for review.

For example, enter the four letters in hull, stern, bow, bridge order. Set the end of the SSUW range to 89 before adding WSCC at 90. Save the changes.

| Rank | Build | Parts to fit when switching from the previous row |
| --- | --- | --- |
| 1–14 | SSSS | Starting Shark set |
| 15–24 | SSUS | Unkiu bow |
| 25–89 | SSUW | Whale bridge |
| 90–999 | WSCC | Whale hull, Coelacanth bow and Coelacanth bridge |

Select **Missing only** to narrow the list. An equipped part that stays in place costs nothing. Two submarines moving to SSUS need two Unkiu bows, so one spare leaves one missing. **Reuse** credits parts coming off other submarines when their changes occur at the same or fewer ranks away. The estimate assumes equal rank progress across the FC. Check the listed swaps if one submarine levels more slowly. **Full profile** counts the most copies required at once. Standard and modified parts count separately. Only this FC's last recorded stock offsets its shortages. With no scans, **Up to** shows the maximum you might need.

The local file `submarine-parts.json` stores part counts, scan times, numeric FC IDs and tags, tab numbers, character and retainer IDs, names and home world. Scanning the same tab on an alt replaces the shared record. When the planner confirms a change in FC membership, the character's bags and saved retainers move together. Leaving an FC removes those counts from its totals. Travel or temporarily unavailable membership data leaves the previous records intact. **Forget** removes one local record at a time. Switch characters first to forget an offline character's bags. Logging back in refreshes them.

## Farming cycles and fuel runway

Farmers use their pinned farming route or, without a pin, the ordered route recorded by SubmarineTracker. A pin applies to future departures. The planner checks it against the current build, rank, range and FC unlocks. **Review pin** means the route is invalid or cannot be verified. The current paid voyage stays visible. Until you fix the problem, the planner withholds the resend recommendation, the FC's purchase estimate and that submarine's income projection. Edit or clear the pin in **FC Setup**, or refresh missing unlock data.

To change the wait after a future farming return, open **FC Setup → Submarine assignments**. Under **Assignment / delay**, clear **Use global** on a farming row, enter minutes (zero allows immediate departure), then **Save changes**. Recheck **Use global** to inherit future global changes. The override affects fuel schedules and projected income only. Leveling always uses the global delay.

**Automatic** uses the live character in the FC or a single matching stored observation. With multiple offline candidates, choose **Observed character** or **Manual count**. Automatic safety stock reserves enough tanks for one complete resend of every active farmer. You can also set a fixed reserve. Operations estimates remaining full-fleet trips, time above safety stock and the refill deadline.

For fuel, the planner reads only the inventory of the character currently being played. It keeps a local `workshop-fuel-observations.json` file in its plugin configuration directory so that character's last observed ceruleum tank count remains available after switching characters. The file stores the character content ID, character name and world, FC ID, observed tank count, and observation timestamp. To remove an offline character's count, select **Forget stored observation** in **FC Setup → Ceruleum stock** and confirm **Forget**. **Cancel** keeps the record. No observations are uploaded.

## Local storage notices

Fuel views, **Inventory** and **Income → Balances** warn when their local records could not be loaded or saved. If a file cannot be loaded, the planner protects it, keeps new observations temporarily and disables changes such as **Include** and **Forget** for that file. Check the plugin log, fix the file issue and reload the plugin.

If a save fails, the notice shows the next automatic retry time. The planner retries after 30 seconds and again on unload if needed. Removed records can reappear if the plugin closes before a successful save.

## Probabilistic unlock forecasts

The planner runs up to 256 repeatable simulations. It can stop early once percentile estimates stabilize after at least 64 trials. A normal fleet ETA and likely range require at least 64 trials, all reaching the target within limits, and no timeout.

For a **Partial** or **Timed out** forecast, check how many simulations reached the target out of all attempts and why the others stopped. When at least 64 finish but others fail, a **Conditional estimate** or **Conditional range** describes only completed simulations. Slower outcomes may be missing. Individual submarines can still have reliable estimates when a fleetmate falls short.

The forecast uses the following terms.

- **P50 / Median** is the time by which half the modeled outcomes finish.
- **P10–P90** covers the middle 80% of modeled outcomes.
- **Unlocks in progress** shows the submarines visiting an unlock source and their combined modeled chance.
- **Conditional routes** depend on discovering the required sector during the simulation.

The default discovery chance is **33% per eligible source visit**. This is a community-informed forecasting assumption, not an official game value, and can be changed under **Routes → Unlock chance per visit**. Square Enix confirms that discovering sectors can require repeated voyages in the [official Patch 4.2 notes](https://fr.finalfantasyxiv.com/lodestone/topics/detail/75c691f90f4a7da3907f0671ac33e139e9792abf); the [FFXIV Submarine Builders guidance](https://ffxivarchive.neocities.org/submarine) describes sector unlocking as flat RNG unaffected by submarine stats.

The plugin performs no runtime web requests. Loot history and all calculated gil totals remain local; the plugin does not learn from, upload, or otherwise transmit them.
