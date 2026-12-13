# Submarine ETA Planner user guide

Detailed behavior, forecasting assumptions, and data handling for version 1.2.12. For installation and first steps, see the [README](../README.md).

## Defaults and saved settings

Fresh installations start with target rank 90, Recommended leveling, FC-wide fleet simulation, a 120-minute collection delay, no voyage-duration cap, a 33% unlock chance, and a 20-second per-FC calculation limit. Existing saved settings are never replaced during an update.

**Reset defaults** asks for confirmation before loading defaults across every settings category. The reset remains staged so you can inspect each tab, adjust values, select **Save changes**, or use **Discard changes** without changing the saved configuration.

## Compact fleet workspace

The installed plugin version appears at the bottom of the sidebar. When the window is narrow and the sidebar shows only icons, hover the ship icon to see it. Include this version in bug reports.

Until SubmarineTracker has recorded at least one FC's submarines, each page shows **No submarines tracked yet** with any database warning. If SubmarineTracker already lists your submarines, check **Settings → Data source**.

The header shows **Known recorded gil**, the combined last observed character wallets and FC chests across all visible FCs. This total stays independent of Operations search, role, sort, attention filters, and an individual FC's Income scope. Hidden FCs and unassigned characters are excluded. Click the total to open **Income → Balances** with the individual FC scope cleared. Hover it for separate wallet/chest amounts, observed-wallet and chest coverage, and freshness details. At narrow widths, the block moves below the title.

The header identifies partial coverage when amounts are missing. No recorded amounts display **—**, while an observed total of zero displays **0**. Its balance observations are separate from the forecast snapshot time: **Refresh** recalculates forecasts and does not make an offline wallet or closed chest current.

Operations shows submarine, status, return time, route, and next action. Expand a submarine to inspect rank, build, expected EXP, target ETA, uncertainty, and missing-data explanations. At narrow widths, route and action move beneath the submarine row. Current voyages and proposed or pinned next routes are labeled separately; workshop actions must still be performed in game.

Choose **Time left** or **Local return** beside the fleet count in Operations. The planner remembers the choice. **Time left** is the default and shows total remaining hours and minutes, such as **30h 45m**. **Local return** shows a day and local clock time, such as **Tomorrow 06:45**. If every submarine in the FC returns on the same day, the row shows the day once. Expand the FC to see both readings with your selection first.

Collapsed rows keep ranks and returns in submarine ID order, even when expanded rows reorder by action. Blue indicates a voyage underway. Brighter cyan marks returns within the selected window. **Ready** means a voyage can be collected, **Idle** means the submarine is in port, and **Paused** marks a paused submarine in port. Paused submarines at sea still show their return. Narrow windows wrap the times onto additional lines. Hover over the heading for every name, rank, role and known return.

Turn on **Compact rows** next to the time controls or in **Settings → Display** to fit more fleets on screen. It reduces vertical spacing in Operations, including expanded submarine rows and the return timeline. Text size and both time readings stay the same. The option starts off and saves automatically.

Select **Returning within** and then **Show return timeline** to see individual arrivals across the matching FCs in chronological order. Each submarine has its own entry, even when several return together. Choose **Show fleet rows** to see the rest of each FC again.

Attention counters apply after the FC search and role filter. Selecting one filters FC groups while retaining their submarine companions; selecting it again clears it. Voyage counters count submarines (including paused assignments with relevant voyage states). **Returning within 4h** counts known current-voyage returns after now and up to the selected number of elapsed hours ahead, including the exact upper boundary. Already collectible submarines appear only under **Ready to collect**. Choose **1h, 2h, 4h, 8h, or 24h** with the adjacent dropdown; the default is **4h**. The window advances automatically across midnight and clock changes. Its duration is **Saved automatically** for all fleets and remembered across plugin restarts; clearing filters preserves it. Changing the duration updates the counter, filtered fleets, and highlighted submarines together without refreshing forecasts or changing staged settings. Fuel/setup counters count FCs with active farming assignments; missing or stale information is not treated as zero stock.

Operations and Leveling keep independent searches and scroll positions. The FC selectors in FC Setup and Unlocks accept an FC tag, world or submarine name. The Operations controls stay above the scrolling list when space permits.

