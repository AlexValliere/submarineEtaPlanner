# Testing the planner in Dalamud

The installed **Submarine ETA Planner** keeps its `/seta` command. The local **Submarine ETA Planner (Dev)** opens with `/setadev`. Both read SubmarineTracker data without writing to it. Each has its own window, preferences, fuel, gil and part observations.

## Run the headless popup test

On Windows with the Dalamud development files installed, run the same suite as CI.

```powershell
dotnet test tests/SubmarineEtaPlanner.Tests/SubmarineEtaPlanner.Tests.csproj -c Release -p:EnableImGuiTests=true
```

The test uses `DALAMUD_HOME` or the default `%APPDATA%\XIVLauncher\addon\Hooks\dev` folder. It sends mouse input to a private ImGui context using synthetic observations and plain buttons in place of the icon font. It never opens the game or touches saved records. Omit the property to run the portable suite without Dalamud.

## Preview the interface without the game

`tools/UiPreview` draws the real planner window with an invented fleet. It needs an installed game for sector names and Dalamud's dev files, reads both without changing them, and never opens your plugin settings or Submarine Tracker's database.

```powershell
dotnet run --project tools/UiPreview -c Release -- serve
```

Open `http://localhost:5178` to click through it. Replace `serve` with `shots --out artifacts/ui` to save a picture of every page and state, adding `--size 780x520` for the smallest window or `--only fleet,unlocks` for some of them. Use `bench` to time each page.

Run this from the repository root after changing how a page looks. It recreates the pictures of the README and user guide in `docs/images`.

```powershell
dotnet run --project tools/UiPreview -c Release -- docs
```

These pictures are public. Keep the tags, characters and servers in `tools/UiPreview/DemoData.cs` unrelated to a real fleet.

Fonts and game textures can differ slightly from Dalamud's. Check the result in game before a release.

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

## Parts checks in game

1. On your home world, leave a chest tab open for two seconds. Check **Parts → In storage** for its tab number, timestamp and quantities. Switch to an empty tab, then to the gil page. Check that the other tabs keep their counts.
2. With the inventory closed, check that **Bags** matches the character's four regular pages. Open two retainers' inventories, including one with no parts. Check the owner and retainer names and test both normal and expanded layouts. Confirm that saddlebags and market listings stay excluded.
3. Check a transfer between storage and character bags after both counts settle. The combined FC count should stay the same. Switch to an alt, verify both characters appear separately with one shared chest, then restart the dev plugin and verify the counts and timestamps. Check that another FC has separate totals.
4. With the example build ranges in the [user guide](USER_GUIDE.md), verify the rank 15, 25 and 90 changes in **To craft**, for **Next change** and **Every change**. Compare **ready** with what you can really refit, and an open row with the parts fitted in game. In **In storage**, choose the bin, cancel, then confirm it on a test record and reopen that source to restore the scan.
5. Before Tracker has any fleets, open **Parts → Planned FCs → Add an FC** and plan an FC by name. With an SSSS starter build and four places, check for four of each Shark part. Confirm a plan by name has no storage until linked. On a home-world character, link the plan to the current FC and check the recorded bags. Verify that Fleet, Income and Leveling have no planned submarines.
6. Add the FC you are playing in, without a workshop, and verify that four submarines are planned. Once Tracker records a first submarine, check for a single row with one filled and three outlined places. Plan two, remove that FC, refresh and reload the plugin. Verify that the FC stays off the list and that adding it again restores the chosen size and recorded storage. With **Add new FCs from SubmarineTracker by themselves** turned off, check that FCs on the list still sync.
7. In **To craft**, compare the board with the FCs below it for both scopes. Point at an FC, open one, pick a part and clear it again: the total, list and board should always agree. Search for one FC and check that the total follows. Hide, restore and remove an FC. Paste **Copy list** and **Copy with FCs** somewhere, including an FC that was never seen.
8. In **FC setup → Parts**, choose **Change** beside **Farming build** and pick other parts, a modified one and a submarine's build. Confirm the build in **Planned FCs** and check the new totals without a refresh. Go back to the build profile. Check Automatic at the target, Farming below the target, explicit Leveling and Paused. With a profile that only changes below the target rank, farmers without a farming build should have nothing to craft. Verify other FCs, fuel and projected income remain unchanged.
9. Keep the planner closed and log in on the home world of an alt whose FC is absent from both Tracker and the list. Wait for the character to load, then switch to another character and reload the plugin. Verify that **Add an FC** shows the alt’s FC tag and world. Check that the FC only joins the list when chosen.
10. Untick **Craft for it** for an FC with mixed builds. Verify that it leaves **To craft** for both scopes and the copied lists, and that its name stands under the list. Confirm that **In storage** still updates and that Fleet and Income stay unchanged. Reload the plugin, then tick the same choice in **FC setup → Parts** and check that its settings and missing parts return. With every FC left out, verify that the page says so.
11. Repeat in the smallest window, at 150% scaling, and with a gamepad or keyboard.

