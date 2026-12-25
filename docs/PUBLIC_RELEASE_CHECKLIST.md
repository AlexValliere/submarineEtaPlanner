# Public Release Checklist

## Automated

- [ ] Release tests pass.
- [ ] Release plugin build succeeds.
- [ ] Source, packaged, and repository manifest versions match.
- [ ] `repo.json` and the icon URLs resolve from GitHub Pages.
- [ ] `tools/Verify-RouteData.ps1` passes.
- [ ] After staging Pages, run `./tools/Verify-Release.ps1` to check the archive, manifest, assemblies, license texts, route data, and staged copies of the archive, repository listing and icon.
- [ ] After adding or updating a library, check its version and license in `THIRD_PARTY_NOTICES.md`. The script only looks for its name.

## In game

- [ ] Install and update through the public repository rather than a development install.
- [ ] Run a complete multi-FC refresh and inspect `/xldev` → Plugin Statistics for frame-time or memory regressions.
- [ ] Cancel during route search, close the window, unload, and reload the plugin.
- [ ] Test missing, disabled, and newly updated SubmarineTracker installations.
- [ ] Test a stale database, active voyages, unknown routes, incomplete unlock data, per-FC timeout, and no-deadline mode.
- [ ] Verify a timed-out FC keeps its date in Leveling, with the original forecast time in the opened row, only when inputs match. Change the target, cancel the refresh and check that no date from the previous target is shown.
- [ ] Check that an idle paused submarine contributes no immediate action, and a paused voyage still appears in return and collection counts.
- [ ] Verify 100% and 150% UI scaling at the minimum window size.
- [ ] Confirm the displayed percentile and unlock assumptions remain understandable without reading the README.
- [ ] Check **Income → Earned** and **Forecast** with mixed roles, too few returns and FCs without farmers. The FC amounts should add up to the amount at the top, also while searching. Reload and check that the view, period, sort order and **Use returns from one rank lower** are kept.
- [ ] At both scales and in the smallest window, check the three Income views for aligned amounts and readable chart dates. Point at FCs and bars, open an FC near the end of the list and check that its details scroll into view. Repeat with a gamepad or keyboard.
- [ ] Check **Income → Balances** with several characters in one FC, an FC change, an unopened and an empty chest, chest closure, logout and reload. The amber line should name exactly what is missing. A closed chest must not get a new time under **Seen**.
- [ ] In **Income → Balances**, tick **Count** for a logged-in character under **Characters without an FC**. The amount beside Income and the overall total should increase by its gil once, with no change to individual FC totals. Hide all FCs and check that the character remains accessible. Restore visibility, clear **Count** for a character in an FC, and verify that the chest still counts and both choices survive a reload.
- [ ] Run `/seta balance-debug` on an associated and an unassigned character. Verify the character and observation time, failed association check, and world/FC values are printed in chat and the plugin log; logout should clear the current diagnostic sample.
- [ ] Verify an empty FC name does not block association when the character is on its home world with an FC tag and nonzero FC ID. Confirm a previously unassigned wallet moves into the FC total without resetting balances.
- [ ] With the window open, collect or send a submarine and verify the affected FC updates automatically about 10 seconds after SubmarineTracker saves, without a full recalculation. Confirm a cancelled refresh pauses automatic updates until the next manual refresh.
- [ ] Forget an offline character in **Income → Balances**, in an FC and without one: confirm the dialog, verify it leaves the totals and `gil-balances.json`, and that the button is unavailable for the logged-in character.
- [ ] Confirm the sidebar shows `v1.3.2` and that the refresh button's tooltip includes it when the sidebar shows only icons.
- [ ] Run the [Parts checks](DEV_TESTING.md#parts-checks-in-game) for bag and storage transfers, offline FC tags, starter fleets, farming builds and craft totals.
- [ ] In **Unlocks**, compare the first lines with what the game shows for that FC. Click a sector, then switch between **Tree**, **Map** and **List** and verify it stays selected. Check that **Remaining only** keeps the sectors to visit and that the tree stays readable at narrow widths.
- [ ] Compare staggered and simultaneous arrivals across two FCs. Check that both show at the right time in **Timeline**, including paused voyages, and that a due arrival joins the number under **Now**.
- [ ] In **Fleet**, check that every number above the list matches the rows it leaves, that favorites stay inside their group, and that a collected or resent FC changes group after the update.
- [ ] Check voyages spanning midnight and trips over 24 hours at 100% and 150% scaling. The list, expanded row and Timeline should give the same time.
- [ ] Load a configuration saved by 1.2.21 with **Local return**, **Compact rows** and another sort order. The planner should open normally and keep the role filter and return window.
- [ ] Compare the purchases in **Fuel to buy** and FC setup for 1, 3, 6 and 12 months with the same saved settings. Verify stale stock or an incomplete farming route hides the estimates.
- [ ] Check that **Fuel to buy** totals only eligible FCs for the selected period, lists exclusions and updates when you change the search or role filter. Check the **Enter count** shortcut and per-farmer collection delays.
- [ ] In **FC setup**, follow every line of an unfinished FC until its amber dot clears. Pin, change and unpin a route. Switch FC with unsaved edits and try all three choices. Forget an offline tank count.
- [ ] Search for an FC in Fleet, open its setup, then go back. Verify the search and open row survive and that Leveling keeps a separate search.
- [ ] A readable, empty SubmarineTracker database shows **No submarines yet** with the steps to get an FC. Logging in on a character of an FC ticks off the second step, and opening **Submersible Management** in its workshop makes the FC appear by itself. With SubmarineTracker off, the first step has a button to the plugin installer. An existing fleet shows that SubmarineTracker is off instead of these steps, also right after the game starts. A missing or unreadable database shows **Fleet refresh failed** and keeps previously loaded fleets. Check **Retry refresh** after restoring the database.
- [ ] On Linux, Steam Deck or Mac, or with a launcher folder of your own, check that **Settings → Advanced** finds SubmarineTracker's database without a path entered by hand.
- [ ] In **Parts → Planned FCs**, plan one submarine less and one more for an FC that levels with fewer than four. The date in **Leveling** should be calculated again for that FC only.
- [ ] Set **Longest voyage** to 24h and switch **Voyages that unlock**. The save bar should name the change, and saving should move the dates of FCs that still unlock sectors.
- [ ] Unload the plugin during a long multi-FC calculation and verify it unloads within about 2 seconds without errors in the plugin log.
- [ ] Check the amount beside **Income** at 100% and 150% scaling. Verify Fleet filters do not change its total, hidden FCs are excluded, and clicking it opens Balances with an empty search. Confirm the tooltip values and the zero and partial (**+**) states agree with the Balances view, and that no amount appears before anything is recorded.

## Publishing

- [ ] Use a genuinely human-created icon, or retain the current icon disclosure in the manifest.
- [ ] If a page looks different, recreate the pictures in `docs/images` with [the preview tool](DEV_TESTING.md#preview-the-interface-without-the-game). Never use screenshots with real character names, FC tags or game chat.
- [ ] Tag the exact release commit using `v<version>`.
- [ ] Include concise release notes or a manifest changelog.
- [ ] For official Dalamud submission, disclose **Copilot** AI usage and the AI-generated icon.
- [ ] Submit new plugins to `testing/live` before requesting stable promotion.