FC headers include independent favorite stars. Expanded groups provide **Setup**, **Unlock map**, and **Income** shortcuts for that FC. Use **Back to Operations** or **Back to Leveling** to return to the list. An Income shortcut temporarily shows one FC regardless of the saved role filter. **Show all FCs** restores the overview. Ordinary navigation retains unsaved edits. Opening a different FC's setup offers **Save changes**, **Discard changes**, or **Cancel**.

Healthy fuel appears as a short expandable summary. Low, critical, and unavailable fuel remain visible in collapsed Operations headers. Expand **Fuel details** for stock source, observation age, reserve, consumption, and refill deadlines; **Fuel setup** opens the matching settings. FCs without active farming submarines do not show a farming-fuel panel.

**Tanks to buy** in **Fuel details** and **FC Setup → Ceruleum stock** shows how many additional tanks would cover **1, 3, 6 or 12 calendar months** for that FC. Choose one amount. Each includes the safety stock and deducts the available inventory once. A zero means the current stock covers the period. If the stock cannot be verified against known departures or a farming route is incomplete, the planner withholds the amounts.

Each estimate counts scheduled sends from now up to the corresponding UTC calendar date, excluding a send exactly at the end. Hover over the amount for the local cutoff. Voyages at sea have already been paid for. Each submarine resumes on its own schedule, with its own collection delay. Longer estimates assume the same farming assignments, routes and delays throughout. The seven-day low-fuel warning is independent of these purchase estimates.

On **Unlocks**, search sector codes or names across all maps, click a sector to keep its details open, and follow prerequisite links between maps. **Remaining only** keeps required path context and any explicitly selected sector visible. Unknown tracker unlock state disables this filter.

Operations and Income fleet headings keep **FC tag** and **World** in separate aligned columns. Income keeps those identity columns sized to their text, with gross gil, recorded average/day, and voyage count spread evenly across the remaining width. These three headings and number groups are centered within their columns; numbers align to a shared right edge within each group. Narrow windows wrap the figures below FC tag and World. Expand an FC for the full submarine table and history coverage. Detail columns size automatically to the contents and window, with horizontal scrolling when needed to keep submarine names readable. These remain recorded gross NPC salvage values, with the existing calculation rules.

Income also shows one collapsible chart below the summary cards. It follows the selected fleets, FC scope, and existing rolling period; its gross total matches the summary. Short periods use daily bars, 1 year uses calendar weeks starting Monday, and Lifetime switches from days to weeks to months as its span grows. Hover a bar or gap for exact gil, recorded returns, contributing FCs, and days with/without entries. Dates use your local timezone; today and partly included boundary periods are marked incomplete. Dots show recorded returns worth **0 gil**, while hatching marks days **without recorded returns**—absent entries are not assumed to be zero income or complete history. Chart return counts include zero-salvage returns; the existing summary voyage count and average coverage still begin with salvage returns. Click the chart heading to collapse it; visibility is **Saved automatically** and does not change staged settings or refresh forecasts.

FC visibility, favorites, and display preferences are labeled **Saved automatically**. Hidden FCs remain in FC Setup’s visibility list and selector, but are excluded from every other fleet page, total, chart, warning, and forecast. **Show all** restores every tracked FC, including when all are hidden. Other edits use **Save changes** and **Discard changes**. **Use global target and strategy** changes only those two FC overrides. Global **Reset defaults** remains a staged, confirmed preview.

## Progressive calculations

An idle paused submarine contributes no immediate action. Its current voyage still counts toward returns and collections. When a calculation times out, expand the FC on Operations or Leveling to check whether the planner kept an earlier estimate and when it was calculated. A failed route search identifies the submarine and any active duration limit.

The active strategy uses its own maximum voyage duration. Switching between **Recommended** and **Custom** preserves both values. An FC strategy override uses the cap for that strategy.

The Leveling and Operations rows show expected EXP and rank for a single return. The detailed forecast can group repeated trips and shows their combined EXP. Remaining leveling voyages include a known voyage in progress until SubmarineTracker records collection.

If the tracker database is missing or unreadable, the planner shows the last loaded fleets with their observation time. Check **Settings → Data Source** and select **Retry refresh** once the database is available. A successful read of an empty database clears the old fleet list.

Forecasts run one visible FC at a time so a difficult fleet cannot consume the entire refresh deadline. Forecast-backed views list all visible tracked FCs immediately, mark each one as queued or calculating, and publish completed results without waiting for the remaining FCs. FCs already at the target rank are handled first, followed by leveling FCs closest to the target.

