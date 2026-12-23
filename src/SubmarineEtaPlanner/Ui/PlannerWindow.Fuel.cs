using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private readonly FleetFuelCache fuelPresentationCache;

    private FleetFuelPresentation GetFuelPresentation(FcOperationalProjection projection, DateTimeOffset now)
    {
        var preferences = this.configuration.GetFcPreferences(projection.State.FcIdKey);
        var stock = ResolveFuelStock(projection.State, preferences);
        return this.fuelPresentationCache.Get(projection.State, projection.EffectiveTargetRank,
            preferences, stock, this.configuration.Settings, now, forecast: projection.Result);
    }

    private FleetFuelPresentation GetDraftFuelPresentation(FcState fc, int target,
        FcPreferences preferences, ResolvedFuelStock stock, DateTimeOffset now)
        => this.fuelPresentationCache.Get(fc, target, preferences, stock, this.configuration.Settings, now, draft: true,
            this.snapshot?.Results.FirstOrDefault(result => result.FcId.AsSpan().SequenceEqual(fc.FcId)));

    private static Vector4 FuelStatusColor(FleetFuelPresentation fuel)
        => fuel.NeedsStockCheck ? PlannerUi.Amber : fuel.Forecast.Status switch
        {
            FuelRunwayStatus.Healthy when fuel.HasFarming => PlannerUi.Green,
            FuelRunwayStatus.Critical => PlannerUi.Red,
            FuelRunwayStatus.Low => PlannerUi.Amber,
            FuelRunwayStatus.Unavailable => PlannerUi.Muted,
            _ => PlannerUi.Muted,
        };

    private void DrawFuelStorageNotice()
    {
        if (this.getFuelStorageStatus().Notice("Fuel records") is { } notice)
            PlannerUi.WrappedText(notice, PlannerTheme.Amber);
    }

    private ResolvedFuelStock ResolveFuelStock(FcState freeCompany, FcPreferences preferences)
        => FuelStockResolver.Resolve(
            freeCompany.GameFreeCompanyId,
            preferences.FuelStockMode,
            preferences.FuelHolderCharacterId,
            preferences.ManualCeruleumTanks.GetValueOrDefault(),
            this.getFuelObservations());
}
