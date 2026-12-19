# Public Release Checklist

## Automated

- [ ] Release tests pass.
- [ ] Release plugin build succeeds.
- [ ] Source, packaged, and repository manifest versions match.
- [ ] `repo.json` and the icon URLs resolve from GitHub Pages.
- [ ] `tools/Verify-RouteData.ps1` passes.
- [ ] After staging Pages, run `./tools/Verify-Release.ps1` to check the archive, manifest, assemblies, route data, and staged copies of the archive, repository listing and icon.

## In game

- [ ] Install and update through the public repository rather than a development install.
- [ ] Run a complete multi-FC refresh and inspect `/xldev` → Plugin Statistics for frame-time or memory regressions.
- [ ] Cancel during route search, close the window, unload, and reload the plugin.
- [ ] Test missing, disabled, and newly updated SubmarineTracker installations.
- [ ] Test a stale database, active voyages, unknown routes, incomplete unlock data, per-FC timeout, and no-deadline mode.
- [ ] Verify a timed-out FC shows the original forecast time only when inputs match. Change the target, cancel the refresh and check that no date from the previous target is shown.
- [ ] Check that an idle paused submarine contributes no immediate action, and a paused voyage still appears in return and collection counts.
- [ ] Verify 100% and 150% UI scaling at the minimum window size.
- [ ] Confirm the displayed percentile and unlock assumptions remain understandable without reading the README.
- [ ] Check Income History and Projection, including mixed roles, insufficient samples, partial totals, FC scope and saved display preferences. With no saved chart settings, History starts expanded and Projection starts collapsed.
- [ ] At both scales, check the three Income views for aligned amounts and readable card captions. Expand similar and mixed fleets, open **Salvage dates**, and check that **Approx.** and **Partial** remain distinct in the same FC. Compare the summary counts to the FC and chart tooltips.
- [ ] Check Income Balances with several characters in one FC, an FC change, an unobserved and an empty chest, chest closure, logout/reload persistence, partial coverage, and the aligned FC chest row. Verify a closed chest does not acquire a new observation timestamp.
- [ ] In **Income → Balances**, include a logged-in character under **Unassigned wallets**. The header and overall total should increase by its gil once, with no change to individual FC totals. Hide all FCs and check that the wallet remains accessible. Restore visibility, exclude an FC wallet, and verify that the chest still counts and both choices survive a reload.
- [ ] Run `/seta balance-debug` on an associated and an unassigned character. Verify the character and observation time, failed association check, and world/FC values are printed in chat and the plugin log; logout should clear the current diagnostic sample.
- [ ] Verify an empty FC name does not block association when the character is on its home world with an FC tag and nonzero FC ID. Confirm a previously unassigned wallet moves into the FC total without resetting balances.
- [ ] With the window open, collect or send a submarine and verify the affected FC updates automatically about 10 seconds after SubmarineTracker saves, without a full recalculation. Confirm a cancelled refresh pauses automatic updates until the next manual refresh.
- [ ] Forget an offline wallet in Income → Balances (FC and unassigned tables): confirm the modal, verify it leaves the totals and `gil-balances.json`, and that the logged-in character shows **Logged in** instead of **Forget**.
- [ ] Confirm the sidebar shows `v1.2.19` and that the compact sidebar's ship-icon tooltip includes it.
- [ ] Run the [Inventory checks](DEV_TESTING.md#inventory-checks-in-game) for bag and storage transfers, offline FC tags, starter fleets, farming builds and craft totals.
- [ ] In **Unlocks**, hover and pin a sector, then switch between **Tree** and **Map**. Verify the selection stays pinned. Check **Remaining only** keeps departure sectors visible and the tree stays readable at narrow widths.
- [ ] Compare staggered and simultaneous arrivals across two FCs. Check that **Returning within** matches upcoming returns in **Agenda**, including paused voyages, and that due arrivals move to **Ready now**.
- [ ] Switch between **Time left** and **Local return** for voyages spanning midnight and trips over 24 hours. Check the expanded rows and Agenda show the preferred reading first. Verify consistent spacing and aligned columns at 150% scaling and check the preference survives a restart.
- [ ] Toggle **Compact rows** in Operations and Settings → Display. Verify both controls agree, the choice survives a restart, and both time readings remain visible in expanded rows at 100% and 150% scaling.
- [ ] Compare **Tanks to buy** in Operations and FC Setup for 1, 3, 6 and 12 months with the same saved settings. Verify stale stock or an incomplete farming route hides the estimates.
- [ ] Check that **Shopping list** totals only eligible FCs for the selected period, lists exclusions and updates when you change the search or role filter. Check the **Check stock** shortcut and per-farmer collection delays.
- [ ] Search for a fleet in Operations, open its setup, then go back. Verify the search and scroll position survive and that Leveling keeps a separate search.
- [ ] A readable, empty SubmarineTracker database shows **No submarines tracked yet**. A missing or unreadable database shows **Fleet refresh failed** and keeps previously loaded fleets. Check **Retry refresh** after restoring the database.
- [ ] Unload the plugin during a long multi-FC calculation and verify it unloads within about 2 seconds without errors in the plugin log.
- [ ] Check the **Balance** shortcut at minimum window size and 150% scaling. Verify Operations filters do not change its total, hidden FCs are excluded, and clicking it clears an individual Income FC scope before opening Balances. Confirm wallet/chest tooltip values and unknown/zero/partial states agree with the Balances view.

## Publishing

- [ ] Use a genuinely human-created icon, or retain the current icon disclosure in the manifest.
- [ ] Capture privacy-safe screenshots without character names, FC identifiers, or unrelated game chat.
- [ ] Tag the exact release commit using `v<version>`.
- [ ] Include concise release notes or a manifest changelog.
- [ ] For official Dalamud submission, disclose **Copilot** AI usage and the AI-generated icon.
- [ ] Submit new plugins to `testing/live` before requesting stable promotion.