The **Limits → Per-FC time limit** setting bounds each FC independently. When an FC times out, calculation continues with the next FC. **Keep last complete** retains a finished estimate only when the tracked fleet data and effective simulation settings still match. **Show partial** displays the latest partial result. Without any completed trials the fleet ETA and likely range are unavailable. Individual submarines that reached their targets can still have estimates. Probability sampling stops early after at least 64 trials when the P10, P50, and P90 estimates have stabilized. Uncertain forecasts may continue up to 256 trials.

While the window is open, the planner checks SubmarineTracker's database every few seconds. Once it has stopped changing for about 10 seconds, the planner compares a semantic fingerprint for each FC and recalculates only changed fleets automatically. Automatic updates pause after a failed or cancelled refresh until the next successful refresh. Unchanged complete forecasts appear immediately as **Up to date**. An FC with a voyage that has just returned is held as **Waiting for SubmarineTracker** until the tracker records its new rank and unlock outcome. The cache is memory-only, so reloading the plugin starts a full forecast. The header **Refresh** action and `/seta refresh` also intentionally perform a full recalculation.

## Recorded income

Daily averages divide recorded gross gil by elapsed days since the first tracked salvage return within the selected period, using a minimum averaging period of **24 hours**. For example, an FC with 587,500 gil from its first returns shows 587,500 gil/day during the first 24 hours; after 48 hours with no further salvage, it shows 293,750 gil/day. After the first day, fractional elapsed days are used. FC and summary averages use one shared period starting with their earliest included salvage return. The summary's averaging period includes this minimum; the first and last return dates show the actual recorded history. Empty salvage history has no coverage or daily income.

The Income view reads valid primary and additional loot entries from SubmarineTracker's local history and attributes them by FC, submarine, route, and voyage return. It reports gross gil, recorded gil per day, gil per voyage, voyage count, and history coverage. Voyage counts and coverage begin only with returns containing at least one of the tracked salvage items, so earlier leveling voyages do not dilute farming income. It totals only the eight market-prohibited salvage accessories used for direct NPC gil farming:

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

Open **Income → Projection** to estimate gross NPC salvage value over **30, 90, or 365 days** at your current farming pace. The default horizon is **365 days**. History retains its existing calculations and controls. The History/Projection selection, projection horizon, projection-chart visibility, and **Allow previous-rank approximations** toggle are **Saved automatically**, independently of staged FC or global settings. The approximation toggle is enabled by default, including when upgrading an existing configuration.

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

Submarine rows identify **Exact stats**, **Approximate**, or **Unavailable** in the Basis column. The overall summary and chart show the exact/approximate coverage breakdown; each FC's breakdown is available in its header tooltip. FC lists stay compact without a separate breakdown line beneath each header. **Partial** means some farmers remain unavailable; a partial total can also include approximations. Expand an FC for values and reasons; hover the figures, Basis, or sample count for current/sample stats, reference rank, sample dates, contributing FC count, and own/pooled provenance. Available sample counts describe only the returns actually used; separate pooled exact/previous-rank counts explain shortages. Sample counts describe supporting history, not statistical confidence, and “Exact stats” does not guarantee exact future earnings.

The collapsible chart uses daily bars for 30/90 days and calendar months for 365 days. Bars distribute the same estimated daily rate across elapsed time, with partial boundary periods marked `*`; the total matches the summary, including approximations. The chart and its tooltips identify when previous-rank approximations contribute. Dates use your local timezone. Calendar months, leap days, and daylight-saving changes are prorated by elapsed time. These bars are estimates, not recorded income or scheduled collections.

The projection assumes current ranks, builds, routes, and collection delays continue; fuel is replenished; and there is no additional downtime. It is independent of current fuel stock and leveling forecast completion. Future leveling, upgrades, newly unlocked routes, manual income overrides, and expenses are not modeled. Values remain gross NPC salvage value, not proof of sales or net profit. Incomplete history can affect the estimate, and all processing stays local.

## Character wallets and FC chest gil

Open **Income → Balances** to see character wallets and FC chest gil separately, with a combined recorded total for each visible FC. Expand an FC for a table of each character or source, its gil, and when it was last observed. **FC chest** uses the same row layout as the characters. Favorites, FC visibility, and selected FC scope apply to this view.

