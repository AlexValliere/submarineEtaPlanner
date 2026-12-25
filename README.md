# Submarine ETA Planner

[![Build](https://github.com/AlexValliere/submarineEtaPlanner/actions/workflows/build.yml/badge.svg)](https://github.com/AlexValliere/submarineEtaPlanner/actions/workflows/build.yml)
[![Version: 1.3.2](https://img.shields.io/badge/version-1.3.2-teal.svg)](CHANGELOG.md)
[![License: MIT](https://img.shields.io/badge/License-MIT-teal.svg)](LICENSE)

Plan your Free Company submarine fleets from one place. See what is ready to collect, what returns next, when leveling fleets should reach their target, how much your current farmers could earn, and how long your farming fuel will last.

![The Fleet page: which FCs are ready now, which are due in the next 4 hours, who to log in as and how much fuel is left](docs/images/fleet.png)

*All pictures use demo data. The FCs, characters and amounts are invented.*

The amount beside **Income** in the sidebar is the last observed gil in selected character wallets and visible FC chests. Click it to open **Income → Balances**. If your main has no FC, log in once and tick **Count** under **Characters without an FC**. Fleet filters do not change the total.

**1.0.0 is the first stable release**, shaped by player use and in-game validation. The planner brings daily operations, progression, income, inventory, and fleet setup into a compact graphite-and-teal interface that adapts to your window size. Existing users keep their saved settings and fleet preferences when updating.

The planner uses local [Submarine Tracker](https://github.com/Infiziert90/SubmarineTracker) data. It does not collect submarines, send voyages, buy fuel, or modify tracker data; you perform workshop actions in game. The plugin makes no runtime web requests, and your fleet data stays local.

## Your fleet at a glance

| View | What you can do |
| --- | --- |
| **Fleet** | See which character to visit next, what to do there and when everyone is back. Use **Timeline** to choose when the next round is worth it and **Fuel to buy** to plan tank purchases across FCs. |
| **Leveling** | See how far each submarine is from its target rank and when each FC can start farming. Open one for every voyage on the way: route, unlocks, parts to change and EXP. |
| **Unlocks** | See which sector to visit next, what that can discover and what it leads to. Follow the paths as a tree, on the sea map or in a list. |
| **Income** | See what your returns earned and which FC brought it in, what your farmers should earn from here, and the gil on your characters and in your FC chests. |
| **Parts** | See every part to craft on one board, each FC’s share of it, and which submarines can be refitted with what you already have in bags, FC chests and retainers. Plan parts before buying an FC house. |
| **FC setup** | See which FCs still need something, and set each one’s submarine roles, farming routes, fuel, target, strategy and farming build. Choose favorites and hide FCs. |
| **Settings** | Drag the target rank and see which submarines it moves, choose how routes are picked, and set which parts to fit at which rank. |

<table>
  <tr>
    <td width="50%" valign="top"><img src="docs/images/timeline.png" alt="Timeline with one row per FC and a line at 10:30"><br><b>Timeline.</b> Move the line to see who is ready by then.</td>
    <td width="50%" valign="top"><img src="docs/images/leveling.png" alt="Leveling with every submarine between rank 1 and the target rank"><br><b>Leveling.</b> See when each FC can start farming.</td>
  </tr>
  <tr>
    <td valign="top"><img src="docs/images/unlocks.png" alt="Unlocks with the next sectors to visit above a tree of the map"><br><b>Unlocks.</b> Know which sector to visit next and why.</td>
    <td valign="top"><img src="docs/images/income.png" alt="Income with the gil earned each day and by each FC"><br><b>Income.</b> See what came in and which FC earned it.</td>
  </tr>
  <tr>
    <td valign="top"><img src="docs/images/parts.png" alt="Parts with a board of the hulls, sterns, bows and bridges to craft"><br><b>Parts.</b> See what to craft and what you already have.</td>
    <td valign="top"><img src="docs/images/fuel-to-buy.png" alt="Fuel to buy with the tanks each FC needs for the chosen months"><br><b>Fuel to buy.</b> Plan tank purchases for months ahead.</td>
  </tr>
</table>

The [User Guide](docs/USER_GUIDE.md#setting-up-an-fc) also shows **FC setup** and **Settings**.

Forecasts appear progressively as each FC finishes calculating. Unchanged fleets reuse their results, while missing data and uncertain unlocks remain clearly identified.

## Installation

Requires **XIVLauncher with Dalamud**. Install and enable **Submarine Tracker** for fleet forecasts, ranks and fitted parts. Parts plans work before Tracker has recorded any submarines.

1. Type `/xlsettings` in the FFXIV chat box.
2. Open **Experimental** and scroll to **Custom Plugin Repositories**.
3. Paste the repository URL below into an empty field, press **+**, and ensure it is enabled.
4. Select **Save and Close**.
5. Type `/xlplugins`, search for **Submarine ETA Planner**, and select **Install**.
6. Install and enable **Submarine Tracker** from the plugin installer if needed.
7. Type `/seta` to open the planner.
8. In each FC's workshop, open **Submersible Management** at the Voyage Control Panel once. Submarine Tracker only records submarines it has seen there, so an FC appears in the planner after that.

```text
https://alexvalliere.github.io/submarineEtaPlanner/repo.json
```

If Submarine Tracker is unavailable, the planner keeps existing results visible, blocks fleet refreshes, and provides a shortcut to its installer page. **Parts** still works with the FCs you planned and the storage it has seen.

## Quick start

**Starting a new FC?** Open `/seta` and go to **Parts → Planned FCs → Add an FC** on your home world. New FCs default to four submarines. Click the places in its row to plan fewer, then see **To craft**. An FC that does not exist yet can be planned by name and linked to the real one later. See [Planning a new fleet](docs/USER_GUIDE.md#planning-a-new-fleet).

1. Open `/seta` and start at the top of **Fleet**. **Ready now** lists the FCs worth a visit and who to log in as, followed by the ones due in your next 1, 2, 4, 8 or 24 hours. Click a row for the steps, routes, leveling date and fuel.
2. Open **FC setup**. Pick an FC with an amber dot and follow the lines at its top. Set submarine roles and the target rank, then **Save**. The star and the eye, which choose your favorites and the FCs you see, save immediately.
3. For farming submarines, click a route to pin another one, and check where the tank count comes from. Open **Fleet → Fuel to buy** and choose 1, 3, 6 or 12 months to total purchases across matching FCs.
4. Check **Leveling** for when each FC can start farming, **Unlocks** for the sectors to visit next, and **Income** for what your returns earned and what your farmers should earn.
5. Use **Settings** for what applies to every FC: the target rank, the strategy and the builds. Nothing changes until you choose **Save**, and **Discard** takes your edits back.
6. Log in on each character on their home world to record their regular bags automatically. Open each FC chest tab and each retainer's inventory for a couple of seconds. Check **Parts → In storage** for the counts.
7. Open **Parts → To craft** for what is still missing. Choose **Next change** or **Every change**, then **Copy list**. For an FC with a special farming build, pick its parts in **FC setup** or by opening its row in **Parts → Planned FCs**.

New installations start with target rank **90**, **Recommended** leveling, FC-wide simulation, a **120-minute** collection delay, and a **20-second per-FC** calculation limit. Updates preserve existing settings. **Reset everything** in **Settings** brings the defaults back, and you can look them over before saving.

### Reading the unlock tree

The list at the top of **Unlocks** says where to go next. Each line gives the sector to visit, the one it can discover, what that leads to and whether a submarine is already on its way.

Below it, follow the arrows from left to right, or from top to bottom in narrow windows. A solid teal sector can be discovered now and no submarine is trying yet. A small ship marks one that a submarine is trying to discover. **Remaining only** keeps the unfinished branches and the sectors you can visit to start them.

Point at a sector to see what it takes and trace the path to it. Click to keep it, then click it again or click empty space to clear it. **Map** shows the same sectors at their place in the sea, and **List** by name.

When two sectors share a source, the remaining path repeats that source. On Map 5, **L → N, then L → Q** means discover N from L first, then revisit L for a chance to discover Q.

## Understanding the numbers

- **Forecasts are estimates.** Unlocks use a configurable 33% discovery chance per eligible visit by default. Expected dates and likely ranges describe modeled outcomes; locked sectors are never guaranteed.
- **Income is recorded gross salvage value.** It uses Submarine Tracker's local loot history and NPC sale prices. It is not net profit or proof of a sale, and missing history cannot be reconstructed.
- **The income forecast assumes your current farming pace continues.** It uses the last 90 days of matching history, requires 10 returns, and can borrow matching returns from your other visible FCs. **Use returns from one rank lower** keeps an estimate right after a rank up. Submarines without an estimate are named and not counted. Future leveling and expenses are excluded.
- **Fuel runway is a projection.** It depends on your farming routes, the voyages planned for submarines that level beside your farmers, collection delays, reserves, and last known stock. A number you enter yourself goes down with every recorded send. Fuel observations come from the character currently being played and remain available locally after switching characters.
- **Balances are last observed snapshots.** Log in on each character and open each FC chest to record them. Use **Count** to choose which characters are part of the total. A character without an FC adds to the overall total only. After transferring gil, update both sides of the transfer for an accurate total. Retainers are excluded.

See the [user guide](docs/USER_GUIDE.md) for detailed filters and save behavior, income history, calculation limits, unlock probabilities, fuel observations, and data handling.

## Chat commands

| Command | Action |
| --- | --- |
| `/seta` | Toggle the planner on Fleet. |
| `/seta settings` | Open Settings. |
| `/seta refresh` | Open Fleet and fully recalculate forecasts. |
| `/seta balance-debug` | Show the latest wallet-to-FC association diagnostic in chat and the plugin log. |
| `/seta help` | List available commands. |

## Data and support

The planner reads Submarine Tracker's database from the folder next to its own, where Dalamud keeps the files of every plugin:

```text
pluginConfigs\SubmarineTracker\submarine-sqlite.db
```

This is the same on Windows, Linux, Steam Deck and Mac, and with a launcher folder of your choice. You can enter another path in **Settings → Advanced**.

Report bugs or request features through [GitHub Issues](https://github.com/AlexValliere/submarineEtaPlanner/issues). Include the plugin version, any warning shown by the planner, and whether Submarine Tracker is installed and enabled.

## Credits and transparency

Submarine ETA Planner uses data and calculation concepts adapted from [Submarine Tracker](https://github.com/Infiziert90/SubmarineTracker). Thank you to the players who use the planner and help improve it through feedback and in-game validation.

The project uses the [MIT License](LICENSE). See [Third Party Notices](THIRD_PARTY_NOTICES.md) and [Route Data Provenance](docs/ROUTE_DATA_PROVENANCE.md) for attribution, the licenses of SubmarineTracker and the bundled libraries, and bundled-data provenance. The download includes the license texts.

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

See the [Public Release Checklist](docs/PUBLIC_RELEASE_CHECKLIST.md) for release preparation and the [D17 Submission Template](docs/D17_SUBMISSION.md) for official Dalamud submissions. This release is named **1.3.2**, with **1.3.2.0** used in the plugin's four-part assembly and repository version fields.

See the [Changelog](CHANGELOG.md) for release history.
