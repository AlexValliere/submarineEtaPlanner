using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner;

internal enum FcSetupStepKind { ChooseRoute, FixPin, ReadParts, ChooseCarrier, CountTanks }

/// <summary>One thing an FC still needs before its fuel can be forecast.</summary>
internal sealed record FcSetupStep(FcSetupStepKind Kind, string Text, long? SubmarineId = null)
{
    /// <summary>Empty exactly when <see cref="FleetFuelPresentation.NeedsSetup"/> is false.</summary>
    public static IReadOnlyList<FcSetupStep> Create(FleetFuelPresentation fuel, int charactersSeen)
    {
        if (!fuel.NeedsSetup) return [];
        var steps = fuel.Routes.Where(plan => !plan.IsUsable).Select(ForRoute).ToList();
        if (!fuel.Stock.IsAvailable)
            steps.Add(charactersSeen > 0
                ? new(FcSetupStepKind.ChooseCarrier, "Choose which character carries the tanks")
                : new(FcSetupStepKind.CountTanks, "Enter the tank count, or log in once as the character carrying the tanks"));
        return steps;
    }

    private static FcSetupStep ForRoute(FarmingRoutePlan plan)
        => plan.Route.Count == 0
            ? new(FcSetupStepKind.ChooseRoute, $"Choose a farming route for {plan.SubmarineName}", plan.SubmarineId)
            : !plan.Build.IsAvailable
                ? new(FcSetupStepKind.ReadParts, $"The parts of {plan.SubmarineName} could not be read, so its route cannot be checked", plan.SubmarineId)
                : plan.Source == FarmingRouteSource.Pinned
                    ? new(FcSetupStepKind.FixPin, $"Fix the pinned route of {plan.SubmarineName}", plan.SubmarineId)
                    : new(FcSetupStepKind.ChooseRoute, $"Choose another farming route for {plan.SubmarineName}", plan.SubmarineId);
}
