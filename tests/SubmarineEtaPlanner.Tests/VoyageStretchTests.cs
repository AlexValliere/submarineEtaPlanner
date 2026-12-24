using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class VoyageStretchTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly UnlockObjective Sector = new(2, 7, UnlockObjectiveKind.SectorUnlock);

    private static VoyagePlan Plan(int day, uint[] route, string build = "SSUW", UnlockObjective? objective = null, int repeats = 1)
        => new(1, "Sub 1", Start.AddDays(day - 1), Start.AddDays(day), build, route, 1_000, 40 + day, 41 + day, 0, 0, [], [], TimeSpan.FromDays(repeats), 42,
            EtaModel.PracticalLeveling, false, repeats, (uint)(1_000 / repeats), TimeSpan.FromDays(1)) { UnlockObjective = objective };

    private static UnlockMilestone Milestone(int day, uint point, UnlockMilestoneKind kind = UnlockMilestoneKind.SectorUnlocked) => new(1, 2, point, Start.AddDays(day), kind);

    private static PerSubEtaResult Forecast(VoyagePlan[] plans, params UnlockMilestone[] milestones)
        => new(1, "Sub 1", 41, 90, Start.AddDays(9), TimeSpan.Zero, plans.Length, "SSUW", [], plans, milestones, [], CalculationStatus.Complete, null);

    private static string Name(uint point) => $"Point {point}";

    [Fact]
    public void VoyagesOnTheSameRouteBecomeOneStep()
    {
        var steps = VoyageStretch.Create(Forecast([Plan(1, [1, 2]), Plan(2, [1, 2], repeats: 2), Plan(3, [2, 1]), Plan(4, [1, 2])]), "SSUW");
        Assert.Equal([3, 1, 1], steps.Select(step => step.Voyages));
        var first = steps[0];
        Assert.Equal((41, 43, 2_000L, Start.AddDays(2)), (first.RankBefore, first.RankAfter, first.Exp, first.BackAtUtc));
        Assert.Equal((TimeSpan.FromDays(1), 1_000u), (first.EachDuration, first.EachExp));
    }

    [Fact]
    public void AnUnlockEndsARepeatButAFirstVisitDoesNot()
    {
        var plans = new[] { Plan(1, [1, 2]), Plan(2, [1, 2]), Plan(3, [1, 2]) };
        Assert.Equal([3], VoyageStretch.Create(Forecast(plans, Milestone(1, 2, UnlockMilestoneKind.SectorExplored)), "SSUW").Select(step => step.Voyages));
        var steps = VoyageStretch.Create(Forecast(plans, Milestone(2, 7)), "SSUW");
        Assert.Equal([2, 1], steps.Select(step => step.Voyages));
        Assert.Equal("Unlocks Point 7, best EXP per hour", steps[0].Purpose(Name));
        Assert.Equal("Best EXP per hour", steps[1].Purpose(Name));
    }

    [Fact]
    public void ADifferentPurposeStartsAStepEvenOnTheSameRoute()
        => Assert.Equal(["To unlock Point 7", "Best EXP per hour"],
            VoyageStretch.Create(Forecast([Plan(1, [1, 2], objective: Sector), Plan(2, [1, 2])]), "SSUW").Select(step => step.Purpose(Name)));

    [Fact]
    public void ABuildIsMarkedOnlyWhereThePartsChange()
    {
        VoyagePlan[] plans = [Plan(1, [1]), Plan(2, [2]), Plan(3, [2], "SCUW"), Plan(4, [3], "SCUW")];
        Assert.Equal([false, false, true, false], VoyageStretch.Create(Forecast(plans), "SSUW").Select(step => step.ChangesBuild));
        Assert.Equal([true, false, true, false], VoyageStretch.Create(Forecast(plans), "SSSS").Select(step => step.ChangesBuild));
        // Without the current parts nothing can be said about the first voyage.
        Assert.Equal([false, false, true, false], VoyageStretch.Create(Forecast(plans), null).Select(step => step.ChangesBuild));
    }

    [Fact]
    public void PurposeNamesWhatOpensFirst()
    {
        string Purpose(UnlockObjective? objective, params UnlockMilestone[] milestones)
            => Assert.Single(VoyageStretch.Create(Forecast([Plan(1, [2], objective: objective)], milestones), "SSUW")).Purpose(Name);
        var slot = Sector with { Kind = UnlockObjectiveKind.ExploreSubmarineSlot };
        Assert.Equal("Unlocks Point 7", Purpose(Sector, Milestone(1, 7)));
        Assert.Equal("Unlocks Point 7, Point 9", Purpose(Sector, Milestone(1, 7), Milestone(1, 9)));
        // Something else opened, and the sector it was sent for did not.
        Assert.Equal("Unlocks Point 9, then Point 7", Purpose(Sector, Milestone(1, 9)));
        Assert.Equal("Unlocks Point 9, toward a slot", Purpose(slot, Milestone(1, 9)));
        Assert.Equal("Unlocks a submarine slot, Point 9", Purpose(slot, Milestone(1, 9), Milestone(1, 2, UnlockMilestoneKind.SubmarineSlotUnlocked)));
        Assert.Equal("Unlocks a map, best EXP per hour", Purpose(null, Milestone(1, 31, UnlockMilestoneKind.MapUnlocked)));
    }

    [Fact]
    public void ALockedSectorSaysWhoOpensIt()
    {
        var plan = Plan(3, [5, 7]) with { RequiredProjectedUnlocks = [7, 8, 4, 5] };
        var step = Assert.Single(VoyageStretch.Create(Forecast([plan]), "SSUW"));
        var mate = Forecast([], Milestone(1, 7) with { SubmarineId = 2 }) with { SubmarineId = 2, SubmarineName = "Sub 2" };
        var fleet = new EtaResult([1], "Test", Start, 90, SimulationMode.Fleet, [Forecast([plan]), mate], Start, 1, [], [.. mate.UnlockMilestones, Milestone(1, 4), Milestone(2, 5)], [], CalculationStatus.Complete, null);
        Assert.Equal(["Needs Sub 2 to unlock Point 7 first.", "Not open yet: Point 8.", "Needs earlier unlocks: Point 4, Point 5."], step.Needs(fleet, Name));
        // A submarine that is still to be built has no results of its own, but it can be the one that opens a sector.
        var later = fleet with { UnlockMilestones = [Milestone(1, 7) with { SubmarineId = -4 }], NewSubmarines = [new(4, Start, Start.AddDays(9), 3)] };
        Assert.Equal("Needs submarine 4, once it is built, to unlock Point 7 first.", step.Needs(later, Name).First());
    }

    [Fact]
    public void AVoyageOverTheLimitSaysWhy()
    {
        var plan = Plan(1, [1, 2], objective: Sector);
        string Reason(VoyagePlan item) => Assert.Single(VoyageStretch.Create(Forecast([item]), "SSUW")).Reason(Name);
        Assert.DoesNotContain("limit", Reason(plan));
        Assert.Equal(Reason(plan) + " It takes longer than your limit, because no voyage within the limit gets there.", Reason(plan with { LongerThanLimit = true }));
    }
}
