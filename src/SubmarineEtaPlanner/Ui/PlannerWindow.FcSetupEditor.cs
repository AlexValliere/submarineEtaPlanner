using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private const float SetupFieldX = 124f;

    private int SetupTargetRank => this.setupUseGlobalTarget
        ? this.configuration.Settings.TargetRank
        : Math.Clamp(this.setupTargetRank, 1, this.catalog.MaximumRank);

    private void DrawSetupEditor(FcState selected)
    {
        if (this.resetSetupScroll) ImGui.SetScrollY(0);
        this.resetSetupScroll = false;
        var target = SetupTargetRank;
        var preferences = CreateSetupFuelPreferences(selected);
        var stock = ResolveFuelStock(selected, preferences);
        var fuel = GetDraftFuelPresentation(selected, target, preferences, stock, this.fleetNow);
        var characters = FuelStockPresentation.CandidatesForFreeCompany(selected.GameFreeCompanyId, this.getFuelObservations());

        DrawSetupSteps(selected, FcSetupStep.Create(fuel, characters.Count), characters);
        DrawSetupSubmarines(selected, fuel, target);
        DrawSetupFuel(selected, fuel, characters);
        DrawSetupLeveling();
        DrawSetupParts(selected.FcIdKey);
        ImGui.Dummy(new Vector2(0, 12f * Kit.S));
        DrawRoutePicker();
        this.fuelRemovalPopup.DrawModal();
    }

    /// <summary>The sidebar and list only count unfinished FCs. This says what is missing, and each line leads there.</summary>
    private void DrawSetupSteps(FcState selected, IReadOnlyList<FcSetupStep> steps, IReadOnlyList<CharacterFuelObservation> characters)
    {
        if (steps.Count == 0) return;
        var s = Kit.S;
        foreach (var step in steps)
        {
            var origin = ImGui.GetCursorScreenPos();
            var x = origin.X + 16f * s;
            Kit.Draw.AddCircleFilled(new Vector2(origin.X + 5f * s, origin.Y + 2f * s + Kit.Line / 2), 3.5f * s, Kit.U(PlannerTheme.Amber));
            var submarine = selected.Submarines.FirstOrDefault(item => item.SubmarineId == step.SubmarineId);
            var width = ImGui.GetContentRegionAvail().X - 22f * s;
            // A link stays on one line, so a long step wraps as plain text instead of being cut off.
            if (step.Kind == FcSetupStepKind.ReadParts || Kit.W(step.Text) > width)
                Kit.Wrapped(x, origin.Y + 2f * s, width, step.Text, PlannerTheme.Amber);
            else
            {
                ImGui.SetCursorScreenPos(new Vector2(x, origin.Y));
                if (Kit.Link($"setup-step-{step.Kind}-{step.SubmarineId}", step.Text, PlannerTheme.Amber))
                {
                    if (submarine is not null) OpenRoutePicker(submarine);
                    else
                    {
                        SetFuelMode(step.Kind == FcSetupStepKind.CountTanks ? FuelStockMode.Manual : FuelStockMode.Character, characters);
                        this.focusSetupFuel = true;
                    }
                }
            }
        }
        ImGui.Dummy(new Vector2(0, 2f * s));
    }

    private static void SetupSection(string title, string? note = null)
    {
        var s = Kit.S;
        var at = ImGui.GetCursorScreenPos();
        var right = at.X + ImGui.GetContentRegionAvail().X - 6f * s;
        var x = Kit.Text(at.X, at.Y, title, PlannerTheme.Text);
        if (note is not null && x + 10f * s + Kit.W(note) < right) x = Kit.Text(x + 10f * s, at.Y, note, Kit.Faint);
        if (x + 12f * s < right) Kit.Rule(x + 12f * s, right, at.Y + Kit.Line / 2 + s, .8f);
        ImGui.Dummy(new Vector2(1, Kit.Line + 2f * s));
    }

    /// <summary>Writes the label and leaves the cursor where the control goes.</summary>
    private static void SetupField(string label, string? help = null, float column = SetupFieldX)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(PlannerTheme.Muted, label);
        if (help is not null)
        {
            ImGui.SameLine(0, 4f * Kit.S);
            Kit.Help(label, help);
        }
        ImGui.SameLine();
        ImGui.SetCursorPosX(column * Kit.S);
    }

    private static void SetupNote(string text, Vector4 color, float column = SetupFieldX)
    {
        ImGui.SetCursorPosX(column * Kit.S);
        PlannerUi.WrappedText(text, color);
    }

    /// <summary>Puts the next control after a note, or below it when the window is too narrow.</summary>
    private static void AfterSetupNote(float width, float column = SetupFieldX)
    {
        var s = Kit.S;
        if (ImGui.GetItemRectMax().X + 10f * s + width < ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X) ImGui.SameLine(0, 10f * s);
        else ImGui.SetCursorPosX(column * s);
    }

    private static bool SetupNoteLink(string id, string text, Vector4 color)
    {
        AfterSetupNote(Kit.W(text));
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() - 2f * Kit.S);
        return Kit.Link(id, text, color);
    }

    private void DrawSetupSubmarines(FcState selected, FleetFuelPresentation fuel, int target)
    {
        var s = Kit.S;
        SetupSection("Submarines");
        if (selected.Submarines.Count == 0)
        {
            PlannerUi.WrappedText("No submarines are recorded for this FC.", PlannerTheme.Muted);
            return;
        }

        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - 6f * s;
        var rank = origin.X + SetupFieldX * s;
        var role = rank + 46f * s;
        var delay = right - 96f * s;
        var route = role + 168f * s;
        // Too narrow for five columns: the route moves under the role instead of being cut off.
        var stacked = delay - route < 170f * s;
        if (stacked) route = role;
        Heading(rank, "Rank");
        Heading(role, stacked ? "Role and farming route" : "Role", "Automatic levels a submarine to the target rank, then farms with it. " +
            "The other roles stay until you change them. Paused submarines are left out of every forecast." + (stacked ? $"\n\n{RouteHelp}" : ""));
        if (!stacked) Heading(route, "Farming route", RouteHelp);
        Heading(delay, "Resend after", "How long a returned farmer usually waits for you. Only fuel and projected income use it. Leveling always uses the global delay.");

        var y = origin.Y + Kit.Line + 6f * s;
        foreach (var submarine in selected.Submarines.OrderBy(submarine => submarine.SubmarineId))
            y = DrawSetupSubmarine(submarine, fuel, target, y);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y));
        ImGui.Dummy(new Vector2(1, 6f * s));

        void Heading(float x, string text, string? help = null)
        {
            var end = Kit.Text(x, origin.Y, text, Kit.Faint);
            if (help is null) return;
            ImGui.SetCursorScreenPos(new Vector2(end + 4f * s, origin.Y - ImGui.GetStyle().FramePadding.Y));
            Kit.Help(text, help);
        }

        float DrawSetupSubmarine(SubmarineState submarine, FleetFuelPresentation fleetFuel, int targetRank, float top)
        {
            var id = submarine.SubmarineId;
            var draft = this.setupSubmarineDrafts.GetValueOrDefault(id, SubmarineSetupDraft.Automatic);
            var effective = SubmarineRoleResolver.Resolve(draft.Assignment, submarine.Rank, targetRank);
            var line = 36f * s;
            var frame = top + (line - ImGui.GetFrameHeight()) / 2;
            var text = top + (line - Kit.Line) / 2;
            Kit.Rule(origin.X, right, top, .5f);
            Kit.Text(origin.X, text, Kit.Fit(submarine.Name, rank - origin.X - 8f * s), PlannerTheme.Text);
            Kit.Text(rank, text, submarine.Rank.ToString(), PlannerTheme.Muted);

            ImGui.SetCursorScreenPos(new Vector2(role, frame));
            ImGui.SetNextItemWidth(156f * s);
            if (ImGui.BeginCombo($"##setup-role-{id}", RoleLabel(draft.Assignment, effective)))
            {
                foreach (var option in Enum.GetValues<SubmarineAssignment>())
                    if (ImGui.Selectable(RoleLabel(option, SubmarineRoleResolver.Resolve(option, submarine.Rank, targetRank)), option == draft.Assignment))
                        EditSubmarine(id, draft with { Assignment = option });
                ImGui.EndCombo();
            }

            if (effective != EffectiveSubmarineRole.Farming)
            {
                var x = role + 168f * s;
                var plan = effective == EffectiveSubmarineRole.Paused ? "Stays in port" : "Route chosen for you";
                var until = $"{plan} until rank {targetRank}";
                if (effective == EffectiveSubmarineRole.Leveling && draft.Assignment == SubmarineAssignment.Auto && x + Kit.W(until) <= right) plan = until;
                Kit.Text(x, text, Kit.Fit(plan, right - x), Kit.Faint);
                return top + line;
            }
            if (stacked)
            {
                frame += 28f * s;
                text += 28f * s;
                line += 28f * s;
            }
            var bottom = Math.Max(top + line, DrawRouteCell(submarine, draft, fleetFuel.Routes.FirstOrDefault(plan => plan.SubmarineId == id), frame, text));
            DrawDelayCell(id, draft, text);
            return bottom;
        }

        float DrawRouteCell(SubmarineState submarine, SubmarineSetupDraft draft, FarmingRoutePlan? plan, float frame, float text)
        {
            var id = submarine.SubmarineId;
            var used = plan?.Route ?? [];
            var usable = plan?.IsUsable == true;
            var pinned = draft.PinnedFarmingRoute is { Count: > 0 };
            var min = new Vector2(route - 8f * s, frame);
            var max = new Vector2(delay - 12f * s, frame + ImGui.GetFrameHeight());
            if (Kit.Hit($"##setup-route-{id}", min, max - min)) OpenRoutePicker(submarine);
            var hovered = ImGui.IsItemHovered();
            if (hovered) Kit.Fill(min, max, PlannerTheme.Input, 5);
            Kit.Focus(min, max);
            PlannerUi.Tooltip(used.Count == 0
                ? submarine.CurrentVoyageKnown ? "Click to choose a route" : "Submarine Tracker could not tell which route it last sailed. Click to choose one."
                : $"{FormatRoute(used)}\n{(pinned ? "Pinned: used for every next send." : "The last route you sent. It changes when you send another one.")} Click to change it.");
            var pen = max.X - 14f * s;
            Kit.Icon(new Vector2(pen, frame + ImGui.GetFrameHeight() / 2), FontAwesomeIcon.Pen, hovered ? PlannerTheme.Text : Kit.Faint, .8f);
            var room = pen - (pinned ? 30f : 14f) * s - route;
            var x = Kit.Text(route, text, Kit.Fit(used.Count > 0 ? FormatCompactRoute(used) : "Choose a route", room),
                usable ? PlannerTheme.Text : PlannerTheme.Amber);
            if (pinned) Kit.Icon(new Vector2(x + 12f * s, text + Kit.Line / 2), FontAwesomeIcon.Thumbtack, usable ? PlannerTheme.Muted : PlannerTheme.Amber, .72f);
            if (usable || used.Count == 0 || plan is null) return 0;
            return Kit.Wrapped(route, max.Y + 2f * s, right - route, string.Join(" ", plan.Warnings), PlannerTheme.Amber) + 8f * s;
        }

        void DrawDelayCell(long id, SubmarineSetupDraft draft, float text)
        {
            var global = this.configuration.Settings.CollectionDelayMinutes;
            var popup = $"setup-delay-{id}";
            ImGui.SetCursorScreenPos(new Vector2(delay, text - 2f * s));
            if (Kit.Link($"setup-delay-open-{id}", SettingsText.Delay(draft.CollectionDelayMinutes ?? global), draft.CollectionDelayMinutes is null ? null : PlannerTheme.Text))
                ImGui.OpenPopup(popup);
            PlannerUi.Tooltip(draft.CollectionDelayMinutes is null ? "The global delay. Click to set one for this submarine." : "Set for this submarine only. Click to change it.");
            if (!ImGui.BeginPopup(popup)) return;
            ImGui.TextColored(PlannerTheme.Muted, "Resend this submarine");
            var own = draft.CollectionDelayMinutes is not null;
            var picked = Kit.Segments(popup, own ? 1 : 0, $"Global, {SettingsText.Delay(global)}", "Own delay") == 1;
            if (picked != own) EditSubmarine(id, draft = draft with { CollectionDelayMinutes = picked ? global : null });
            if (draft.CollectionDelayMinutes is { } minutes)
            {
                ImGui.SetNextItemWidth(120f * s);
                if (ImGui.InputInt($"minutes after it is back##{popup}", ref minutes))
                    EditSubmarine(id, draft with { CollectionDelayMinutes = Math.Max(0, minutes) });
            }
            if (GetUsualResend(selected.FcIdKey, id, draft.Assignment == SubmarineAssignment.Farming ? 1 : target) is { } usual)
            {
                var time = SettingsText.Delay(usual.Habit.Minutes);
                ImGui.TextColored(PlannerTheme.Muted, usual.Habit.Minutes == 0
                    ? $"{(usual.Own ? "It is" : "This FC's submarines are")} usually sent again at once."
                    : $"{(usual.Own ? "It usually waits" : "This FC's submarines usually wait")} {time}.");
                PlannerUi.Tooltip(usual.Habit.Evidence);
                if (!usual.Habit.Matches(draft.CollectionDelayMinutes ?? global))
                {
                    ImGui.SameLine(0, 10f * s);
                    ImGui.SetCursorPosY(ImGui.GetCursorPosY() - 2f * s);
                    if (Kit.Link($"setup-delay-usual-{id}", SettingsText.Use(usual.Habit.Minutes), PlannerTheme.Teal)) EditSubmarine(id, draft with { CollectionDelayMinutes = usual.Habit.Minutes });
                }
            }
            ImGui.EndPopup();
        }
    }

    private const string RouteHelp = "Where a farmer goes next. It repeats the last route you sent, unless you pin one. Pinned routes show a pin.";

    private void EditSubmarine(long id, SubmarineSetupDraft draft)
    {
        this.setupSubmarineDrafts[id] = draft;
        SetupEdited();
    }

    private static string RoleLabel(SubmarineAssignment assignment, EffectiveSubmarineRole effective)
        => assignment == SubmarineAssignment.Auto ? $"Automatic, {effective.ToString().ToLowerInvariant()}" : assignment.ToString();

    private void DrawSetupFuel(FcState selected, FleetFuelPresentation fuel, IReadOnlyList<CharacterFuelObservation> characters)
    {
        var s = Kit.S;
        if (this.focusSetupFuel)
        {
            ImGui.SetScrollHereY(0f);
            this.focusSetupFuel = false;
        }
        SetupSection("Fuel");
        DrawFuelStorageNotice();

        SetupField("Tank count", "Read from the bags of the character you are playing and remembered on this computer. " +
            "Tanks stored anywhere else are not counted: enter the number yourself to include them. Every send after that is taken off it. " +
            "The planner never moves, buys or uses tanks.");
        var mode = (FuelStockMode)Kit.Segments("setup-fuel-source", (int)this.setupFuelStockMode, "Automatic", "One character", "Enter it");
        if (mode != this.setupFuelStockMode) SetFuelMode(mode, characters);
        DrawTankCount(selected, fuel, characters);
        if (fuel.NeedsStockCheck && this.setupFuelStockMode != FuelStockMode.Manual)
        {
            SetupNote("A submarine left after this count.", PlannerTheme.Amber);
            if (SetupNoteLink("setup-recount", "Enter the new count", PlannerTheme.Amber)) SetFuelMode(FuelStockMode.Manual, characters);
        }

        SetupField("Safety stock", "Tanks the forecast never uses. One full send is enough to send every submarine that farms or levels once more.");
        var automatic = Kit.Segments("setup-reserve", this.setupAutomaticReserve ? 0 : 1, "One full send", "Fixed amount") == 0;
        if (automatic != this.setupAutomaticReserve)
        {
            this.setupAutomaticReserve = automatic;
            SetupEdited();
        }
        ImGui.SameLine(0, 12f * s);
        if (this.setupAutomaticReserve)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(PlannerTheme.Muted, fuel.Forecast.TanksPerFullResend is { } full && fuel.HasFarming ? $"{full:N0} tanks" : "");
        }
        else
        {
            var reserve = this.setupFixedReserve;
            ImGui.SetNextItemWidth(Math.Min(130f * s, ImGui.GetContentRegionAvail().X - Kit.W("tanks") - 16f * s));
            if (ImGui.InputInt("tanks##setup-reserve-count", ref reserve))
            {
                this.setupFixedReserve = Math.Max(0, reserve);
                SetupEdited();
            }
        }
        DrawFuelResult(fuel);
    }

    private void SetFuelMode(FuelStockMode mode, IReadOnlyList<CharacterFuelObservation> characters)
    {
        this.setupFuelStockMode = mode;
        this.focusManualCount = mode == FuelStockMode.Manual;
        // With one character there is nothing to choose.
        if (mode == FuelStockMode.Character && this.setupFuelHolderCharacterId is null && characters.Count == 1)
            this.setupFuelHolderCharacterId = characters[0].CharacterId;
        SetupEdited();
    }

    private void CountTanksNow(FcState selected, ManualFuelCount? saved)
    {
        this.setupManualCount = saved ?? ManualFuelCount.Now(selected, DateTimeOffset.UtcNow);
        SetupEdited();
    }

    private void DrawTankCount(FcState selected, FleetFuelPresentation fuel, IReadOnlyList<CharacterFuelObservation> characters)
    {
        var s = Kit.S;
        var stock = fuel.Stock;
        // Without farmers a missing count holds nothing up.
        var missing = fuel.HasFarming ? PlannerTheme.Amber : PlannerTheme.Muted;
        if (this.setupFuelStockMode == FuelStockMode.Manual)
        {
            ImGui.SetCursorPosX(SetupFieldX * s);
            var tanks = this.setupManualCeruleumTanks;
            ImGui.SetNextItemWidth(150f * s);
            if (this.focusManualCount) ImGui.SetKeyboardFocusHere();
            this.focusManualCount = false;
            if (ImGui.InputInt("tanks##setup-manual", ref tanks))
            {
                this.setupManualCeruleumTanks = Math.Max(0, tanks);
                // The number that was saved keeps the time it was saved with, so putting it back leaves no change.
                var saved = this.configuration.GetFcPreferences(selected.FcIdKey);
                CountTanksNow(selected, saved.ManualCountedAtUtc is not null && saved.ManualCeruleumTanks == this.setupManualCeruleumTanks
                    ? ManualFuelCount.Saved(saved) : null);
            }
            var entered = stock.ObservedAtUtc is { } at ? PlannerTime.Ago(this.fleetNow - at) : "";
            var used = stock.EnteredTanks - stock.CeruleumTanks;
            SetupNote(stock.RecountReason ?? (used > 0 ? $"{stock.CeruleumTanks:N0} left. Your submarines used {used:N0} since you entered this {entered}."
                : $"Entered {entered}. {stock.CountNote ?? "Every send after that is taken off."}"), stock.RecountReason is null ? PlannerTheme.Muted : missing);
            if ((stock.RecountReason is not null || used > 0) &&
                SetupNoteLink("setup-same-count", $"I have {this.setupManualCeruleumTanks:N0} now", stock.RecountReason is null ? PlannerTheme.Muted : missing))
                CountTanksNow(selected, null);
            return;
        }
        if (selected.GameFreeCompanyId is null)
        {
            SetupNote("Submarine Tracker's record does not say which FC this is in game, so characters cannot be matched. Enter the count instead.", missing);
            return;
        }

        var holder = characters.FirstOrDefault(item => item.CharacterId == this.setupFuelHolderCharacterId);
        if (this.setupFuelStockMode == FuelStockMode.Character && (characters.Count > 0 || this.setupFuelHolderCharacterId is not null))
        {
            ImGui.SetCursorPosX(SetupFieldX * s);
            ImGui.SetNextItemWidth(Math.Min(400f * s, ImGui.GetContentRegionAvail().X - 6f * s));
            if (ImGui.BeginCombo("##setup-carrier", holder is null ? "Choose a character" : FuelStockPresentation.FormatCandidate(holder, this.fleetNow)))
            {
                foreach (var character in characters)
                    if (ImGui.Selectable($"{FuelStockPresentation.FormatCandidate(character, this.fleetNow)}##{character.CharacterId}", character == holder))
                    {
                        this.setupFuelHolderCharacterId = character.CharacterId;
                        SetupEdited();
                    }
                ImGui.EndCombo();
            }
            if (holder is null && this.setupFuelHolderCharacterId is not null)
                SetupNote("The character you chose is no longer seen in this FC.", missing);
            if (holder is { IsLive: false })
            {
                ImGui.SetCursorPosX(SetupFieldX * s);
                this.fuelRemovalPopup.DrawTrigger(holder);
            }
            return;
        }
        if (characters.Count == 0)
        {
            SetupNote(FleetCharacter.FromTracker(selected, this.getFuelObservations(), this.getGilBalances().Characters) is { } name
                ? $"Log in once as the character carrying the tanks, or enter the count. Submarine Tracker last saw {name} with these submarines."
                : "No character has been seen in this FC yet. Log in once as the one carrying the tanks, or enter the count.", missing);
            return;
        }
        if (!stock.IsAvailable)
        {
            SetupNote("Several characters have been seen in this FC.", missing);
            if (SetupNoteLink("setup-choose-carrier", "Choose who carries the tanks", missing)) SetFuelMode(FuelStockMode.Character, characters);
            return;
        }

        var source = FuelStockPresentation.Describe(stock, this.fleetNow);
        SetupNote(source.DetailLine is { } detail ? $"{source.ResultLine}, {char.ToLowerInvariant(detail[0])}{detail[1..]}" : source.ResultLine, PlannerTheme.Muted);
        if (characters.FirstOrDefault(item => item.CharacterId == stock.CharacterId) is { IsLive: false } stored)
        {
            AfterSetupNote(Kit.W("Forget this count") + ImGui.GetStyle().FramePadding.X * 2);
            this.fuelRemovalPopup.DrawTrigger(stored);
        }
    }

    private void DrawFuelResult(FleetFuelPresentation fuel)
    {
        var s = Kit.S;
        var forecast = fuel.Forecast;
        SetupField("Result");
        if (!fuel.HasFarming || fuel.NeedsStockCheck || fuel.NeedsSetup || forecast.Status == FuelRunwayStatus.Unavailable)
        {
            ImGui.AlignTextToFramePadding();
            PlannerUi.WrappedText(!fuel.HasFarming ? "The fuel forecast starts with the first farmer. Leveling submarines use tanks too, so keep some in stock."
                : fuel.NeedsSetup ? "No forecast until the steps at the top are done."
                : fuel.NeedsStockCheck ? "No forecast until the tanks are counted again."
                : string.Join(" ", forecast.Warnings), fuel.HasFarming ? PlannerTheme.Amber : PlannerTheme.Muted);
            return;
        }
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(forecast.Status == FuelRunwayStatus.Healthy ? PlannerTheme.Text : FuelStatusColor(fuel),
            $"{Kit.Count(forecast.FullFleetSendsRemaining, "full send")} left, " +
            (forecast.RefillBeforeUtc is not { } by ? "enough for as far as the forecast looks"
                : by <= this.fleetNow ? "refill now" : $"refill by {PlannerTime.When(by, this.fleetNow)}"));
        SetupNote($"{forecast.TanksPerFullResend:N0} tanks for each full send, about {forecast.TanksPerDay:N0} a day" +
            (fuel.LevelingNote is { } leveling ? $". {leveling}" : ""), PlannerTheme.Muted);
        if (fuel.UncountedNote is { } uncounted) SetupNote(uncounted, PlannerTheme.Amber);

        // A scheduled send can enter a period between fuel cache refreshes.
        if (FuelRunwayCalculator.CalculatePurchasePlan(forecast, fuel.Cycles, this.fleetNow) is not { } plan) return;
        SetupField("Tanks to buy", "Pick one period. Each amount covers every departure in it and keeps the safety stock. " +
            "Farmers keep their routes and delays. Leveling submarines sail what their forecast plans until the target rank. " +
            "Automatic ones then farm with their pinned route or the last planned one.");
        var origin = ImGui.GetCursorScreenPos();
        var top = origin.Y + ImGui.GetStyle().FramePadding.Y;
        var column = Math.Min(104f * s, (ImGui.GetContentRegionAvail().X - 6f * s) / 4);
        ReadOnlySpan<(string Label, long Tanks)> periods =
            [("1 month", plan.OneMonth), ("3 months", plan.ThreeMonths), ("6 months", plan.SixMonths), ("12 months", plan.TwelveMonths)];
        for (var index = 0; index < periods.Length; index++)
        {
            Kit.Text(origin.X + index * column, top, periods[index].Tanks.ToString("N0"), PlannerTheme.Text);
            Kit.Text(origin.X + index * column, top + Kit.Line, periods[index].Label, Kit.Faint);
        }
        ImGui.Dummy(new Vector2(column * 4, Kit.Line * 2 + ImGui.GetStyle().FramePadding.Y + 2f * s));
    }

    private void DrawSetupLeveling()
    {
        var s = Kit.S;
        ImGui.Dummy(new Vector2(0, 4f * s));
        SetupSection("Leveling");
        SetupField("Target rank", "Automatic submarines level until this rank, then start farming.");
        var global = Kit.Segments("setup-target", this.setupUseGlobalTarget ? 0 : 1, $"Global, {this.configuration.Settings.TargetRank}", "Own target") == 0;
        if (global != this.setupUseGlobalTarget)
        {
            this.setupUseGlobalTarget = global;
            SetupEdited();
        }
        if (!this.setupUseGlobalTarget)
        {
            ImGui.SameLine(0, 12f * s);
            ImGui.SetNextItemWidth(120f * s);
            var rank = this.setupTargetRank;
            if (ImGui.InputInt("##setup-target-rank", ref rank))
            {
                this.setupTargetRank = Math.Clamp(rank, 1, this.catalog.MaximumRank);
                SetupEdited();
            }
        }
        SetupField("Strategy", "Recommended unlocks missing submarine slots and the main leveling routes, then takes the best expected EXP per hour.");
        if (DrawStrategyCombo(ref this.setupStrategy)) SetupEdited();
    }

    private bool DrawStrategyCombo(ref FcStrategyPreset? strategy)
    {
        var current = strategy is null ? 0 : (int)strategy.Value + 1;
        string[] labels = [$"Global, {EtaModelLabels[(int)this.configuration.Settings.EtaModel].ToLowerInvariant()}", .. FcStrategyLabels];
        var changed = false;
        ImGui.SetNextItemWidth(Math.Min(340f * Kit.S, ImGui.GetContentRegionAvail().X - 6f * Kit.S));
        if (!ImGui.BeginCombo("##setup-strategy", labels[current])) return false;
        for (var index = 0; index < labels.Length; index++)
        {
            if (ImGui.Selectable(labels[index], index == current))
            {
                strategy = index == 0 ? null : (FcStrategyPreset)(index - 1);
                changed = true;
            }
            PlannerUi.Tooltip(index switch
            {
                1 => "Unlock missing submarine slots and required main leveling routes, then use best expected EXP/hour.",
                2 => "Use the best currently available EXP route without deliberately chasing unlock objectives.",
                3 => "Unlock missing submarine slots first, then use the best currently available EXP route.",
                4 => "Deliberately unlock every reachable destination before pure leveling.",
                _ => "Use the global simulation and route settings.",
            });
        }
        ImGui.EndCombo();
        return changed;
    }

    private void DrawSetupParts(string fcId)
    {
        var s = Kit.S;
        ImGui.Dummy(new Vector2(0, 4f * s));
        SetupSection("Parts", "Saved as soon as you change it.");
        ImGui.PushID(fcId);
        SetupField("Farming build", "The parts the Parts page plans for this FC's farmers. Income and fuel use the parts actually fitted.");
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(PlannerTheme.Text, FarmingBuildLabel(fcId));
        var preferences = this.configuration.GetFcPreferences(fcId);
        if (preferences.FarmingBuildOverride is null)
        {
            ImGui.SameLine(0, 7f * s);
            ImGui.TextColored(Kit.Faint, ProfileBuilds(preferences).Count == 0 ? "farmers keep their parts" : "from the build profile");
        }
        ImGui.SameLine(0, 10f * s);
        if (Kit.Link("setup-build", this.farmingBuildFcId == fcId ? "Close" : "Change", height: ImGui.GetFrameHeight()))
            this.farmingBuildFcId = this.farmingBuildFcId == fcId ? null : fcId;
        if (this.farmingBuildFcId == fcId)
        {
            var left = ImGui.GetWindowPos().X + SetupFieldX * s;
            DrawFarmingBuildPicker(fcId, left, ImGui.GetCursorScreenPos().Y, ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X - 6f * s);
        }
        SetupField("Crafting");
        DrawCraftForCompany(fcId, "Put its missing parts on the list to craft");
        SetupField("Fleet size");
        if (Kit.Link("setup-watchlist", "Open in Parts", height: ImGui.GetFrameHeight())) OpenPartsWatchlist();
        ImGui.PopID();
    }

    private FcPreferences CreateSetupFuelPreferences(FcState selected)
    {
        var submarines = selected.Submarines.ToDictionary(
            submarine => submarine.SubmarineId,
            submarine => this.setupSubmarineDrafts.GetValueOrDefault(
                submarine.SubmarineId, SubmarineSetupDraft.Automatic).ToPreferences());
        var preferences = new FcPreferences
        {
            FuelStockMode = this.setupFuelStockMode,
            FuelHolderCharacterId = this.setupFuelHolderCharacterId,
            ManualCeruleumTanks = Math.Max(0, this.setupManualCeruleumTanks),
            CeruleumReserve = this.setupAutomaticReserve ? null : Math.Max(0, this.setupFixedReserve),
            Submarines = submarines,
        };
        this.setupManualCount.SaveTo(preferences);
        return preferences;
    }
}
