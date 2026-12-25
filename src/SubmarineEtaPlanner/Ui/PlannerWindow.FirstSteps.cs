using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>How submarines get into the planner: a page of its own before the first FC, and a link under the lists after that.</summary>
public sealed partial class PlannerWindow
{
    private const string MissingFcPopupId = "missing-fc";
    private const string TrackingHelpText = "Submarine Tracker writes down your submarines when you look at them in the workshop. This plugin reads what it wrote.";
    private const string IgnoredCharactersText = "Submarine Tracker skips characters on its Ignored Characters list.";

    private void DrawFirstSteps(IEnumerable<string> warnings)
    {
        var s = Kit.S;
        if (ImGui.BeginChild("first-steps", new Vector2(-1, -1), false, ImGuiWindowFlags.NavFlattened))
        {
            ImGui.Dummy(new Vector2(1, 6f * s));
            var x = ImGui.GetCursorScreenPos().X;
            var width = Math.Min(ImGui.GetContentRegionAvail().X - 8f * s, 640f * s);
            var y = DrawAnswer("No submarines", "yet", TrackingHelpText);
            y = Kit.Wrapped(x, y, width, "Your FCs appear here once Submarine Tracker has seen their submarines.", PlannerTheme.Muted) + 18f * s;
            var (steps, others) = TrackingSteps();
            y = DrawTrackingSteps(x, y, width, steps) + 2f * s;
            y = Kit.Wrapped(x, y, width, "The FC then appears by itself within a minute. Do the last two steps once for each FC.", PlannerTheme.Text) + 8f * s;
            if (TrackingHelp.UntrackedNote(others) is { } note) y = Kit.Wrapped(x, y, width, note, PlannerTheme.Muted) + 8f * s;
            foreach (var warning in warnings) y = Kit.Wrapped(x, y, width, warning, PlannerTheme.Amber) + 8f * s;

            y += 8f * s;
            Kit.Rule(x, x + width, y, .8f);
            y += 14f * s;
            y = Row("No house or submarines yet?", "Plan parts for an FC", "first-plan", OpenPartsWatchlist);
            if (this.getSubmarineTrackerState().IsAvailable)
            {
                y = Row("Submarine Tracker shows submarines that are missing here?", "Check where the planner looks", "first-source", () => OpenSettings(SettingsView.Advanced));
                y = Kit.Wrapped(x, y, width, IgnoredCharactersText, Kit.Faint);
            }
            ImGui.SetCursorScreenPos(new Vector2(x, y));
            ImGui.Dummy(new Vector2(1, 8f * s));

            float Row(string question, string answer, string id, Action go)
            {
                var end = Kit.Wrapped(x, y, width, question, PlannerTheme.Muted);
                var beside = Kit.W(question) + 10f * s + Kit.W(answer) <= width;
                ImGui.SetCursorScreenPos(beside ? new Vector2(x + Kit.W(question) + 10f * s, y - 2f * s) : new Vector2(x, end));
                if (Kit.Link(id, answer, PlannerTheme.Teal)) go();
                return (beside ? end : end + Kit.Line + 4f * s) + 9f * s;
            }
        }
        ImGui.EndChild();
    }

    /// <summary>The steps from here, and the other FCs that are not in SubmarineTracker, once it was read.</summary>
    private (TrackingStep[] Steps, PartCompany[] Others) TrackingSteps()
    {
        var tracker = this.getSubmarineTrackerState();
        var untracked = TrackingHelp.Untracked(KnownCompanies(), this.recordedCompanies, this.snapshot?.FreeCompanies ?? []);
        var live = this.partInventory.LiveCharacter?.FreeCompanyId;
        var playing = untracked.FirstOrDefault(company => company.GameFreeCompanyId == live);
        return (TrackingHelp.Steps(tracker.IsInstalled, tracker.IsAvailable, playing?.DisplayName),
            TrackingHelp.WasRead(this.snapshot) ? untracked.Where(company => company != playing).ToArray() : []);
    }

