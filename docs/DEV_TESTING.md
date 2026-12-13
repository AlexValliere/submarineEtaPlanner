# Testing the planner in Dalamud

The installed **Submarine ETA Planner** keeps its `/seta` command. The local **Submarine ETA Planner (Dev)** opens with `/setadev`. Both read SubmarineTracker data without writing to it. Each has its own window, preferences, fuel observations and gil observations.

## Run the headless popup test

On Windows with the Dalamud development files installed, run the same suite as CI.

```powershell
dotnet test tests/SubmarineEtaPlanner.Tests/SubmarineEtaPlanner.Tests.csproj -c Release -p:EnableImGuiTests=true
```

The test uses `DALAMUD_HOME` or the default `%APPDATA%\XIVLauncher\addon\Hooks\dev` folder. It sends mouse input to a private ImGui context using synthetic observations and plain buttons in place of the icon font. It never opens the game or touches saved records. Omit the property to run the portable suite without Dalamud.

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

## P2 checks in game

The dev build includes the following changes on top of P1. Use `/setadev` for these checks. Operations starts on **Fleet rows** after a reload and remembers the chosen view for the session.

| Area | What to check in the dev window |
| --- | --- |
| Operations → Agenda | Check **Ready now** and the upcoming window. Expand a submarine to see its current and next routes. Change the window, time format and search. Confirm simultaneous arrivals stay separate and an arrival moves to the top group when due. **Soon** marks returns within one hour. |
| Agenda layout | At 100% and 150% scaling, compare single-digit and double-digit minutes in both row densities. Collapsed rows should have equal heights. Scroll a long list and check the headings stay aligned. A narrower window stacks fields consistently. Only opening a row should add space for route details. |
| Operations → Shopping list | Pick 1, 3, 6 or 12 months. Compare the total with the same period in each included FC's fuel details. Check that changing the search or role filter updates the scope and that hidden FCs stay out. Each FC keeps its own reserve and surplus. |
| Check stock | If a departure happened after the last offline count, open **Check stock** and **Update stock**. Confirm the FC name and world. Use **Enter manual count** to preview a correction, then discard it or save a verified count. A fresh observation or a saved manual count should clear the warning. |
| Mixed assignments | In FC Setup, try Farming or Paused below the target rank. Current voyages should stay visible in Operations. In a mixed fleet, Leveling should show the assignment and exclude that submarine from target estimates. |
| Collection delay | Under **Assignment / delay**, uncheck **Use global** for a farmer and change the minutes. Check the fuel preview. Discard should restore the saved delay. Save should survive a reload and affect the farming fuel and projected income calculations. |
| Fuel confirmation | In both Automatic and Observed character mode, open **Forget stored observation** for an offline character. The modal should take focus above the stock card and stay open without a click. Check that the name matches the chosen character. Choose **Cancel** and reopen the modal. The count should remain and the card should regain focus on close. Automated tests use disposable observations for confirmation. |
| Local storage | If a save fails, fuel or balance records should show a retry time. If the file cannot be safely loaded, the notice should explain that a reload is needed. The automated tests use temporary files to exercise both cases. |
| History refresh | During a long refresh, cancel and retry. Compare recorded returns and gil totals across equal periods. A fresh read should pick up newly recorded loot even if the fleet forecast is unchanged. |

### Measuring performance

The Development build logs one **Dev draw** sample per view and visible FC count after 200 frames with a loaded snapshot. The sample reports the 95th percentile of window draw duration and managed bytes allocated on the drawing thread. Operations counts visible FCs before search and role filtering. FC Setup measures the selected FC. These local measurements contain no FC names or character data.

Compare first opening and steady drawing separately in Dalamud's plugin statistics. Check 1, 10 and 25 visible FCs when available. Change visibility in the dev build only and restore the original selection after testing. The background ETA calculation log measures a different operation.

## Automated checks

Run the regression suite from the repository root.

```powershell
dotnet test tests/SubmarineEtaPlanner.Tests/SubmarineEtaPlanner.Tests.csproj --configuration Release
```