Wallet gil is observed while a character is logged in. FC chest gil is recorded only when its chest is open and ready, with a valid matching FC identity. Log into each character and open each FC chest at least once to populate the view. After switching characters or closing a chest, its last recorded amount and timestamp remain available. This uses the same local observation pattern as fuel tracking; AutoRetainer is not required.

An unobserved amount displays **—**, while a recorded empty wallet or chest displays **0**. Known recorded totals include only observed amounts, and partial coverage is identified. Coverage describes recorded characters, not the FC's full membership. Unassigned characters are shown separately and excluded from FC totals. Retainer gil, salvage income, and projected earnings are excluded from these balances.

Snapshots may have been recorded at different times. Transfers between characters and the FC chest can temporarily make their combined recorded total inaccurate until the affected balances are observed again. Use the individual observation times when assessing freshness. Opening the planner or recalculating forecasts does not make an offline balance current.

To remove an outdated wallet, such as an alt that left the FC, select **Forget** on its row and confirm. This deletes only the planner's local snapshot and performs no game action; the wallet is recorded again if that character logs in. The character currently logged in cannot be forgotten.

Balances are stored locally in `gil-balances.json` in the plugin configuration directory. Each character is identified by its content ID and each chest by its numeric FC ID, so observing several characters in one FC does not count the chest more than once. No balances are uploaded.

If a character stays unassigned despite being in a tracked FC, run `/seta balance-debug` while logged in on that character. It prints the latest observation time, the FC-association decision, both sources of home/current world IDs, FC tag/name availability, and the proxy and recorded FC IDs to chat and the plugin log. Share that output with a bug report to identify the failing check. This command does not change the recorded association or request game data.

FC matching does not require the game's FC name to be loaded. If a wallet was previously left unassigned for that reason, its association updates automatically when the character is on its home world with an FC tag and a valid FC ID. No balance reset is needed.

## Farming cycles and fuel runway

If the planner cannot read the saved fuel file, it leaves the file untouched and suspends fuel saves until the plugin reloads. If a write fails after a successful load, the planner retries after 30 seconds and again on unload if needed.

Submarines assigned the Farming role use their pinned farming route or their current ordered SubmarineTracker route for recurring-cycle projections. The planner validates the effective route, build, sectors, fuel cost, and duration before forecasting departures. Current voyages are treated as already paid; future sends are grouped around their configured collection delays.

FC Setup can resolve ceruleum stock automatically from one matching local observation, use a selected observed character, or use a manual value. Automatic safety stock reserves enough tanks for one complete resend of every active farming submarine; a fixed reserve can be used instead. Operations then shows tanks per full-fleet send, full-fleet sends remaining, approximate time above safety stock, and the estimated refill deadline. These are planning estimates based on the configured routes, timings, and last known stock, not automated workshop actions.

The planner reads only the inventory of the character currently being played. It keeps a local `workshop-fuel-observations.json` file in its plugin configuration directory so that character's last observed ceruleum tank count remains available after switching characters. The file stores the character content ID, character name and world, FC ID, observed tank count, and observation timestamp. Stored observations can be forgotten from FC Setup and are never uploaded.

## Probabilistic unlock forecasts

Sector discovery is not guaranteed. The planner runs 64 to 256 deterministic, repeatable simulations using the FC-wide unlocked-sector state and every known active voyage. It stops when the percentile estimates stabilize or the per-FC calculation deadline is reached; insufficient samples produce an explicit partial forecast. It reports:

- **P50 / Median**: half of modeled outcomes finish by this time.
- **P10-P90**: the likely range containing the middle 80% of modeled outcomes.
- **Unlocks in progress**: the submarines currently visiting an unlock source and their combined modeled chance.
- **Conditional routes**: routes that become available only in simulation outcomes where the required sector was discovered.

The default discovery chance is **33% per eligible source visit**. This is a community-informed forecasting assumption, not an official game value, and can be changed under **Routes → Unlock chance per visit**. Square Enix confirms that discovering sectors can require repeated voyages in the [official Patch 4.2 notes](https://fr.finalfantasyxiv.com/lodestone/topics/detail/75c691f90f4a7da3907f0671ac33e139e9792abf); the [FFXIV Submarine Builders guidance](https://ffxivarchive.neocities.org/submarine) describes sector unlocking as flat RNG unaffected by submarine stats.

The plugin performs no runtime web requests. Loot history and all calculated gil totals remain local; the plugin does not learn from, upload, or otherwise transmit them.