    /// <summary>Numbered steps. Teal is the one to do now, and a check mark stands for the number of one that is done.</summary>
    /// <returns>The line below the last step.</returns>
    private float DrawTrackingSteps(float x, float y, float width, IReadOnlyList<TrackingStep> steps)
    {
        var s = Kit.S;
        var radius = 10f * s;
        var text = x + radius * 2 + 11f * s;
        var next = steps.TakeWhile(step => step.Done).Count();
        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var center = new Vector2(x + radius, y + Kit.Line / 2);
            Kit.Draw.AddCircleFilled(center, radius, Kit.U(index == next ? PlannerTheme.Teal : step.Done ? PlannerTheme.Selected : PlannerTheme.Hover), 24);
            if (step.Done) Kit.Icon(center, FontAwesomeIcon.Check, PlannerTheme.Teal, .7f);
            else Kit.TextCenter(center.X, y, $"{index + 1}", index == next ? PlannerTheme.Sidebar : PlannerTheme.Text);
            y = Kit.Wrapped(text, y, x + width - text, step.Text, step.Done ? PlannerTheme.Muted : PlannerTheme.Text);
            // Only Submarine Tracker itself can be missing here, and it is always the first step then.
            if (index == 0 && this.getSubmarineTrackerState() is { IsAvailable: false } tracker)
            {
                ImGui.SetCursorScreenPos(new Vector2(text, y + 7f * s));
                if (PlannerUi.PrimaryButton(tracker.IsInstalled ? "Open installed plugins" : "Find Submarine Tracker"))
                    this.openSubmarineTrackerInstaller(tracker.IsInstalled);
                y = ImGui.GetItemRectMax().Y;
            }
            y += 14f * s;
            if (index < steps.Count - 1)
                Kit.Draw.AddLine(new Vector2(center.X, center.Y + radius + 2f * s), new Vector2(center.X, y + Kit.Line / 2 - radius - 2f * s), Kit.U(PlannerTheme.Border), MathF.Max(1, s));
        }
        return y;
    }

    /// <summary>At the end of a list of FCs, where someone looks for one that is not on it.</summary>
    /// <param name="countHidden">Whether the list leaves out hidden FCs, which is the quickest one to solve.</param>
    private void DrawMissingFc(bool countHidden)
    {
        var s = Kit.S;
        if (Kit.Link("missing-fc-link", "Missing an FC?")) ImGui.OpenPopup(MissingFcPopupId);
        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var screen = ImGui.GetWindowViewport();
        // The link is often near the bottom of the screen, where there is only room above it.
        var above = max.Y + 330f * s > screen.WorkPos.Y + screen.WorkSize.Y;
        ImGui.SetNextWindowPos(new Vector2(min.X, above ? min.Y - 5f * s : max.Y + 5f * s), ImGuiCond.Appearing, new Vector2(0, above ? 1 : 0));
        if (!ImGui.BeginPopup(MissingFcPopupId)) return;
        var width = 370f * s;
        var (x, y) = (ImGui.GetCursorScreenPos().X, ImGui.GetCursorScreenPos().Y);
        var top = y;
        var hidden = countHidden && this.snapshot is { } current ? current.FreeCompanies.Where(fc => !this.configuration.IsFcVisible(fc.FcIdKey)).ToArray() : [];
        if (hidden.Length > 0)
        {
            var end = Kit.Text(x, y, hidden.Length == 1 ? $"{hidden[0].DisplayName} is hidden." : $"{hidden.Length} FCs are hidden.", PlannerTheme.Amber);
            ImGui.SetCursorScreenPos(new Vector2(end + 8f * s, y - 2f * s));
            if (Kit.Link("missing-show", hidden.Length == 1 ? "Show it" : "Show them", PlannerTheme.Teal))
            {
                ShowAllFreeCompanies(hidden);
                ImGui.CloseCurrentPopup();
            }
            y += Kit.Line + 9f * s;
            Kit.Rule(x, x + width, y, .8f);
            y += 10f * s;
        }
        y = Kit.Wrapped(x, y, width, "An FC appears once Submarine Tracker has seen its submarines.", PlannerTheme.Text) + 13f * s;
        var (steps, others) = TrackingSteps();
        // Submarine Tracker being on goes without saying here.
        y = DrawTrackingSteps(x, y, width, steps[0].Done ? steps[1..] : steps);
        y = Kit.Wrapped(x, y, width, "The FC then appears by itself within a minute.", PlannerTheme.Muted) + 8f * s;
        if (TrackingHelp.UntrackedNote(others) is { } note) y = Kit.Wrapped(x, y, width, note, PlannerTheme.Text) + 8f * s;
        y = Kit.Wrapped(x, y, width, IgnoredCharactersText, Kit.Faint);
        ImGui.SetCursorScreenPos(new Vector2(x, top));
        ImGui.Dummy(new Vector2(width, y - top));
        ImGui.EndPopup();
    }
}
