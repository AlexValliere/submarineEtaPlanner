# Submarine ETA Planner

[![Build](https://github.com/AlexValliere/submarineEtaPlanner/actions/workflows/build.yml/badge.svg)](https://github.com/AlexValliere/submarineEtaPlanner/actions/workflows/build.yml)
[![Version: 1.2.21](https://img.shields.io/badge/version-1.2.21-teal.svg)](CHANGELOG.md)
[![License: MIT](https://img.shields.io/badge/License-MIT-teal.svg)](LICENSE)

Plan your Free Company submarine fleets from one place. See what is ready to collect, what returns next, when leveling fleets should reach their target, how much your current farmers could earn, and how long your farming fuel will last.

The **Balance** shortcut shows the last observed gil in selected character wallets and visible FC chests. Click it to open **Income → Balances**. If your main has no FC, log in once and check **Include** under **Unassigned wallets**. Operations filters do not change the total.

**1.0.0 is the first stable release**, shaped by player use and in-game validation. The planner brings daily operations, progression, income, inventory, and fleet setup into a compact graphite-and-teal interface that adapts to your window size. Existing users keep their saved settings and fleet preferences when updating.

The planner uses local [Submarine Tracker](https://github.com/Infiziert90/SubmarineTracker) data. It does not collect submarines, send voyages, buy fuel, or modify tracker data; you perform workshop actions in game. The plugin makes no runtime web requests, and your fleet data stays local.

## Your fleet at a glance

| View | What you can do |
| --- | --- |
| **Operations** | Check **Fleet rows** for actions, use **Agenda** to see returns in order, and plan tank purchases across FCs in **Shopping list**. |
| **Leveling** | Forecast progress toward each FC's target rank, with routes, EXP, expected completion dates, and likely ranges. |
| **Unlocks** | Trace discovery paths in the unlock tree, check which sectors to visit next, or switch to the geographical map. |
| **Income** | Compare recorded salvage value, project 30/90/365-day earnings, and inspect separately recorded character wallets and FC chest gil. |
| **Inventory** | Plan parts before buying an FC house. Get a combined craft list with each watched FC’s share after counting fitted parts, character bags, chest tabs and retainers. |
| **FC Setup** | Choose visible FCs and favorites. Set targets, strategies, submarine roles, farming builds and routes, collection delays, and fuel reserves. |
| **Settings** | Adjust global simulation, route, data-source, build-profile, calculation-limit, and display preferences. |

Forecasts appear progressively as each FC finishes calculating. Unchanged fleets reuse their results, while missing data and uncertain unlocks remain clearly identified.

## Installation

Requires **XIVLauncher with Dalamud**. Install and enable **Submarine Tracker** for fleet forecasts, ranks and fitted parts. Inventory plans work before Tracker has recorded any submarines.

1. Type `/xlsettings` in the FFXIV chat box.
2. Open **Experimental** and scroll to **Custom Plugin Repositories**.
3. Paste the repository URL below into an empty field, press **+**, and ensure it is enabled.
4. Select **Save and Close**.
5. Type `/xlplugins`, search for **Submarine ETA Planner**, and select **Install**.
6. Install and enable **Submarine Tracker** from the plugin installer if needed.
7. Type `/seta` to open the planner.

```text
https://alexvalliere.github.io/submarineEtaPlanner/repo.json
```

If Submarine Tracker is unavailable, the planner keeps existing results visible, blocks fleet refreshes, and provides a shortcut to its installer page. The inventory watchlist and local part scans still work.

## Quick start

**Starting a new FC?** Open `/seta` and go to **Inventory → Watchlist → Add current FC** on your home world. New FCs default to four submarines. Adjust the fleet size if needed, then choose **View parts**. You can also **Plan an FC by name** and link it to the real FC later. See [Planning a new fleet](docs/USER_GUIDE.md#planning-a-new-fleet).

1. Open `/seta` and review **Operations**. **Fleet rows** highlights returns, low fuel, stale stock and setup issues. **Agenda** shows ready submarines and the next 1, 2, 4, 8 or 24 hours of arrivals. Expand a row to check its routes.
2. Open **FC Setup** and choose the FCs you want to see. Set each fleet's target and assign submarine roles. Visibility and favorites save automatically; target, strategy, and assignment edits use **Save changes**.
3. For farming submarines, optionally pin a route, adjust each collection delay, choose a fuel source and set safety stock. Open **Operations → Shopping list** and choose 1, 3, 6 or 12 months to total purchases across matching FCs.
4. Check **Leveling** for readiness forecasts, **Unlocks** for discovery paths, and **Income** for recorded salvage returns and current-farming income projections.
5. Use **Settings** for global preferences. Select **Save changes** to apply staged edits or **Discard changes** to abandon them.
6. Log in on each character on their home world to record their regular bags automatically. Open each FC chest tab and each retainer's inventory for a couple of seconds. Check **Inventory → Stored parts** for the counts. Choose **Next change → Missing only** to see which replacements you still need.
7. Open **Inventory → Craft list** for combined quantities. Choose **Next change only** or **Full profile**, then **Copy list**. For an FC with a special farming build, choose **Farming build** in **FC Setup** or **Inventory → Watchlist** and select **Apply build**.

New installations start with target rank **90**, **Recommended** leveling, FC-wide simulation, a **120-minute** collection delay, and a **20-second per-FC** calculation limit. Updates preserve existing settings. **Reset defaults** opens a confirmed, staged preview that you can review before saving.

### Reading the unlock tree

**Unlocks** opens in **Tree** view. Follow the arrows from left to right, or from top to bottom in narrow windows. Amber arrows show discoveries you can attempt now. A cyan ring marks an attempt underway. **Remaining only** keeps the unfinished branches and the sectors you can visit to start them.

Hover over a sector to trace its prerequisites. Click to pin the path, then click the sector again or click empty space to clear it. Switch to **Map** to see geographical positions with the same selection.

When two sectors share a source, the remaining path repeats that source. On Map 5, **L → N, L → Q** means discover N from L first, then revisit L for a chance to discover Q.

## Understanding the numbers

- **Forecasts are estimates.** Unlocks use a configurable 33% discovery chance per eligible visit by default. Expected dates and likely ranges describe modeled outcomes; locked sectors are never guaranteed.
- **Income is recorded gross salvage value.** It uses Submarine Tracker's local loot history and NPC sale prices. It is not net profit or proof of a sale, and missing history cannot be reconstructed.
- **Income projections assume your current farming pace continues.** They use the last 90 days of matching history, require 10 returns, and can borrow matching samples from your other visible FCs. When exact history is insufficient, a saved toggle allows labelled approximations from the immediately previous rank. Partial coverage and approximations are identified separately; future leveling and expenses are excluded.
- **Fuel runway is a projection.** It depends on your farming routes, collection delays, reserves, and last known stock. Fuel observations come from the character currently being played and remain available locally after switching characters.
- **Balances are last observed snapshots.** Log in on each character and open each FC chest to record them. Use **Include** to choose which wallets count. Selected unassigned wallets contribute only to the overall balance. After transferring gil, update both sides of the transfer for an accurate total. Retainers are excluded.

See the [user guide](docs/USER_GUIDE.md) for detailed filters and save behavior, income-chart coverage, calculation limits, unlock probabilities, fuel observations, and data handling.

## Chat commands

| Command | Action |
| --- | --- |
| `/seta` | Toggle the planner on Operations. |
| `/seta settings` | Open Settings. |
| `/seta refresh` | Open Operations and fully recalculate forecasts. |
| `/seta balance-debug` | Show the latest wallet-to-FC association diagnostic in chat and the plugin log. |
| `/seta help` | List available commands. |

## Data and support

The planner reads Submarine Tracker's database from the standard XIVLauncher configuration path:

```text
pluginConfigs\SubmarineTracker\submarine-sqlite.db
```

You can override the database path in **Settings → Data Source**.

Report bugs or request features through [GitHub Issues](https://github.com/AlexValliere/submarineEtaPlanner/issues). Include the plugin version, any warning shown by the planner, and whether Submarine Tracker is installed and enabled.

## Credits and transparency

Submarine ETA Planner uses data and calculation concepts adapted from [Submarine Tracker](https://github.com/Infiziert90/SubmarineTracker). Thank you to the players who use the planner and help improve it through feedback and in-game validation.

The project uses the [MIT License](LICENSE). See [Third Party Notices](THIRD_PARTY_NOTICES.md) and [Route Data Provenance](docs/ROUTE_DATA_PROVENANCE.md) for attribution, the complete SubmarineTracker MIT notice, and bundled-data provenance.

Development used substantial AI assistance under human direction and in-game validation. The installer icon was generated with AI image tooling. See [AI Usage Disclosure](AI_USAGE.md) for the complete declaration.

## Development

To test changes locally alongside the installed plugin, follow the [dev build and in-game checklist](docs/DEV_TESTING.md). The dev build opens with `/setadev` and keeps its settings separate from `/seta`.

The projects target **.NET 10**; the plugin uses **Dalamud API 15**. Building the plugin also requires the matching Dalamud development libraries. See the [build workflow](.github/workflows/build.yml) for the development-library setup used in CI.

```powershell
dotnet restore SubmarineEtaPlanner.sln
dotnet test tests/SubmarineEtaPlanner.Tests/SubmarineEtaPlanner.Tests.csproj --configuration Release --no-restore
dotnet build src/SubmarineEtaPlanner/SubmarineEtaPlanner.csproj --configuration Release --no-restore
pwsh -NoProfile -File ./tools/Verify-RouteData.ps1
```

For core-only validation with the .NET 10 SDK:

```powershell
dotnet test tests/SubmarineEtaPlanner.Tests/SubmarineEtaPlanner.Tests.csproj --configuration Release
```

See the [Public Release Checklist](docs/PUBLIC_RELEASE_CHECKLIST.md) for release preparation and the [D17 Submission Template](docs/D17_SUBMISSION.md) for official Dalamud submissions. This release is named **1.2.21**, with **1.2.21.0** used in the plugin's four-part assembly and repository version fields.

See the [Changelog](CHANGELOG.md) for release history.