## P1 checks in game

Use existing tracker data where available. The automated tests cover rare cases without having to edit the live tracker database.

| Area | What to check in the dev window |
| --- | --- |
| Farming pins | Check an invalid pin in FC setup. Its reason should be visible under the route and listed at the top, the current voyage should remain intact, and Fleet should show **Route?** once it is in port. The affected fuel purchase and income estimate should be withheld. Click the route, pin a valid one and check that eligible estimates return. In the route window, remove a stop from the middle and add it back: the order should be the same. Hover a dimmed stop for its reason, try **Use another map** and **Unpin**. |
| Unconfirmed returns | For a voyage with a known return time and missing route, compare Fleet and Leveling at the deadline and after refresh. Expect a workshop check. Only confirmed returns should count as ready to collect. |
| Income → Earned | Compare the amount for a few periods with the game. FCs without returns, returns without salvage and history that could not be read should look different. Point at an FC and check its share in the chart, then at a bar. Leveling FCs should be part of the total. |
| Income → Forecast | Compare the daily amount with what the same submarines earned. Open an FC with a missing estimate and check the reason. Turn **Use returns from one rank lower** off and on: submarines that just ranked up should lose and regain their estimate. |
| Income → Balances | Open an FC chest and log in on a character that the amber line mentions, and check that the line changes. Clear **Count** for a character and check the total and the amount in the sidebar. |
| Leveling estimates | Check the simulation completion counts and reasons when a limit is reached. A range based on completed simulations alone should be labeled conditional. A fully successful run should retain its normal estimate. |

## P2 checks in game

The dev build includes the following changes on top of P1. Use `/setadev` for these checks. Fleet starts on **List** after a reload and remembers the chosen view for the session.

