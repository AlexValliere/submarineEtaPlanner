# Submarine ETA Planner user guide

Detailed behavior, forecasting assumptions, and data handling for the planner. For installation and first steps, see the [README](../README.md).

## Defaults and saved settings

Fresh installations start with target rank 90, Recommended leveling, FC-wide fleet simulation, a 120-minute collection delay, no voyage-duration cap, a 33% unlock chance, and a 20-second per-FC calculation limit. Existing saved settings are never replaced during an update.

The [Settings](#settings) page shows a **Default** link beside every setting that differs from these. **Reset everything** brings all of them back at once, builds included. Nothing is saved until you choose **Save**, so look through the views first, or choose **Discard** to keep what you had.

## Finding your way around

The sidebar opens every page and shows what needs you: the FCs ready for a visit beside **Fleet**, the FCs still leveling, your recorded gil beside **Income**, and the FCs with unfinished setup. **Unsaved** marks **FC setup** or **Settings** while changes are waiting there. When the window is narrow, only the icons remain. A dot replaces the numbers, and hovering an icon gives its name and details.

The bottom of the sidebar shows how recent the forecasts are, with a button to recalculate or stop. Hover it for the full explanation. The installed version is below it, or in that tooltip when only icons are shown. Include this version in bug reports.

SubmarineTracker records an FC's submarines while you look at them in the workshop. For each FC, log in on one of its characters and open **Submersible Management** at the Voyage Control Panel once. The FC then appears in the planner by itself, within a minute if the window is open. Characters on SubmarineTracker's **Ignored Characters** list are never recorded.

Until there is a first FC, fleet pages show **No submarines yet** with these steps and tick off the ones you have done. After that, **Missing an FC?** at the end of the lists in **Fleet** and **FC setup** gives the same steps. It names FCs you have a character in that SubmarineTracker has no submarines for. In **Fleet** it also says when FCs are hidden, with a link to show them again.

You can [plan parts](#planning-a-new-fleet) before SubmarineTracker knows an FC. If SubmarineTracker lists submarines that are missing here, check **Settings → Advanced**. It shows the file the planner reads: the one in SubmarineTracker's folder, next to the planner's own, on Windows, Linux, Steam Deck and Mac alike.

The amount beside **Income** combines selected character wallets and FC chests across visible FCs with any unassigned wallets you include. A **+** means some amounts are missing. Hidden FCs stay excluded. Searches and filters leave this total unchanged. Click the amount to open **Income → Balances**, or hover it for separate wallet and chest amounts and the oldest count. It appears once something has been recorded and is hidden in the narrow sidebar. Recalculating forecasts does not make an offline wallet or closed chest current.

### Fleet

Each row is one FC, so one visit to one character. The rows are grouped by what happens next:

- **Ready now**: at least one submarine to collect, send or check.
- **Next 4 hours**, or the window you choose: the next submarine is back soon.
- **Later**: everything is still under way.
- **Nothing under way**: only idle or paused submarines.

Inside a group, favorites come first, then the FCs with the most submarines ready, then the earliest return. A favorite never leaves its group, so it cannot hide an FC that is ready.

A row shows its submarines with work first, then in return order. **All back** is when the last one returns, the best time to visit if you want them all at once. **Log in as** names the character carrying the FC's fuel. If that is not known, it names the character SubmarineTracker last saw with the submarines, then the one last seen in that FC, or shows a dash if there is none. Point at the name to see which of these it is. SubmarineTracker's name is shown as recorded, even if you chose to hide names in SubmarineTracker itself. A character the planner has seen in another FC since, or in none, is left out. The narrow window leaves this column out; the name is still in the expanded row.

| Submarine | Meaning |
| --- | --- |
| **Ready** | Back and ready to collect. |
| **Send** | In port with a route waiting. |
| **Route?** | A farmer in port without a usable route. Choose one in **FC setup**. |
| **Check** | Its return time has passed, but the route is unknown. Verify it in the workshop and wait for SubmarineTracker to update. |
| A time | How long until it is back. A tinted background marks a return within your window. |
| **Syncing**, **Idle**, **Paused** | Nothing to do now. |

**Fuel** counts how many times you can send every farming and leveling submarine on their next routes before using the safety stock. **Recount** means the tanks have to be counted again, usually because a submarine left after the last count. **Not set up** means a missing stock source or an unusable farming route. A dash means the FC has no farming submarines.

Colors have one meaning each: teal can be done now, amber needs attention and red is urgent.

Click a row to open it. The first line says what to do on this visit and when the next submarine is back. Below it are each submarine's rank, role, return time and route, the expected leveling date with its likely range, and the fuel left with the date to refill by. Hover a submarine for its build, exact return time, expected EXP, target date and next action. Hover the fuel line for the stock source, safety stock, daily use and purchases for 1, 3, 6 or 12 months. Workshop actions remain manual.

The buttons above the list narrow it to **Ready**, **Within 4h**, **Low fuel**, **Recount fuel** or **Finish setup**. Every number counts FCs, so it is the number of rows you will see. Click again, or choose **All**, to clear it.

The search finds an FC, a world or a submarine. **View options**, beside it, shows only FCs with leveling or farming submarines and, in the list, sets the return window. A mixed FC matches both roles, and searching for one submarine keeps its fleetmates visible. While a role filter is on, a **Farming only** or **Leveling only** button stays beside the search; click it to show every FC again. Search and role apply to all three views, so the Timeline adds up only the FCs you see.

The return window offers **1h, 2h, 4h, 8h or 24h** and defaults to **4h**. It includes returns exactly at the upper boundary and follows elapsed time across midnight and clock changes. The role filter and window save automatically.

### Timeline

**Timeline** answers one question: when is the next round worth it? Every FC is a line on the same clock, ordered by when everyone is back.

| On the chart | Meaning |
| --- | --- |
| A number under **Now** | Submarines you can collect or send now. Amber means they all need a route or a workshop check. |
| A dot | One submarine, at the time it is back. |
| A number further on | Submarines back so close together that they share a marker. |
| The bar between them | The wait between the first submarine and the last. No bar means one trip gets them all. |
| An arrow at the end | Back later than the chart shows. The date is under **All back**. |

Point anywhere on the chart to look ahead. The line above it says how many submarines would be ready, on how many FCs, how many of those FCs would have everyone back, and what waiting a little longer adds. Teal shows what is back by then. FCs with nothing ready are dimmed, and FCs with everyone back gather at the top with a bright **All back** time.

Click to keep a time, or drag to it. **Back to now**, or a click under **Now**, lets it go. The arrows beside the time go to the previous and next return, which also works with a keyboard or gamepad. Times are quarter hours. The kept time is dropped once it has passed or when the plugin reloads.

Hover a marker for its submarines. Click an FC's name to open the same details as in the list. The chart adjusts to your longest voyage, up to three days. Paused, idle and syncing submarines are not on it; hover **All back** to see which are left out.

Times read the same everywhere: the clock today, the weekday and clock within a week, then the date.

### FC shortcuts and fuel

Fleet, Leveling, Income and FC setup keep independent searches. The FC list in Unlocks accepts an FC tag, world or submarine name and shows how many sectors each FC has left.

Open a row for **Unlocks**, **Income** and **Setup** links to the same FC. Use **Back to Fleet** or **Back to Leveling**, beside the page title, to return to the list. An **Income** link opens that FC in the list and scrolls to it. Ordinary navigation retains unsaved edits. Opening a different FC’s setup while you have some offers **Save**, **Discard** or **Keep editing**.

After **Recount**, log in as the character carrying the tanks, or open the row and choose **Enter count**. In **FC setup**, **Enter the new count** takes you to the number. **Save** when it is right. If you entered the number yourself, logging in does not change it, so correct it there.

A number you enter yourself goes down with every send that SubmarineTracker records after it, whichever submarine left. The line below the number says how many are left. After buying tanks, enter the new number, or choose **I have … now** if it is the same as before. The planner asks for a new count when it cannot follow every send, such as after a voyage with an unknown route. Numbers entered in an earlier version have no date, so they need to be entered once more. While an FC is hidden, its sends are not taken off.

**Fleet → Fuel to buy** totals purchases for matching farming FCs over **1, 3, 6 or 12 calendar months**. Rows show who carries the fuel, the safety stock and the tanks to buy, ordered by refill date. Each FC keeps its own safety stock and surplus. Check how many FCs are included and the **Not in this total** list for missing estimates, reasons and setup shortcuts. If no FC qualifies, the estimate is unavailable.

**Tanks to buy** in **FC setup → Fuel** shows how many additional tanks would cover **1, 3, 6 or 12 calendar months** for that FC. Pick one amount. Each includes the safety stock and deducts the available stock once. A zero means the current stock covers the period. If the stock cannot be verified against known departures or a farming route is incomplete, the planner withholds the amounts.

Each estimate counts scheduled sends from now up to the corresponding UTC calendar date, excluding a send exactly at the end. Voyages at sea have already been paid for. Each submarine resumes on its own schedule, with its own collection delay. Longer estimates assume the same assignments, farming routes and delays throughout. The seven-day low-fuel warning is independent of these purchase estimates.

Leveling submarines take their tanks from the same stock, so they count in every fuel number of an FC that has a farmer. They sail what their forecast plans, with longer routes as they gain ranks. At the target rank, an **Automatic** one goes on farming with its pinned route or the last of those routes, and one set to **Leveling** stops. If a leveling submarine's next route is not known, it is named and its tanks are left out. An FC without farmers has no fuel forecast yet, but its submarines use tanks too.

### Other fleet pages

**Unlocks** starts with what to do next for the FC beside its title.

| Column | Meaning |
|---|---|
| **Visit** | The sector to put on a route. |
| **To discover** | The sector that visit can reveal. |
| **Leads to** | A submarine slot, a new map or the number of sectors behind it. **Map 5 after 8 more** means eight more discoveries after this one. |
| **Status** | **No submarine yet**, who is trying and when they are back, or the rank that is missing. |

The way to a submarine slot comes first, then the way to a new map, then whatever opens the most sectors. Discoveries that need a higher rank come last. Choose **more** to see them all.

The maps below show how many sectors each has left. A teal dot marks a map with something to discover that no submarine is trying yet. **Tree** shows which sector reveals which, **Map** shows them at their place in the sea, and **List** gives their names, grouped by what they need.

| Mark | Meaning |
|---|---|
| Solid teal | Can be discovered now, and no submarine is trying. |
| Teal outline with a ship | A submarine is trying. |
| Gray | Open and visited. With an outline, no submarine has been there yet. |
| Empty | Locked. |

Point at a sector to trace the path to it. The line below says what it takes, with the chance of discovering it on the next visit. Click to keep it there. Click it again, click empty space or choose **Clear** to let go. The sectors in the path are links, also to other maps.

**Find a sector** searches codes and names on every map. **Remaining only** keeps unfinished branches and the sectors they start from. It is unavailable when the map is finished or its progress is unknown.

**Income** answers three questions: what your returns [earned](#what-you-earned), what your farmers [should earn](#what-to-expect) and [how much gil you have](#gil-on-characters-and-in-fc-chests). Every view starts with one amount and a sentence about it. The list below has a bar for each FC on one shared scale. Click a heading to sort by it, and an FC for its submarines or characters. Favorites stay on top. The search takes an FC tag, world or submarine, and also a character in **Balances**. The amount and the chart follow it.

Violet blue always means gil, and orchid means submarine parts. Teal and amber keep their meaning: something to do now, and something to check.

FC visibility, favorites and parts choices save as soon as you change them. The other values in **FC setup**, and everything in **Settings**, wait for **Save**.

### Setting up an FC

![FC setup with the list of FCs on the left, and roles, routes, fuel and target rank on the right](images/fc-setup.png)

**FC setup** lists every tracked FC on the left and opens the one you pick on the right. An amber dot marks an FC with something missing, and **To finish** shows only those. Open one and the missing pieces are listed at the top. Click a line to go straight to it.

The star keeps an FC at the top of this list and of its group in **Fleet**. The eye hides an FC from every other page, total, chart, warning and forecast. A hidden FC keeps its place here, dimmed, with all its records. **Show all** brings back every hidden FC at once.

| Section | What to set |
| --- | --- |
| **Submarines** | Each submarine’s role, the route a farmer goes on next, and how long it waits before you resend it. |
| **Fuel** | Where the tank count comes from and how many tanks to keep. Below it are the sends left, the refill date and what to buy. |
| **Leveling** | The target rank and strategy. **Global** follows **Settings**. |
| **Parts** | The [farming build](#choosing-an-fcs-farming-build), whether its missing parts go on the list to craft, and a link to its fleet size. These save immediately. |

A bar with **Save** and **Discard** appears once something differs from what is saved, and goes away if you change it back. The results on the page already include your edits, so you can compare before saving.

To change a farmer’s route, click it. Pick up to five stops from one map. The planner puts them in the shortest order. Stops the submarine cannot reach are dimmed, and hovering one says why. **Pin this route** keeps it for every future departure. **Unpin** goes back to repeating the last route you sent, also after you collected the submarine.

The question marks explain each setting.

## Settings

![Settings with the target rank being raised to 110, the submarines it would move, and the bar to save it](images/settings.png)

**Settings** holds what applies to every FC. An FC with its own target, strategy or delay in **FC setup** keeps it, and a line under the setting names those FCs. Click it to open the first one.

Nothing changes until you choose **Save**. The bar for it appears once something differs, and names what you changed. Point at it for the whole list, and at **Save** for whether the forecasts will be calculated again. A **Default** link beside a setting brings back that one, and **Reset everything** all of them.

| View | What to set |
| --- | --- |
| **Forecast** | The target rank, how routes are chosen until then, and what forecasts assume about you: how soon you send a submarine again and how often a visit discovers a sector. |
| **Builds** | Which parts to fit from which rank on. |
| **Advanced** | Where Submarine Tracker keeps its records, how much time a forecast may take, and **Voyage details** on the Leveling page. |

Each block above the target rank line is one submarine at its rank. Drag the line to see how many would level and how many would farm. Amber blocks would change sides. Submarines with a fixed role in **FC setup** are not on the line, because a target does not move them.

**Recommended** suits most fleets. **Custom** adds what to unlock first, whether the best route is the one with the most EXP per hour or per voyage, and whether to count the usual bonus EXP. Its forecasts use the builds you set in **Builds**, while Recommended ones keep to SSSS, SSUS from rank 15 and SSUW from rank 25.

### How soon you resend

**Resend after** is how long a submarine waits for you between two voyages. Dates, fuel and projected income all count it. When Submarine Tracker has recorded enough returns, the line below says how long you usually take, for example **You usually resend after 6h 30m**. **Use 6h 30m** fills it in, and as with any setting, nothing changes until you save. Point at the line for what it rests on and for the time in each FC, or in the ones that differ the most if you have many.

It is the average time from one return you collected to the next, without the voyage itself. Nights are part of it, because submarines wait through them too. So are the days you skip every week. It looks at the last 4 weeks of an FC, or at 12 if its submarines often wait for more than two days or 4 weeks hold too little. It says nothing before there are 10 returns over at least a week. If a new FC has a long wait in its first 4 weeks, it says nothing until those are over, because it cannot tell yet whether you will be away like that every week. The same goes for an FC with new parts. Left out are:

- Long breaks such as holidays: a wait of more than two days, unless the FC had three or more of at least half that length in the last 16 weeks.
- Voyages made when the submarine had parts with other stats than today's.
- Voyages a farmer made before it reached the target rank. Those were other routes.
- Farmers with their own delay in **FC setup**, because the setting does not apply to them.
- Paused submarines and hidden FCs.

A return you collect while Submarine Tracker is off is missing from its records. The wait before the next one then looks a whole voyage longer than it was.

If your leveling submarines and your farmers wait very different times, the settings page has a line for each. Leveling always uses this setting, so choose the one for leveling and give the farmers their own delay in **FC setup**. If FCs differ a lot, the line says from what to what, because the average may fit none of them.

**Leveling** shows a line while the setting is far from what your leveling submarines wait, and **Income → Forecast** while it is far from what your farmers do. Far means at least an hour, and at least a quarter of the longer time. Click the line to get to the setting.

### Builds by rank

The line shows which build applies at each rank, with your submarines above it. Below, each change says from which rank it starts and which parts to fit. The filled letters are the parts that differ from the build before.

- Click a change to pick its hull, stern, bow and bridge, or use a build that your submarines at those ranks already have.
- Drag an edge on the line, or type the rank, to move a change. It stops at the changes beside it.
- **Add a change** starts one at your target rank, or in the middle of the widest range if there is one already. The × removes a change, and the build before it stays on.

A profile from an earlier version may have had gaps or overlapping ranges. It is shown as it was used, so nothing changes until you edit it. A build with a letter that names no part is marked in amber until you pick its parts.

The changes below your target rank are about leveling, so farmers keep the parts they have. A change that starts at the target rank or later counts for farmers too.

## Leveling

Each FC has a line from rank 1 to its target, with a dot for every leveling submarine. The bar is solid up to the slowest one you have. The FC is ready to farm when the last one arrives, and that can be one you still have to build. A teal dot can be collected or sent now, and an amber one needs a check in the workshop. Hover the dots for names, ranks and return times.

**Ready to farm** is the date by which half of the simulations have everyone at the target. The dates below it are the likely range. While a new forecast is calculated, the last date stays and the line below says so. FCs are listed by that date, with favorites on top. An FC with its own target rank shows it on the line, and opening the FC names its own strategy.

The date also waits for submarines the FC does not have yet, up to the number in **Parts → Planned FCs**, which is four unless you changed it. They are the outlined dot marked **new** at rank 1. The word is left out while a submarine is still near that rank. Open the FC to see when each slot opens and when its submarine reaches the target. The forecast builds it on the visit that opens the slot, at rank 1, and sends it at once. If you keep an FC at three submarines, choose **Change how many are planned** and click its fourth place, which takes the planned one away. A slot that does not open before the others are done is left out of the date, and a line says so. Once every submarine the FC has is at the target it can start farming, and the date no longer waits for one you have not built. Fuel and the income forecast count a new submarine once SubmarineTracker sees it.

Click an FC for its submarines, slowest first, with their next route, date and voyages left. Click a submarine for the voyages to its target:

- Voyages in a row on the same route count as one step, such as **3 times**. The date and rank are those after the last one.
- **Why** says what a step unlocks in this forecast, or that the route has the best EXP per hour. Hover the step for the sectors by name, each return, and what has to be unlocked first and by which submarine.
- An underlined build is where the parts change. The tooltip says what to fit before sending it.

The steps come from one simulated run, while the dates above come from all of them. Unlocks depend on luck, so later steps can change. **Settings → Advanced → Voyage details** adds how long each voyage takes and its EXP per hour.

## Progressive calculations

In **FC setup → Submarines**, the **Automatic** role levels a submarine below the FC target and farms with it from there on. Any other role overrides that choice. The **Leveling** page shows FCs with at least one leveling submarine. Open a mixed FC to see the others under **Not leveling**, with their role and current trip. Their active voyages can still unlock sectors for the fleet.

A submarine set to **Leveling** that is at or above the target has no action in port, like a paused one. A known voyage still appears in the return list and shows **Collect only** when ready.

**Settings → Longest voyage** is for leveling, with every strategy, also for an FC with its own. Farming routes are the ones you choose, at any length. A limit costs days: the routes with the most EXP per hour often take 30 to 45 hours. From rank 1 to 90, four submarines need about 100 days with any length or 48 hours, 110 with 36, 122 with 30 and 145 with 24.

Some sectors are too far for a short limit. **Voyages that unlock → May take longer**, the default, lets a voyage go over the limit when no voyage within it reaches the sector it is sent to. It takes the best route in the next 12 hours, or the 12 after that if it has to. With 24 hours these voyages take up to 36, about 30 of the 540 voyages to rank 90. **Keep the limit** leaves those sectors closed until a submarine is fast enough for them. With 24 hours the fleet then stays on the first map and needs about 240 days. The settings page says how many sectors are too far when they open and until which rank. Point at the line for the list.

Earlier versions kept one limit for **Recommended** and one for **Custom**. If yours differ, a line below the setting says so, and your next choice there changes both.

Voyages left include a known voyage in progress until SubmarineTracker records collection.

If the tracker database is missing or unreadable, the planner shows the last loaded fleets with their observation time. Check **Settings → Advanced** and select **Retry refresh** once the database is available. A successful read of an empty database clears the old fleet list.

Forecasts run one visible FC at a time so a difficult fleet cannot consume the entire refresh deadline. Forecast-backed views list all visible tracked FCs immediately, mark each one as queued or calculating, and publish completed results without waiting for the remaining FCs. FCs already at the target rank are handled first, followed by leveling FCs closest to the target.

**Settings → Advanced → Time for each FC** bounds each FC independently. When an FC times out, calculation continues with the next FC. **Keep the last complete forecast** retains a finished estimate only when the tracked fleet data and effective simulation settings still match. **Show the part that is done** displays the latest partial result. Open the FC in Leveling for simulation coverage, stop reasons and the date of any retained forecast. A failed route search identifies the submarine and any active duration limit.

While the window is open, the planner checks SubmarineTracker's database every few seconds. After about 10 seconds without changes, it recalculates only affected FCs. Unchanged complete forecasts appear as **Up to date**. **Waiting for SubmarineTracker** means the planner is waiting for the recorded collection, rank or unlock outcome. The planner reuses unchanged fleet and fuel calculations in memory while countdowns and return states advance.

Reloading the plugin, selecting **Refresh** or running `/seta refresh` starts a full calculation. During a refresh, **Cancel** can stop the history read or forecast while keeping compatible results. Automatic updates pause after a failed or cancelled refresh. Select **Refresh** to retry.

## What you earned

**Income → Earned** adds up the salvage of every return in the chosen period: **7 days**, **30 days**, **90 days**, **1 year** or **All**. It counts every visible FC, also the ones still leveling. The sentence below gives the average for a day and for a return that brought salvage.

The chart shows the gil of each day, week or month. Point at an FC in the list to light up its part of every bar, or open one to keep it marked. Point at a bar for its dates, the number of returns and the FCs that brought in the most. The arrow keys or a gamepad go from bar to bar. A darker bar is not complete: today, this week, or a first day that began before the period. Dates use your local time and weeks start on Monday.

The list says **No returns** when an FC had none in the period and **No salvage** when its returns brought nothing. If the history of an FC could not be read, an amber line names it and its gil is missing from the total. **Check where the data comes from** opens **Settings → Advanced**.

**Per return** counts only returns with at least one tracked accessory. One return worth 100,000 gil and one empty return give 100,000 gil per return.

Daily averages divide recorded gross gil by the days since the first salvage return in the period, with a **24-hour minimum**. For example, an FC with 587,500 gil from its first returns shows 587,500 gil/day during the first day. After 48 hours with no further salvage, it shows 293,750 gil/day. Each FC uses its own earliest salvage return. The overall average starts with the earliest one across included FCs.

Only valid primary and additional loot entries are counted, read from SubmarineTracker's local database. Only the following eight salvage accessories contribute to gross NPC sale value.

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

## What to expect

**Income → Forecast** estimates what your farmers bring in at their current pace, for a day, 30 days and a year. The sentence below compares it with what the same submarines really earned a day over the last 90 days. If the two are far apart, look at **Resend after** in **Settings → Forecast**: it decides how often a submarine sails, and says [how soon you usually resend](#how-soon-you-resend). A farmer with its own delay in **FC setup** goes by that one.

Only submarines whose effective role is **Farming** contribute. Mixed FCs include their farmers; leveling and paused submarines are excluded. The planner uses each farmer's pinned route, or the last route you sent it on, with its current build. The full cycle includes voyage duration plus the saved submarine collection delay, falling back to the global delay.

The estimate uses valid recorded returns from the **last 90 days**, including returns worth **0 gil**. The route's unordered sector set must match; the ordered current/pinned route determines duration. At least **10 matching returns** are required in the chosen sample. The planner chooses the first sufficient sample in this order:

1. This submarine's history matching its exact current surveillance, retrieval, and favor.
2. History matching those current stats pooled across all visible FCs.
3. This submarine's compatible history from the immediately previous rank, when **Use returns from one rank lower** is on.
4. Compatible previous-rank history pooled across all visible FCs.

For a previous-rank approximation, the planner resolves today's parts at **current rank minus one**. Only returns recorded at that rank, with exactly those surveillance/retrieval/favor values and the same sector set, qualify. For example, a rank-144 submarine with stats **203/254/223** can use rank-143 history with **203/252/222** if that is what its current parts resolve to at rank 143. This matches recorded stats; it does not reconstruct or assert identical historical parts. The planner does not search older ranks or combine insufficient exact and previous-rank samples to reach ten. Clear **Use returns from one rank lower** to require exact current stats only. Your choice is saved.

Pooling includes this submarine's returns exactly once. Historical returns remain usable even if their submarine is now leveling or paused. Hidden FCs never contribute. Searching for one FC narrows the amounts shown and still compares with every visible FC. Exact matches always take priority; an approximation automatically switches to exact matching once enough exact history is available.

Average gil per voyage is the sample's gross salvage value divided by all matching returns. Estimated gil per day divides that average by the **current** full cycle length in days; the longer columns multiply by 30 and 365. A previous-rank approximation reuses its historical average without adjusting for changed stats, and still uses today's speed, ordered route, and collection delay. Fractional cycles are intentional: this is a steady estimate, not an exact collection schedule. For example, four submarines averaging 100,000 gil each per 48-hour cycle produce an estimated **73 million gil over 365 days**.

Missing setup or fewer than 10 returns in every eligible sample produces an unavailable estimate, not zero income. Route changes can still leave too little history: four returns on a new route remain insufficient even when the old route has many recorded voyages. A build change, a larger rank gap, or history older than 90 days can also prevent a fallback.

**Submarines** shows how many farmers have an estimate. **3 of 4** in amber means one is missing from that FC's amounts. Open the FC to see why, and which returns each estimate comes from: the submarine's own, those of submarines with the same stats, or those from one rank lower. Hover a submarine for its average return, the voyage and waiting time, the dates of those returns and the stats they match. The number of returns says how much an estimate rests on, not how sure future earnings are.

FCs without farming submarines are named below the list.

The forecast assumes current ranks, builds, routes, and collection delays continue; fuel is replenished; and there is no additional downtime. It is independent of current fuel stock and leveling forecast completion. Future leveling, upgrades, newly unlocked routes, manual income overrides, and expenses are not modeled. Values remain gross NPC salvage value, not proof of sales or net profit. Incomplete history can affect the estimate, and all processing stays local.

## Gil on characters and in FC chests

**Income → Balances** adds up the gil on your characters and in the FC chests of every visible FC, as it was when last seen. The lighter part of a bar is on characters, the darker part in the chest. **Seen** is the age of the oldest count in that FC; hover it in an open FC for the exact time. If a chest or character has never been counted, an amber line says how to count it.

Open an FC for each of its characters and its chest. Clear **Count** to leave a character out of the total. Its gil is still updated when you log in, and you can change this at any time, even while logged in.

**If your main has no FC**, log in on that character, click the amount beside **Income** and tick **Count** under **Characters without an FC**. Its gil now adds to the overall total, and to no FC. Characters in a visible FC are counted unless you clear the box, those without an FC only once you tick it. The choice follows a character across logins and FC changes. Hiding an FC also hides its characters and chest.

Wallet gil is observed while a character is logged in. FC chest gil is recorded only when its chest is open and ready, with a valid matching FC identity. Log into each character and open each FC chest at least once to populate the view. After switching characters or closing a chest, its last recorded amount and timestamp remain available. This uses the same local observation pattern as fuel tracking; AutoRetainer is not required.

**Not seen** means nothing was recorded yet, while an empty wallet or chest shows **0**. Totals include only what was seen. The planner knows the characters you logged in on, not the FC's full membership. Retainer gil, salvage and forecast earnings are excluded from these balances.

Snapshots may have been recorded at different times. Transfers between characters and the FC chest can temporarily make their combined recorded total inaccurate until the affected balances are observed again. Use the individual observation times when assessing freshness. Opening the planner or recalculating forecasts does not make an offline balance current.

To delete an outdated count, click the bin on the row of an offline character and confirm. This clears the recorded gil and the **Count** choice. The next login records the character again with the default for its FC. In-game gil is unaffected.

Balances are stored locally in `gil-balances.json` in the plugin configuration directory. Each character is identified by its content ID and each chest by its numeric FC ID, so observing several characters in one FC does not count the chest more than once. No balances are uploaded.

If a character stays under **Characters without an FC** although it is in a tracked FC, run `/seta balance-debug` while logged in on that character. It prints the latest observation time, the FC-association decision, both sources of home/current world IDs, FC tag/name availability, and the proxy and recorded FC IDs to chat and the plugin log. Share that output with a bug report to identify the failing check. This command does not change the recorded association or request game data.

FC matching does not require the game's FC name to be loaded. If a wallet was previously left unassigned for that reason, its association updates automatically when the character is on its home world with an FC tag and a valid FC ID. No balance reset is needed.

## Parts and submarine upgrades

**Parts** has three views. **To craft** is what is missing, **In storage** is what you have, and **Planned FCs** is the list of FCs both are about.

**To craft** and **In storage** start with a board of every part. Hull types go down the side. Hull, stern, bow and bridge go across, in the order of a build code, so SSUW reads from left to right. A longer bar means more of that part.

- Point at an FC in the list to light up its share of every bar. An FC you open stays lit.
- Point at a part to see which FCs it is for.
- Click a part to see only that one. The total, the list and the open rows then speak about that part. Click it again, or the **×** beside its name, for everything.
- Search by FC, world, submarine, character or retainer. The totals follow the search.
- Click a heading to sort. Favorites stay at the top.

### Parts to craft

Choose **Next change** for the next refit of every submarine, or **Every change** for all of them up to the game's rank cap, including the farming build. The fitted parts of a leveling submarine are compared with **Settings → Builds**, also when the leveling strategy is Recommended. If its build already matches, the planner looks ahead to the next one that does not. Farmers keep their parts, unless the FC has a [farming build](#choosing-an-fcs-farming-build) or the profile changes at the target rank or later. Paused submarines always keep theirs.

| Column | What it says |
| --- | --- |
| **To craft** | Parts the FC does not have. This is the bright part of the bar. |
| **Have** | Needed parts that are in its storage, or that come off another of its submarines in time. This is the dark part of the bar. |
| **Needed** | Both together. |
| **Next change** | How many submarines are **ready** to be refitted with parts you already have, or in how many ranks the first missing part is due. |

Open an FC for each part, where the ones you have are, and every submarine with its build before and after. The filled letters are the parts to fit. Point at a build for their names. FCs where nothing changes, and those you left out of crafting, are named under the list.

Nothing is taken from another FC. If one FC is short two Unkiu bows and another is short one, the board shows three, even when a third FC has spare ones.

A part that stays fitted costs nothing. Two submarines moving to SSUS need two Unkiu bows, so one spare leaves one to craft. A part that comes off a submarine counts for another one of the same FC if that change happens at the same or fewer ranks away. This assumes that all of them gain ranks at the same pace, so check the open row if one is slower. **Every change** counts the most copies that are fitted at the same time. Plain and modified parts count separately.

An amber line names FCs whose storage was never seen. They count as having nothing, so they may need less. FCs that are **not fully counted** have a rank or fitted parts that SubmarineTracker does not report correctly, or an invalid build in **Settings → Builds**. Open the row to see which.

**Copy list** copies the board as text. **Copy with FCs** adds how many each FC needs, with an asterisk where its storage was never seen. Both follow your search.

For example, this is what a build profile asks for when it goes on to WSCC at rank 90. The letters stand for hull, stern, bow and bridge. See [Builds by rank](#builds-by-rank) to set yours.

| Rank | Build | Parts to fit when switching from the previous row |
| --- | --- | --- |
| 1–14 | SSSS | Starting Shark set |
| 15–24 | SSUS | Unkiu bow |
| 25–89 | SSUW | Whale bridge |
| 90 and up | WSCC | Whale hull, Coelacanth bow and Coelacanth bridge |

### Counting what is in storage

- **Bags**: log in on each character on their home world. The four regular inventory pages are counted automatically, even with the inventory and planner windows closed, and still count after logout.
- **FC chest and retainers**: open each item tab and each retainer's inventory for a couple of seconds. Also leave them open for a moment after moving parts, so that both sides update. If you closed one immediately, open it again, or the same part may count twice.

The saddlebag, fitted parts and market listings are not counted.

**In storage** lists the FCs with what is in the chest, in bags and with retainers. **Not seen** means nobody looked there yet, which is not the same as zero. **Seen** is the age of the oldest count. Open an FC for every place with its parts. The bin forgets one count after asking, for example when a retainer was dismissed. Nothing changes in game, and the place is counted again the next time you open it. The bags of the character you are playing cannot be forgotten, because they are counted right now.

The local file `submarine-parts.json` stores part counts, scan times, numeric FC IDs and tags, tab numbers, character and retainer IDs, names and home world. Scanning the same tab on an alt replaces the shared record. When the planner confirms a change in FC membership, the character's bags and saved retainers move together. Leaving an FC removes those counts from its totals. Travel or temporarily unavailable membership data leaves the previous records intact.

### Planning a new fleet

Open **Parts → Planned FCs**. No house, workshop or submarine is required.

1. Choose **Add an FC**. The planner lists every FC it has seen, in SubmarineTracker or on a character that logged in on its home world, even with the window closed. The one you are playing in comes first. If you see **FC of** followed by a character name, log in once on a member of that FC after updating. FCs are matched by their game ID, also after a tag change.
2. If the FC is still an idea, enter a name or tag and a world under **An FC that does not exist yet**. This plan has no storage until you open its row, choose **Link to an FC…** and confirm the match. Two FCs can share a tag and world. Linking keeps your planned fleet size unless the selected FC already has a larger one.
3. New FCs are planned with four submarines. Each row has four places: filled ones are submarines you have, outlined ones are planned. Click a place to plan that many, or the last planned one to plan one less.

With four planned submarines and an SSSS starting build, you need four Shark hulls, four sterns, four bows and four bridges before counting storage. As SubmarineTracker finds submarines, each takes one planned place. With four planned and one tracked, the planner uses that submarine's fitted parts and plans three rank 1 builds. Paused submarines also take a place. If an FC that was tracked before is missing from the current data, **No data** keeps it from appearing as a new fleet.

**Add new FCs from SubmarineTracker by themselves** starts enabled. Turn it off to choose future additions yourself. FCs on the list stay there and keep up with SubmarineTracker.

Open a row and choose **Remove from the list** to take an FC off it, across refreshes and restarts. Its storage counts and SubmarineTracker's data stay, and you can add it again. A plan by name is deleted instead.

These choices save immediately. Planned submarines count in **Parts** and in the date an FC is [ready to farm](#leveling). FCs hidden in **FC setup** are not counted until you open their row and choose **Show it on every page**.

### Keeping an FC's current builds

If an FC's submarines use different builds and you want to keep them, untick **Craft for it** in **Parts → Planned FCs**, or **Put its missing parts on the list to craft** in **FC setup → Parts**. It is the same choice, and it saves immediately.

The planner then leaves the FC out of **To craft** and of copied lists. Its storage is still counted under **In storage** and stays with that FC. Visibility, roles, forecasts, fuel and income are unchanged. Tick it again to continue with the saved fleet size and farming build. When linking a plan, the FC stays left out if either of the two was.

### Choosing an FC's farming build

Open the FC's row in **Parts → Planned FCs**, or choose **Change** beside **Farming build** in **FC setup**. Pick a hull, stern, bow and bridge: S for Shark, U for Unkiu, W for Whale, C for Coelacanth and Y for Syldra. The **+** beside them switches between the plain and the modified part. The names of the four parts are written underneath.

You can also copy what a submarine has fitted with **Use … like Submersible-1**, or go back with **Use … from the build profile**. If the profile has no build for farmers, that link reads **Keep what is fitted**. If the profile has a change after the target rank, it reads **Follow the build profile**. Farmers then change at that rank, and until the first change they keep their parts. Every choice saves immediately, apart from other FC setup edits.

Submarines you set to **Farming** change to this build now. Automatic and planned ones change at the FC's saved target rank, while those set to **Leveling** follow the build profile and paused ones keep their parts. If your profile switches to WSCC at rank 90, use a target of 90 to replace that step for an automatic submarine. The choice affects parts planning only. Income, route checks and fuel estimates continue to use what is really fitted.

A plan by name keeps its farming build when linked, unless the FC already has its own. In that case the FC's build wins.

## Farming cycles and fuel runway

Farmers use their pinned farming route or, without a pin, the last route you sent. Collecting a farmer does not change that: it shows **Next, same as last time** until you send it again. A pin applies to future departures. The planner checks it against the current build, rank, range and FC unlocks. **Review pin** means the route is invalid or cannot be verified. The current paid voyage stays visible. Until you fix the problem, the planner withholds the resend recommendation, the FC's purchase estimate and that submarine's income projection. Click the route in **FC setup** to change or unpin it, or refresh missing unlock data.

To change the wait after a future farming return, open **FC setup → Submarines** and click the time under **Resend after**. Choose **Own delay**, enter the minutes (zero means at once), then **Save**. With enough recorded returns, a line below says how long this submarine usually waits, or its FC if it has too few of its own, with a link to use that. Choose **Global** to follow the global delay again. The override affects fuel schedules and projected income only. Leveling always uses the global delay.

**Tank count** has three choices. **Automatic** uses the character you are playing in that FC, or the only one seen there before. If several have been seen, pick **One character**, or **Enter it** yourself. **Safety stock** is what the forecast never uses: **One full send** keeps enough to send every farming and leveling submarine once more, and **Fixed amount** keeps the number you set. Fleet estimates remaining full-fleet trips, time above safety stock and the refill deadline.

For fuel, the planner reads only the inventory of the character currently being played. It keeps a local `workshop-fuel-observations.json` file in its plugin configuration directory so that character's last observed ceruleum tank count remains available after switching characters. The file stores the character content ID, character name and world, FC ID, observed tank count, and observation timestamp. To remove an offline character's count, select **Forget this count** in **FC setup → Fuel** and confirm **Forget**. **Cancel** keeps the record. No observations are uploaded.

## Local storage notices

Fuel views, **Parts** and **Income → Balances** warn when their local records could not be loaded or saved. If a file cannot be loaded, the planner protects it, keeps new observations temporarily and disables changes such as **Count** and **Forget** for that file. Check the plugin log, fix the file issue and reload the plugin.

If a save fails, the notice shows the next automatic retry time. The planner retries after 30 seconds and again on unload if needed. Removed records can reappear if the plugin closes before a successful save.

## Probabilistic unlock forecasts

The planner runs up to 256 repeatable simulations. It can stop early once percentile estimates stabilize after at least 64 trials. A normal fleet ETA and likely range require at least 64 trials, all reaching the target within limits, and no timeout.

For a **Partial** or **Timed out** forecast, check how many simulations reached the target out of all attempts and why the others stopped. When at least 64 finish but others fail, a **Conditional estimate** or **Conditional range** describes only completed simulations. Slower outcomes may be missing. Individual submarines can still have reliable estimates when a fleetmate falls short.

The forecast uses the following terms.

- **P50 / Median** is the time by which half the modeled outcomes finish.
- **P10–P90** covers the middle 80% of modeled outcomes.
- **Discovery chance** on **Unlocks** counts every submarine visiting the same source. Two visits at 33% each give about 55% together.
- **Conditional routes** depend on discovering the required sector during the simulation.

The default discovery chance is **33% per eligible source visit**. This is a community-informed forecasting assumption, not an official game value, and can be changed with **Settings → Forecast → Unlock chance**. Square Enix confirms that discovering sectors can require repeated voyages in the [official Patch 4.2 notes](https://fr.finalfantasyxiv.com/lodestone/topics/detail/75c691f90f4a7da3907f0671ac33e139e9792abf); the [FFXIV Submarine Builders guidance](https://ffxivarchive.neocities.org/submarine) describes sector unlocking as flat RNG unaffected by submarine stats.

The plugin performs no runtime web requests. Loot history and all calculated gil totals remain local; the plugin does not learn from, upload, or otherwise transmit them.
