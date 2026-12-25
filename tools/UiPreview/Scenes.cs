using SubmarineEtaPlanner.Planner;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SubmarineEtaPlanner.UiPreview;

internal static class Scenes
{
    /// <summary>The last change comes after the usual target rank.</summary>
    private static BuildProfileStep[] LaterChange => [new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 99, "SSUW"), new(100, 999, "WSCC")];

    private static BuildProfileStep[] TwoChanges => [new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 94, "SSUW"), new(95, 104, "SSUC"), new(105, 999, "WSCC")];

    private static readonly (string Name, Action<PreviewHost> Setup)[] All =
    [
        ("01-fleet", host => host.Window.PreviewPage("Operations")),
        ("02-fleet-open", host => { host.Window.PreviewPage("Operations"); host.Window.PreviewExpand("fleet", "TIDE"); }),
        ("03-fleet-scrolled", host => { host.Window.PreviewPage("Operations"); host.Settle(TimeSpan.FromSeconds(1)); host.Wheel(new Vector2(900, 800), -40); host.HideMouse(); }),
        ("04-timeline", host => Timeline(host)),
        ("05-fuel-to-buy", host => { host.Window.PreviewPage("Operations"); host.Window.PreviewOperations("Shopping"); }),
        ("06-leveling", host => host.Window.PreviewPage("Leveling")),
        ("07-unlocks", host => Unlocks(host, "SEAL")),
        ("x01-unlocks-map", host => { Unlocks(host, "SEAL"); host.Window.PreviewUnlockMap(4, view: "Map"); }),
        ("x02-unlocks-kept", host => { Unlocks(host, "FOAM"); host.Window.PreviewUnlockMap(2, 45); }),
        ("x03-unlocks-done", host => { Unlocks(host, "TIDE"); host.Window.PreviewUnlockMap(1); }),
        ("x04-unlocks-trying", host => { Unlocks(host, "WAVE"); }),
        ("x05-unlocks-search", host => { Unlocks(host, "FOAM"); host.Window.PreviewUnlockSearch("isle"); }),
        ("x06-unlocks-gaps", host => { Gaps(host); }),
        ("x07-unlocks-all-next", host => { Gaps(host); host.Window.PreviewUnlockMore(); }),
        ("x08-unlocks-list", host => { Gaps(host); host.Window.PreviewUnlockMap(1, 29, "List"); }),
        ("x09-unlocks-list-remaining", host => { Gaps(host); host.Window.PreviewUnlockMap(4, view: "List", remaining: true); }),
        ("x10-unlocks-remaining", host => { Gaps(host); host.Window.PreviewUnlockMap(1, remaining: true); }),
        ("x11-unlocks-remaining-map", host => { Gaps(host); host.Window.PreviewUnlockMap(1, view: "Map", remaining: true); }),
        ("x12-unlocks-unknown", host => { Unlocks(host, "SEAL"); host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewUnlockUnknown("SEAL"); host.Window.PreviewUnlockMap(1); }),
        ("x13-unlocks-pointing", host => { Gaps(host); host.Window.PreviewUnlockMap(1); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(745, 611)); }),
        ("x14-unlocks-fc-list", host => { Unlocks(host, "SEAL"); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(480, 73)); host.HideMouse(); }),
        ("x15-unlocks-far", host => { Unlocks(host, "WAVE"); host.Window.PreviewUnlockMap(3, 60); }),
        ("x16-unlocks-no-match", host => { Unlocks(host, "WAVE"); host.Window.PreviewUnlockSearch("zzz"); }),
        ("08-income-history", host => Income(host, IncomeDisplayMode.History)),
        ("09-income-projection", host => Income(host, IncomeDisplayMode.Projection)),
        ("10-income-balances", host => Income(host, IncomeDisplayMode.Balances)),
        ("y01-earned-open", host => { Income(host, IncomeDisplayMode.History); host.Window.PreviewExpand("income", "ABYS"); }),
        ("y19-earned-low-row", host => { Income(host, IncomeDisplayMode.History); host.Settle(TimeSpan.FromSeconds(30)); host.Click(new Vector2(800, 1025)); host.HideMouse(); }),
        ("y02-earned-week", host => { Income(host, IncomeDisplayMode.History); host.Window.PreviewIncome(IncomeDisplayMode.History, IncomePeriod.Days7); }),
        ("y03-earned-quarter", host => { Income(host, IncomeDisplayMode.History); host.Window.PreviewIncome(IncomeDisplayMode.History, IncomePeriod.Days90); }),
        ("y04-earned-year", host => { Income(host, IncomeDisplayMode.History); host.Window.PreviewIncome(IncomeDisplayMode.History, IncomePeriod.Days365); }),
        ("y05-earned-all", host => { Income(host, IncomeDisplayMode.History); host.Window.PreviewIncome(IncomeDisplayMode.History, IncomePeriod.Lifetime); }),
        ("y06-earned-search", host => { Income(host, IncomeDisplayMode.History); host.Window.PreviewIncome(IncomeDisplayMode.History, search: "levi"); host.Window.PreviewExpand("income", "LEVI"); }),
        ("y07-earned-pointing", host => { Income(host, IncomeDisplayMode.History); host.Window.PreviewExpand("income", "GULF"); host.Settle(TimeSpan.FromSeconds(30)); host.MoveMouse(new Vector2(900, 400)); }),
        ("y08-earned-row", host => { Income(host, IncomeDisplayMode.History); host.Settle(TimeSpan.FromSeconds(30)); host.MoveMouse(new Vector2(800, 720)); }),
        ("y09-earned-some-unread", host => { Income(host, IncomeDisplayMode.History); host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewUnreadHistory("CORL", "PRLS"); host.Window.PreviewExpand("income", "CORL"); }),
        ("y10-earned-unread", host => { Income(host, IncomeDisplayMode.History); host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewUnreadHistory(); }),
        ("y11-earned-none", host => { Income(host, IncomeDisplayMode.History); host.Window.PreviewIncome(IncomeDisplayMode.History, search: "zalera"); }),
        ("y12-earned-no-match", host => { Income(host, IncomeDisplayMode.History); host.Window.PreviewIncome(IncomeDisplayMode.History, search: "zzz"); }),
        ("y13-forecast-open", host => { Income(host, IncomeDisplayMode.Projection); host.Window.PreviewExpand("income", "REEF"); host.Window.PreviewExpand("income", "LEVI"); }),
        ("y14-forecast-unread", host => { Income(host, IncomeDisplayMode.Projection); host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewUnreadHistory(); }),
        ("y15-forecast-none", host => { Income(host, IncomeDisplayMode.Projection); host.Window.PreviewIncome(IncomeDisplayMode.Projection, search: "zalera"); }),
        ("y16-balances-open", host => { Income(host, IncomeDisplayMode.Balances); host.Window.PreviewExpand("income", "BRNE"); host.Window.PreviewExpand("income", "SEAL"); }),
        ("y17-balances-end", host => { Income(host, IncomeDisplayMode.Balances); host.Settle(TimeSpan.FromSeconds(1)); host.Wheel(new Vector2(900, 800), -40); host.HideMouse(); }),
        ("y18-balances-search", host => { Income(host, IncomeDisplayMode.Balances); host.Window.PreviewIncome(IncomeDisplayMode.Balances, search: "mira"); host.Window.PreviewExpand("income", "TIDE"); }),
        ("11-parts-to-craft", host => host.Window.PreviewParts("ToCraft")),
        ("12-parts-every-change", host => host.Window.PreviewParts("ToCraft", every: true)),
        ("13-parts-stored", host => host.Window.PreviewParts("Stored")),
        ("14-parts-planned", host => host.Window.PreviewParts("Planned")),
        ("z01-craft-open", host => { host.Window.PreviewParts("ToCraft"); host.Window.PreviewExpand("parts", "LEVI", "WAVE"); }),
        ("z02-craft-every-open", host => { host.Window.PreviewParts("ToCraft", every: true); host.Window.PreviewExpand("parts", "WAVE"); }),
        ("z03-craft-part", host => { host.Window.PreviewParts("ToCraft", part: 10); host.Window.PreviewExpand("parts", "BRNE"); }),
        ("z04-craft-pointing", host => { host.Window.PreviewParts("ToCraft"); host.Settle(TimeSpan.FromSeconds(30)); host.MoveMouse(new Vector2(500, 840)); }),
        ("z05-craft-tooltip", host => { host.Window.PreviewParts("ToCraft"); host.Settle(TimeSpan.FromSeconds(30)); host.MoveMouse(new Vector2(1350, 460)); }),
        ("z06-craft-search", host => host.Window.PreviewParts("ToCraft", search: "seal")),
        ("z07-craft-no-match", host => host.Window.PreviewParts("ToCraft", search: "nothing like this")),
        ("z08-stored-open", host => { host.Window.PreviewParts("Stored"); host.Window.PreviewExpand("stored", "SEAL"); }),
        ("z09-stored-part", host => { host.Window.PreviewParts("Stored", part: 10); host.Window.PreviewExpand("stored", "KRKN"); }),
        ("t05-setup-two-builds", host => { Setup(host, "TIDE"); host.Window.PreviewProfile(TwoChanges); host.Window.PreviewSetupBuild("TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Window.PreviewSetupFuelFocus(); }),
        ("z10-planned-two-builds", host => { host.Window.PreviewParts("Planned"); host.Window.PreviewProfile(TwoChanges); host.Window.PreviewExpand("planned", "LEVI"); }),
        ("z10-planned-later-build", host => { host.Window.PreviewParts("Planned"); host.Window.PreviewProfile(LaterChange); host.Window.PreviewExpand("planned", "LEVI"); }),
        ("z10-planned-open", host => { host.Window.PreviewParts("Planned"); host.Window.PreviewExpand("planned", "LEVI", "DRFT"); }),
        ("z11-planned-by-name", host => { host.Window.PreviewParts("Planned", search: "alt"); host.Window.PreviewExpand("planned", "New alt FC"); }),
        ("z12-planned-add", host => { host.Window.PreviewParts("Planned"); host.Window.PreviewUnplan("GULF", "NAUT"); host.Settle(TimeSpan.FromSeconds(30)); host.Click(new Vector2(1490, 132)); host.HideMouse(); }),
        ("z13-planned-hidden", host => { host.Window.PreviewParts("Planned"); host.Window.PreviewHide("ABYS", true); host.Window.PreviewExpand("planned", "ABYS"); }),
        ("z14-planned-empty", host => { host.Window.PreviewParts("Planned"); host.Window.PreviewUnplan(); }),
        ("z15-craft-empty", host => { host.Window.PreviewParts("ToCraft"); host.Window.PreviewUnplan(); }),
        ("z16-craft-left-out", host => { host.Window.PreviewParts("ToCraft"); host.Window.PreviewLeaveOut("LEVI", "NAUT", "ABYS"); }),
        ("15-fc-setup", host => Setup(host, "TIDE")),
        ("16-fc-setup-dirty", host => { Setup(host, "MIST"); host.Window.PreviewSetupEdit(100); }),
        ("t00-setup-pinned", host => { Setup(host, "LEVI"); host.Window.PreviewPinLast(1); }),
        ("17-settings", host => host.Window.PreviewSettings("Forecast")),
        ("18-settings-builds", host => host.Window.PreviewSettings("Builds")),
        ("19-settings-advanced", host => host.Window.PreviewSettings("Advanced")),
        ("a01-forecast-edited", host => host.Window.PreviewSettings("Forecast", draft => { draft.TargetRank = 110; draft.CollectionDelayMinutes = 240; })),
        ("a02-forecast-custom", host => host.Window.PreviewSettings("Forecast", draft => { draft.EtaModel = EtaModel.ExactRouteSearch; draft.ExpMode = ExpMode.Guaranteed; draft.RouteGoal = RouteGoal.UnlockEverythingThenLevel; draft.DurationLimitHours = 42; })),
        ("a03-builds-open", host => host.Window.PreviewSettings("Builds", draft => draft.BuildProfile = [new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 89, "SSUW"), new(90, 999, "WSCC")], open: 3)),
        ("a04-forecast-own", host => { OwnValues(host); host.Window.PreviewSettings("Forecast", draft => { draft.TargetRank = 60; draft.CollectionDelayMinutes = 90; draft.PrioritizeSubSlots = false; draft.UnlockSuccessProbability = .66; }); }),
        ("a05-builds-own", host => { OwnValues(host); host.Window.PreviewSettings("Builds", draft => { draft.EtaModel = EtaModel.ExactRouteSearch; draft.BuildProfile = [new(1, 14, "SSSS"), new(15, 16, "SSUS"), new(17, 19, "SXUW"), new(20, 60, "SSUW"), new(61, 63, "WSUW"), new(64, 999, "WUWC")]; }, open: 2); }),
        ("a06-builds-add", host => { host.Window.PreviewSettings("Builds"); host.Settle(TimeSpan.FromSeconds(5)); host.Click(new Vector2(352, 532)); host.HideMouse(); }),
        ("a07-advanced-edited", host => host.Window.PreviewSettings("Advanced", draft => { draft.SubmarineTrackerDatabasePathOverride = @"D:\Backup\submarine-sqlite.db"; draft.SimulationMode = SimulationMode.OptimisticPerSub; draft.CalculationTimeLimitSeconds = 0; draft.TimeoutResultBehavior = TimeoutResultBehavior.ShowPartial; draft.ShowRouteDiagnostics = false; })),
        ("a08-advanced-standard", host => host.Window.PreviewSettings("Advanced", draft => draft.SubmarineTrackerDatabasePathOverride = null)),
        ("a09-forecast-pointing", host => { host.Window.PreviewSettings("Forecast"); host.Settle(TimeSpan.FromSeconds(5)); host.MoveMouse(new Vector2(1205, 295)); }),
        ("a10-save-bar-pointing", host => { host.Window.PreviewSettings("Forecast", draft => { draft.TargetRank = 100; draft.CollectionDelayMinutes = 240; draft.ShowRouteDiagnostics = false; draft.CalculationTimeLimitSeconds = 60; draft.UnlockSuccessProbability = .4; draft.BuildProfile = [new(1, 999, "SSSS")]; }); host.Settle(TimeSpan.FromSeconds(5)); host.MoveMouse(new Vector2(500, 1008)); }),
        ("a11-forecast-limit", host => host.Window.PreviewSettings("Forecast", draft => draft.DurationLimitHours = draft.PracticalMaxVoyageHours = 24)),
        ("a13-forecast-limit-tooltip", host =>
        {
            host.Window.PreviewSettings("Forecast", draft => draft.DurationLimitHours = draft.PracticalMaxVoyageHours = 24);
            host.Settle(TimeSpan.FromSeconds(1));
            host.MoveMouse(new Vector2(700, 620));
        }),
        ("a12-forecast-limit-kept", host => host.Window.PreviewSettings("Forecast", draft => { draft.DurationLimitHours = draft.PracticalMaxVoyageHours = 24; draft.AllowLongerUnlockVoyages = false; })),
        ("s02-low-fuel", host => { Fleet(host); host.Window.PreviewFilter("LowFuel"); host.Window.PreviewExpand("fleet", "ABYS"); host.Window.PreviewExpand("fleet", "MIST"); }),
        ("s03-recount-setup", host => { Fleet(host); host.Window.PreviewSearch("a"); foreach (var tag in new[] { "NAUT", "ANCR", "BRNE", "REEF" }) host.Window.PreviewExpand("fleet", tag); }),
        ("s04-no-match", host => { Fleet(host); host.Window.PreviewSearch("zzz"); }),
        ("s05-tracker-off", host => { Fleet(host); host.TrackerEnabled = false; }),
        ("s06-paused", host => { Fleet(host); host.Window.PreviewError("Refresh cancelled. Compatible results were kept."); }),
        ("s07-leveling-open", host => { Fleet(host); host.Window.PreviewSearch("zalera"); host.Window.PreviewExpand("fleet", "SEAL"); }),
        ("s08-slot-tooltip", host => { Fleet(host); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(650, 740)); }),
        ("s09-fuel-tooltip", host => { Fleet(host); host.Window.PreviewExpand("fleet", "TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(700, 578)); }),
        ("s10-gil-tooltip", host => { Fleet(host); host.MoveMouse(new Vector2(210, 264)); }),
        ("s11-back-link", host => { Fleet(host); host.Window.PreviewExpand("fleet", "TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(1391, 367)); host.HideMouse(); }),
        ("s12-gil-click", host => { Fleet(host); host.Click(new Vector2(210, 264)); host.HideMouse(); }),
        ("v01-timeline-chosen", host => { Timeline(host); host.Window.PreviewTimelineHour(8.5f); }),
        ("v02-timeline-pointing", host => { Timeline(host); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(1000, 640)); }),
        ("v04-timeline-marker", host => { Timeline(host); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(606, 379)); }),
        ("v05-timeline-ready", host => { Timeline(host); host.Window.PreviewTimelineHour(20); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(519, 331)); }),
        ("v06-timeline-search", host => { Timeline(host); host.Window.PreviewSearch("a"); host.Window.PreviewTimelineHour(6.2f); }),
        ("v07-timeline-keyboard", host => { Timeline(host); host.Window.PreviewTimelineHour(6.2f); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(446, 125)); host.HideMouse(); host.Keys(ImGuiKey.DownArrow, ImGuiKey.DownArrow, ImGuiKey.DownArrow, ImGuiKey.Space); }),
        ("v08-timeline-tracker-off", host => { Timeline(host); host.TrackerEnabled = false; }),
        ("v03-timeline-open", host => { Timeline(host); host.Window.PreviewTimelineHour(13); host.Window.PreviewExpand("timeline", "TIDE"); }),
        ("w01-leveling-open", host => { Leveling(host); host.Window.PreviewExpand("leveling", "SEAL"); }),
        ("w02-leveling-mixed", host => { Leveling(host); host.Window.PreviewExpand("leveling", "MIST"); }),
        ("w03-leveling-voyages", host => { Leveling(host); host.Window.PreviewVoyages("FOAM", "Submersible-1"); host.Settle(TimeSpan.FromSeconds(1)); host.Wheel(new Vector2(900, 800), -30); host.HideMouse(); }),
        ("w04-leveling-all-voyages", host => { Leveling(host); host.Window.PreviewVoyages("WAVE", "Submersible-1", true); host.Settle(TimeSpan.FromSeconds(1)); host.Wheel(new Vector2(900, 800), -60); host.HideMouse(); }),
        ("w05-leveling-own", host =>
        {
            Leveling(host);
            host.Window.PreviewOwnLeveling("FOAM", 60, FcStrategyPreset.ImmediateExpOnly);
            host.Window.PreviewOwnLeveling("REEF", 110, null);
            host.Window.PreviewAssign("REEF", 0, SubmarineAssignment.Leveling);
            host.Window.PreviewAssign("PRLS", 0, SubmarineAssignment.Leveling);
            foreach (var tag in new[] { "FOAM", "REEF" }) host.Window.PreviewExpand("leveling", tag);
        }),
        ("w06-leveling-progress", host =>
        {
            Leveling(host);
            host.Settle(TimeSpan.FromSeconds(30));
            host.Window.PreviewProgress("SEAL", FcCalculationStatus.Calculating, "Calculating.", true);
            host.Window.PreviewProgress("MIST", FcCalculationStatus.Queued, "Waiting for its turn.", false);
            host.Window.PreviewProgress("DRFT", FcCalculationStatus.TimedOut, "Timed out after 20 seconds. 3 of 64 simulations reached the target within limits.", true);
            host.Window.PreviewProgress("WAVE", FcCalculationStatus.Failed, "Forecast failed: the route table is missing.", false);
            foreach (var tag in new[] { "MIST", "DRFT" }) host.Window.PreviewExpand("leveling", tag);
        }),
        ("w07-leveling-none", host => { Leveling(host); host.Window.PreviewAssignAll(SubmarineAssignment.Farming); }),
        ("w08-leveling-no-match", host => { Leveling(host); host.Window.PreviewLevelingSearch("tide"); }),
        ("w09-leveling-tracker-off", host => { Leveling(host); host.TrackerEnabled = false; }),
        ("w10-leveling-voyage-tooltip", host => { Leveling(host); host.Window.PreviewVoyages("SEAL", "Submersible-1"); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(900, 790)); }),
        ("w11-leveling-dots-tooltip", host => { Leveling(host); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(1033, 198)); }),
        ("w12-leveling-date-tooltip", host => { Leveling(host); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(1270, 355)); }),
        ("w13-leveling-all-top", host => { Leveling(host); host.Window.PreviewLevelingSearch("wave"); host.Window.PreviewVoyages("WAVE", "Submersible-1", true); }),
        ("w14-leveling-to-build", host => { Leveling(host); foreach (var tag in new[] { "FOAM", "DRFT" }) host.Window.PreviewExpand("leveling", tag); }),
        ("w15-leveling-to-build-tooltip", host => { Leveling(host); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(543, 354)); }),
        ("w16-leveling-fewer-planned", host => { Leveling(host); host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewFleetSize("FOAM", 0); host.Window.PreviewExpand("leveling", "FOAM"); }),
        ("w17-leveling-no-slot", host => { Leveling(host); host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewNoSlot("DRFT", 2); host.Window.PreviewExpand("leveling", "DRFT"); }),
        ("r01-usual-settings", host => { Slower(host); host.Window.PreviewSettings("Forecast"); }),
        ("r02-usual-tooltip", host => { Slower(host); host.Window.PreviewSettings("Forecast"); host.Settle(TimeSpan.FromSeconds(5)); host.MoveMouse(new Vector2(560, 672)); }),
        ("r03-usual-used", host => { Slower(host); host.Window.PreviewSettings("Forecast"); host.Settle(TimeSpan.FromSeconds(5)); host.Click(new Vector2(845, 676)); host.HideMouse(); }),
        ("r04-usual-matches", host => { OwnValues(host); host.Window.PreviewSettings("Forecast", draft => draft.CollectionDelayMinutes = 150); }),
        ("r05-usual-leveling", host => { Slower(host); Leveling(host); }),
        ("r06-usual-income", host => { Slower(host); Income(host, IncomeDisplayMode.Projection); }),
        ("r07-usual-setup", host => { Setup(host, "TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(1386, 207)); host.HideMouse(); }),
        ("r08-usual-setup-own", host => { Setup(host, "TIDE"); host.Window.PreviewSetupOwnValues(); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(1386, 207)); host.HideMouse(); }),
        ("r09-usual-split", host => { host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewSlower(2, 14); host.Window.PreviewSettings("Forecast"); }),
        ("r10-usual-range", host => { host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewSlower(1, 2, "LEVI"); host.Window.PreviewSettings("Forecast"); host.Settle(TimeSpan.FromSeconds(5)); host.MoveMouse(new Vector2(1115, 712)); }),
        ("r11-usual-hint-clicked", host => { Slower(host); Leveling(host); host.Window.PreviewSettings("Forecast", draft => { draft.EtaModel = EtaModel.ExactRouteSearch; draft.DurationLimitHours = draft.PracticalMaxVoyageHours = 24; }); Leveling(host); host.Settle(TimeSpan.FromSeconds(5)); host.Click(new Vector2(350, 121)); host.HideMouse(); }),
        ("r12-usual-setup-same", host => { Setup(host, "TIDE"); host.Window.PreviewSetupOwnValues(); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(1386, 313)); host.HideMouse(); }),
        ("f01-first-steps", host => { Fleet(host); Newcomer(host); NoFleets(host); host.Window.PreviewSeenOnly(); }),
        ("f02-first-steps-playing", host => { Newcomer(host, stay: true); Fleet(host); NoFleets(host); host.Window.PreviewSeenOnly("PEAK", "WAVE"); }),
        ("f03-first-steps-several", host => { Leveling(host); NoFleets(host); }),
        ("f04-fleet-tracker-off", host => { Fleet(host); NoFleets(host, neverRead: true); host.TrackerEnabled = false; }),
        ("f04b-first-steps-turn-on", host => { host.Window.PreviewPage("Unlocks"); NoFleets(host, neverRead: true); host.TrackerEnabled = false; host.Window.PreviewSeenOnly("SEAL"); }),
        ("f05-first-steps-no-tracker", host => { host.Window.PreviewPage("FcSetup"); NoFleets(host, neverRead: true); host.TrackerInstalled = false; host.Window.PreviewSeenOnly("SEAL"); }),
        ("f06-first-steps-balances", host => { Income(host, IncomeDisplayMode.Balances); NoFleets(host); host.TrackerEnabled = false; }),
        ("f06b-balances-tracker-off", host => { Income(host, IncomeDisplayMode.Balances); NoFleets(host, neverRead: true); host.TrackerEnabled = false; }),
        ("f07-character-tooltip", host => { Fleet(host); host.Window.PreviewSearch("malboro"); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(1130, 266)); }),
        ("f08-no-match", host => { Fleet(host); host.Window.PreviewSearch("peak"); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(495, 246)); host.HideMouse(); }),
        ("f09-missing-fleet", host => { Fleet(host); Newcomer(host); host.Window.PreviewHide("ABYS", true); host.Settle(TimeSpan.FromSeconds(1)); host.Wheel(new Vector2(900, 800), -40); host.Click(new Vector2(387, 1010)); host.HideMouse(); }),
        ("f10-missing-setup", host => { Setup(host, "TIDE"); Newcomer(host, stay: true); host.Settle(TimeSpan.FromSeconds(1)); host.Wheel(new Vector2(420, 700), -40); host.Click(new Vector2(387, 1005)); host.HideMouse(); }),
        ("t01-setup-route-missing", host => Setup(host, "BRNE")),
        ("t02-setup-no-character", host => Setup(host, "ANCR")),
        ("t03-setup-recount", host => { Setup(host, "NAUT"); host.Window.PreviewSetupFuelFocus(); }),
        ("t04-setup-bad-pin", host => { Setup(host, "MIST"); host.Window.PreviewPin(0, 3, 4, 5); }),
        ("t05-setup-manual", host => { Setup(host, "TIDE"); host.Window.PreviewSetupFuel(FuelStockMode.Manual); host.Window.PreviewSetupFuelFocus(); }),
        ("t05-setup-manual-used", host => { Setup(host, "TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Window.PreviewSavedCount(400, 6.5); host.Window.PreviewSetupFuelFocus(); }),
        ("t05-setup-manual-used-up", host => { Setup(host, "TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Window.PreviewSavedCount(60, 6.5); host.Window.PreviewSetupFuelFocus(); }),
        ("t05-setup-manual-saved", host => { Setup(host, "TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Window.PreviewSavedCount(400, 6.5); host.Window.PreviewCountAgain(); host.Window.PreviewSetupFuelFocus(); }),
        ("t05-setup-later-build", host => { Setup(host, "TIDE"); host.Window.PreviewProfile(LaterChange); host.Window.PreviewSetupBuild("TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Wheel(new Vector2(900, 700), -30); }),
        ("t05-setup-mixed-fuel", host => { Setup(host, "MIST"); host.Window.PreviewSetupFuelFocus(); }),
        ("t06-setup-carrier", host => { Setup(host, "TIDE"); host.Window.PreviewSetupFuel(FuelStockMode.Character); host.Window.PreviewSetupFuelFocus(); }),
        ("t07-setup-hidden", host => { Setup(host, "SEAL"); host.Window.PreviewHide("SEAL", true); }),
        ("t08-setup-unfinished", host => { Setup(host, "REEF"); host.Window.PreviewSetupList("", true); }),
        ("t09-setup-build", host => { Setup(host, "FOAM"); host.Window.PreviewSetupBuild("FOAM"); host.Settle(TimeSpan.FromSeconds(1)); host.Wheel(new Vector2(900, 700), -30); }),
        ("t10-setup-several", host => { Several(host); }),
        ("t11-setup-several-farming", host => { Several(host); host.Window.PreviewAllFarming(); }),
        ("t12-setup-several-list", host => { Several(host); host.Window.PreviewSetupFuel(FuelStockMode.Character); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(900, 508)); host.HideMouse(); }),
        ("t13-setup-own-values", host => { Setup(host, "TIDE"); host.Window.PreviewSetupOwnValues(); }),
        ("s12-keyboard", host => { Fleet(host); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(700, 960)); host.Keys(ImGuiKey.DownArrow, ImGuiKey.DownArrow, ImGuiKey.DownArrow); }),
        ("t14-setup-from-fleet", host => { Fleet(host); host.Window.PreviewReturnTo("Operations"); Setup(host, "NAUT"); host.Window.PreviewSetupFuelFocus(); }),
        ("t15-setup-tracker-off", host => { Setup(host, "TIDE"); host.TrackerEnabled = false; }),
        ("t16-setup-keyboard", host => { Setup(host, "TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Keys(); host.Click(new Vector2(428, 713)); host.HideMouse(); host.Keys(ImGuiKey.DownArrow, ImGuiKey.DownArrow, ImGuiKey.Space, ImGuiKey.UpArrow); }),
        ("t17-setup-keyboard-editor", host => { Setup(host, "TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Keys(); host.Click(new Vector2(428, 713)); host.HideMouse(); host.Keys(ImGuiKey.RightArrow, ImGuiKey.RightArrow, ImGuiKey.RightArrow); }),
        ("s12-all-hidden", host => { Fleet(host); host.Window.PreviewHideAll(true); host.Settle(TimeSpan.FromSeconds(2)); }),
        ("v09-timeline-paused", host => { Timeline(host); host.Window.PreviewAssign("BRNE", 3, SubmarineAssignment.Paused); host.Settle(TimeSpan.FromSeconds(1)); host.MoveMouse(new Vector2(1480, 619)); }),
        // Last: an open popup would stay in front of the scenes after it.
        ("s13-options", host => { Fleet(host); Farming(host); host.Click(new Vector2(host.Width - 33, 73)); host.HideMouse(); }),
        ("s14-options-clicked", host => { Fleet(host); if (!host.PopupOpen) host.Click(new Vector2(host.Width - 33, 73)); host.Click(new Vector2(1378, 170)); host.Click(new Vector2(1471, 270)); host.Click(new Vector2(900, 1040)); host.HideMouse(); }),
        ("s15-clear-role", host => { Fleet(host); host.Data.Configuration.OperationsView = OperationsView.Leveling; host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(1150, 73)); host.HideMouse(); }),
        ("s16-chip-clicked", host => { Fleet(host); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(690, 125)); host.HideMouse(); }),
        ("s17-back-clicked", host => { Fleet(host); host.Window.PreviewExpand("fleet", "TIDE"); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(1391, 367)); host.Click(new Vector2(440, 73)); host.HideMouse(); }),
        ("s18-star-clicked", host => { Fleet(host); host.Settle(TimeSpan.FromSeconds(1)); host.Click(new Vector2(304, 457)); host.HideMouse(); host.Settle(TimeSpan.FromSeconds(1)); }),
        ("u01-route-picker", host => { Setup(host, "TIDE"); host.Window.PreviewRoutePicker(0); }),
    ];

    private static void Fleet(PreviewHost host) => host.Window.PreviewPage("Operations");
    private static void NoFleets(PreviewHost host, bool neverRead = false) { host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewNoFleets(neverRead); }

    /// <summary>Logs in a character of an FC that the tracker has not seen. The planner remembers it after that.</summary>
    private static void Newcomer(PreviewHost host, bool stay = false)
    {
        host.Play(DemoData.Newcomer);
        if (!stay) host.Play(null);
        host.Frame();
    }
    private static void Timeline(PreviewHost host) { Fleet(host); host.Window.PreviewOperations("Timeline"); }
    private static void Unlocks(PreviewHost host, string tag)
    {
        host.Window.PreviewPage("Unlocks");
        host.Window.PreviewUnlockFc(tag);
    }

    /// <summary>An FC that went straight for the far maps and left side branches behind.</summary>
    private static void Gaps(PreviewHost host)
    {
        Unlocks(host, "SEAL");
        host.Settle(TimeSpan.FromSeconds(30));
        host.Window.PreviewUnlockGaps("SEAL", 6, 13, 16, 18, 22, 24, 29, 35, 60);
        host.Window.PreviewUnlockFc("SEAL");
    }

    private static void Leveling(PreviewHost host) => host.Window.PreviewPage("Leveling");
    private static void Income(PreviewHost host, IncomeDisplayMode mode) { host.Window.PreviewPage("Income"); host.Window.PreviewIncome(mode); }
    // A second character in one leveling FC. Later scenes keep it, and its FC has nothing to forecast.
    private static void Several(PreviewHost host)
    {
        Setup(host, "FOAM");
        var seen = host.Data.Fuel.First(item => item.CharacterName == "Piers Halloway");
        if (host.Data.Fuel.All(item => item.CharacterName != "Nell Farrow"))
            host.Data.Fuel.Add(seen with { CharacterId = 999, CharacterName = "Nell Farrow", CeruleumTanks = 1_260, ObservedAtUtc = seen.ObservedAtUtc.AddDays(-3) });
    }

    private static void OwnValues(PreviewHost host)
    {
        host.Window.PreviewOwn("MIST", target: 100);
        host.Window.PreviewOwn("SEAL", strategy: FcStrategyPreset.ImmediateExpOnly, role: SubmarineAssignment.Farming);
        host.Window.PreviewOwn("LEVI", target: 131, delay: 480, build: "WCWY");
        host.Window.PreviewOwn("TIDE", delay: 60, build: "S+S+S+C+");
    }

    private static void Slower(PreviewHost host) { host.Settle(TimeSpan.FromSeconds(30)); host.Window.PreviewSlower(3); }
    private static void Setup(PreviewHost host, string tag) { host.Window.PreviewPage("FcSetup"); host.Window.PreviewSetupFc(tag); }
    private static void Farming(PreviewHost host) => host.Data.Configuration.OperationsView = OperationsView.Farming;

    private static void Open(PreviewHost host, Action<PreviewHost> setup)
    {
        if (host.PopupOpen) host.Keys(ImGuiKey.Escape);
        host.Window.PreviewReset();
        host.TrackerEnabled = host.TrackerInstalled = true;
        host.Play(null);
        host.Data.Configuration.OperationsView = OperationsView.AllFleets;
        host.Window.PreviewHideAll(false);
        host.Data.Configuration.OperationsReturnWindowHours = 4;
        host.HideMouse();
        setup(host);
        host.Settle(TimeSpan.FromSeconds(30));
    }

    /// <summary>"--only 07,leveling" keeps the scenes whose name contains one of these. An empty value keeps all.</summary>
    private static IEnumerable<(string Name, Action<PreviewHost> Setup)> Chosen(string only)
    {
        var parts = only.Split(',');
        return All.Where(scene => parts.Any(part => scene.Name.Contains(part, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The same two numbers as the Development build's "Dev draw" log line, without the game.</summary>
    internal static void Measure(PreviewHost host, string only)
    {
        const int frames = 400;
        Console.WriteLine($"{"scene",-28}{"median ms",10}{"p95 ms",10}{"p95 KB",10}");
        foreach (var (name, setup) in Chosen(only))
        {
            Open(host, setup);
            var time = new double[frames];
            var bytes = new long[frames];
            for (var frame = 0; frame < frames; frame++)
            {
                var allocated = GC.GetAllocatedBytesForCurrentThread();
                var start = System.Diagnostics.Stopwatch.GetTimestamp();
                host.Frame();
                time[frame] = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                bytes[frame] = GC.GetAllocatedBytesForCurrentThread() - allocated;
            }
            Array.Sort(time);
            Array.Sort(bytes);
            Console.WriteLine($"{name,-28}{time[frames / 2],10:F3}{time[frames * 95 / 100],10:F3}{bytes[frames * 95 / 100] / 1024.0,10:F1}");
        }
    }

    // The README shows Fleet across the page and the next six at half its width, so those use a smaller window.
    private static readonly (string File, string Scene, Vector2 Size)[] Pictures =
    [
        ("fleet", "01-fleet", new(1040, 700)),
        ("timeline", "v01-timeline-chosen", new(800, 600)),
        ("leveling", "w01-leveling-open", new(800, 600)),
        ("unlocks", "x06-unlocks-gaps", new(800, 600)),
        ("income", "08-income-history", new(800, 600)),
        ("parts", "11-parts-to-craft", new(800, 600)),
        ("fuel-to-buy", "05-fuel-to-buy", new(800, 600)),
        ("fc-setup", "15-fc-setup", new(1040, 700)),
        ("settings", "a01-forecast-edited", new(1040, 700)),
    ];

    /// <summary>Recreates the pictures shown in the README and the user guide.</summary>
    internal static void SavePictures(PreviewHost host, string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var (file, scene, size) in Pictures)
        {
            host.Resize(size);
            Open(host, All.Single(item => item.Name == scene).Setup);
            host.Save(Path.Combine(directory, file + ".png"));
            Console.WriteLine(file);
        }
    }

    internal static void Save(PreviewHost host, string directory, string only)
    {
        Directory.CreateDirectory(directory);
        foreach (var (name, setup) in Chosen(only))
        {
            Open(host, setup);
            var path = Path.Combine(directory, name + ".png");
            host.Save(path);
            Console.WriteLine(path);
        }
    }
}