| Area | What to check in the dev window |
| --- | --- |
| Fleet → List | Compare the groups with the game. Collect or send a submarine and check that its FC moves after the update. Favorite an FC and check it only moves inside its group. Every number above the list should match the rows it leaves. Check that **Log in as** names the right character for a few FCs, and point at the name for where it comes from. Open **Missing an FC?** at the end of the list, with an FC hidden and as a character of an FC that Tracker does not know. |
| Fleet, expanded row | Follow the instruction for an FC with several submarines ready. Check the routes, the leveling date against **Leveling**, and the fuel line against **FC setup**. Hover submarines and the fuel line. Open **Setup** and use **Back to Fleet**: the search, filter and open rows should be as you left them. |
| Sidebar | Narrow the window until only icons remain. Dots should match the numbers. Edit a setting and an FC without saving and check for **Unsaved**. Start and stop a calculation from the sidebar. Repeat with a gamepad or keyboard navigation and check that the focused control is outlined. |
| Fleet → Timeline | Compare a few markers with the return times in **List**. Point at the chart and check the count against the FCs that light up. Click to keep a time, drag to another one, then use **Back to now**. Step through returns with the arrows, then repeat with a gamepad or keyboard. Click an FC's name to open it. Leave a time kept until it passes: it should be dropped. |
| Timeline layout | At 100% and 150% scaling and in the smallest window, every FC should fit without scrolling where there is room, and the clock should stay in place while the rows scroll. Dragging on the chart must not move the window. Search for one FC: the clock should not rescale. |
| Leveling | Compare the ranks and dates of a few FCs with **Fleet**. Give one FC its own target and strategy, and check its line and sentence. Change the target in **Settings** and recalculate: the last date should stay with **Calculating** below it until the new one arrives. |
| Leveling, voyages | Open a submarine and compare its first steps with the game: current voyage, next route and fitted build. Hover a step that unlocks something and one that needs an unlock. Before an underlined build, check the parts named in the tooltip. Use **Show all steps** on a low-rank submarine, then walk the list with a gamepad or keyboard. |
| Unlocks | For an FC with sectors left, compare the first lines with the game: the sector to visit is open, the one to discover is not, and a submarine at sea to that sector is named with its return time. Collect it and check that the line changes after the update. An open submarine slot sector you have not visited should come first. |
| Unlocks, views | Click a sector and switch between **Tree**, **Map** and **List**. Follow a link in its path to another map, then clear it with **Clear**, a second click and a click on empty space. Search for a name, try **Remaining only** and pick a finished FC. Repeat with a gamepad or keyboard, in the smallest window and at 150% scaling. |
| Fleet → Fuel to buy | Pick 1, 3, 6 or 12 months. Compare the total with the same period in each included FC's setup. Check that changing the search or role filter updates the scope and that hidden FCs stay out. Each FC keeps its own reserve and surplus. |
| Recount fuel | If a departure happened after the last offline count, filter by **Recount fuel**, open the FC and choose **Enter count**. Confirm the FC name and world. Use **Enter the new count** to preview a correction, then discard it or save a verified count. A fresh observation or a saved manual count should clear the warning. |
| Entered tanks | Enter a count and save it, then send a submarine. After the update, the line below the number should have the tanks of that voyage taken off, and **Fleet** should agree. Choose **I have … now** and save: it should start again from the entered number. |
| Fuel in a mixed fleet | Compare the tanks of a full send with the next routes of the farming and leveling submarines. Set the leveling one to **Paused** without saving: the tanks for each full send, the tanks a day and the tanks to buy should go down. |
| Collected farmer | Collect a farmer without a pin and do not send it. **Fleet** should show **Next, same as last time**, and its FC should stay in **Fuel to buy**. |
| Closed window | Start a calculation from the sidebar, close the window before it finishes and open it again. It should start again by itself. After you stop one from the sidebar, it should stay stopped. |
| FC setup | Compare **To finish** with the sidebar number. Follow each line at the top of an unfinished FC. Change a value and change it back: the save bar should come and go. Edit an FC, pick another one and try **Save**, **Discard** and **Keep editing**. Hide an FC with the eye, check that it leaves the other pages, then **Show** it. Repeat in a narrow window. |
| Settings | Change the target rank by typing and by dragging, and compare the numbers on the line with **Fleet**. Change values in all three views, check that the bar names them, then try **Discard**, a **Default** link and **Reset everything**. Save one change and reload the plugin. Point at **Save** and check that only changes to a forecast start a calculation. Give an FC its own target and follow the line that names it. |
| Settings → Builds | Before touching anything, compare the rows with your old build profile. Drag an edge against its neighbour, add a change, pick parts and remove it. Check **Parts → To craft** after saving. |
| Settings → Advanced | Choose **Another file**, enter a path that does not exist and one in quotes, and check the line below it. Go back to **Standard place** before saving. Repeat the three views with a gamepad or keyboard, in the smallest window and at 150% scaling. |
| Mixed assignments | In FC setup, try Farming or Paused below the target rank. Current voyages should stay visible in Fleet. In a mixed fleet, Leveling should list that submarine under **Not leveling**, without a dot or a date. |
| Collection delay | Click the time under **Resend after** for a farmer, choose **Own delay** and change the minutes. Check the fuel result. Discard should restore the saved delay. Save should survive a reload and affect the farming fuel and projected income calculations. |
| Usual resend time | In **Settings → Forecast**, compare the line under **Resend after** with how you really play, and point at it for each FC. **Use** should fill in the time and show the save bar. **Discard** should bring the old one back. While the setting is far from what leveling submarines do, **Leveling** should say so, and **Income → Forecast** the same for farmers. Both lines should lead back to the setting, also in the smallest window. In **FC setup**, the popup of a delay should offer the usual wait only when it differs from the delay in use. |
| Fuel confirmation | With **Automatic** and with **One character**, open **Forget this count** for an offline character. The dialog should take focus and stay open without a click. Check that the name matches the chosen character. Choose **Cancel** and reopen it. The count should remain. Automated tests use disposable observations for confirmation. |
| Local storage | If a save fails, fuel or balance records should show a retry time. If the file cannot be safely loaded, the notice should explain that a reload is needed. The automated tests use temporary files to exercise both cases. |
| History refresh | During a long refresh, cancel and retry. Compare recorded returns and gil totals across equal periods. A fresh read should pick up newly recorded loot even if the fleet forecast is unchanged. |

### Measuring performance

The Development build logs one **Dev draw** sample per view and visible FC count after 200 frames with a loaded snapshot. The sample reports the 95th percentile of window draw duration and managed bytes allocated on the drawing thread. Fleet (logged as Operations) counts visible FCs before search and role filtering. FC setup and Unlocks measure the selected FC. These local measurements contain no FC names or character data.

Compare first opening and steady drawing separately in Dalamud's plugin statistics. Check 1, 10 and 25 visible FCs when available. Change visibility in the dev build only and restore the original selection after testing. The background ETA calculation log measures a different operation.

## Automated checks

Run the regression suite from the repository root.

```powershell
dotnet test tests/SubmarineEtaPlanner.Tests/SubmarineEtaPlanner.Tests.csproj --configuration Release
```
