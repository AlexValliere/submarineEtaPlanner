# Testing the planner in Dalamud

The installed **Submarine ETA Planner** keeps its `/seta` command. The local **Submarine ETA Planner (Dev)** opens with `/setadev`. Both read SubmarineTracker data without writing to it. Each has its own window, preferences, fuel observations and gil observations.

## Rebuild a registered plugin

From the repository root, run this after changing the code.

```powershell
pwsh -NoProfile -File ./tools/Build-DevPlugin.ps1
```

The script checks the bundled route data, builds the Development configuration with locked dependencies and stages the files under `artifacts/dev/`. It copies the entry DLL last so Dalamud can reload it. The release package and installed plugin stay separate.

Open `/setadev refresh` to recalculate. Check the **(Dev)** window title before changing preferences. If the command is missing, open `/xlplugins`, scan for dev plugins and check that **Submarine ETA Planner (Dev)** is enabled. Keep the checkout in place since Dalamud watches the DLL by absolute path.

## Register once on a new machine

Use the .NET 10 SDK, Dalamud API 15 development libraries and PowerShell 7.5 or later. Enable Dalamud developer mode, close FFXIV and XIVLauncher, then run the build command above. Skip this section if the DLL is already registered.

```powershell
# Check compatibility without writing any settings
pwsh -NoProfile -File ./tools/Register-DevPlugin.ps1 -CopySettings

# Register the dev DLL in the default profile and enable startup and auto-reload
pwsh -NoProfile -File ./tools/Register-DevPlugin.ps1 -Apply -CopySettings
```

Registration backs up `dalamudConfig.json` beside the original as `dalamudConfig.pre-SubmarineEtaPlannerDev-<id>.bak`. The optional `-CopySettings` seeds the dev preferences once from the installed plugin if no dev settings exist. The dev window starts closed. Live fuel and balance observations accumulate separately, so a newly registered build may initially show missing stock or balances.

To stop testing, disable **Submarine ETA Planner (Dev)** in `/xlplugins`. To stop discovery as well, remove just the `artifacts/dev/SubmarineEtaPlannerDev.dll` location in Dalamud's dev plugin settings. Restoring an old full backup can erase unrelated settings changes.

## P1 checks in game

Use existing tracker data where available. The automated tests cover rare cases without having to edit the live tracker database.

| Area | What to check in the dev window |
| --- | --- |
| Farming pins | Check an invalid pin in FC Setup. Its reason should be visible, the current voyage should remain intact, and Operations should prompt for a route. The affected fuel purchase and income estimate should be withheld. Choose a valid route and check that eligible estimates return. |
| Unconfirmed returns | For a voyage with a known return time and missing route, compare Operations and Leveling at the deadline and after refresh. Expect a workshop check. Only confirmed returns should count as ready to collect. |
| Income → History | Compare periods and toggle the chart. Missing data, no returns and a recorded zero should remain distinguishable. Partial coverage should stay visible with the chart hidden. Gil per salvage return should count only returns with tracked salvage. |
| Leveling estimates | Check the simulation completion counts and reasons when a limit is reached. A range based on completed simulations alone should be labeled conditional. A fully successful run should retain its normal estimate. |

For a quick performance check, compare the first opening with subsequent refreshes in Dalamud's plugin statistics. Record any recurring slow frames separately from the background forecast duration.

Run the regression suite from the repository root.

```powershell
dotnet test tests/SubmarineEtaPlanner.Tests/SubmarineEtaPlanner.Tests.csproj --configuration Release
```
