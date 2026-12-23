namespace SubmarineEtaPlanner.Planner;

internal static class FuelPresentationFingerprint
{
    public static string Create(FcState fc, FcPreferences preferences, int target, int delay, ResolvedFuelStock stock,
        EtaResult? forecast = null)
        => FcDataFingerprint.Hash(writer =>
        {
            writer.Write((fc.DataFingerprint.IsEmpty ? FcDataFingerprint.Create(fc) : fc.DataFingerprint).Value);
            writer.Write(fc.GameFreeCompanyId ?? 0);
            writer.Write(target);
            writer.Write(delay);
            writer.Write(preferences.CeruleumReserve ?? -1);
            writer.Write((int)preferences.FuelStockMode);
            writer.Write(preferences.FuelHolderCharacterId ?? 0);
            writer.Write(preferences.ManualCeruleumTanks ?? 0);
            writer.Write(preferences.ManualCountedAtUtc?.UtcTicks ?? 0);
            foreach (var (id, returnAt) in (preferences.ManualCountVoyages ?? []).OrderBy(pair => pair.Key))
            {
                writer.Write(id);
                writer.Write(returnAt.UtcTicks);
            }
            // The history is not part of the fleet's own fingerprint, because no forecast of ranks depends on it.
            writer.Write((int)fc.IncomeHistory.Status);
            foreach (var submarine in fc.Submarines)
            {
                writer.Write(submarine.LastRoute.Count);
                foreach (var sector in submarine.LastRoute) writer.Write(sector);
                writer.Write(submarine.VoyageHistory.Count);
                writer.Write(submarine.VoyageHistory.Count > 0 ? submarine.VoyageHistory[^1].ReturnAtUtc.UtcTicks : 0);
            }
            foreach (var (id, sub) in preferences.Submarines.OrderBy(pair => pair.Key))
            {
                writer.Write(id);
                writer.Write((int)sub.Assignment);
                writer.Write(sub.CollectionDelayMinutes ?? -1);
                writer.Write(sub.PinnedFarmingRoute?.Count ?? 0);
                foreach (var sector in sub.PinnedFarmingRoute ?? []) writer.Write(sector);
            }
            foreach (var result in forecast?.PerSubResults ?? [])
            {
                writer.Write(result.SubmarineId);
                writer.Write(result.IncludedInLevelingTarget);
                writer.Write(result.FinalRank);
                writer.Write(result.VoyagePreview.Count);
                foreach (var plan in result.VoyagePreview)
                {
                    writer.Write(plan.DepartAtUtc.UtcTicks);
                    writer.Write(plan.PerVoyageDuration.Ticks);
                    writer.Write(plan.RepeatCount);
                    writer.Write(plan.RankBefore);
                    writer.Write(plan.Route.Count);
                    foreach (var sector in plan.Route) writer.Write(sector);
                }
            }
            writer.Write(stock.CeruleumTanks ?? -1);
            writer.Write(stock.Source is { } source ? (int)source : -1);
            writer.Write(stock.CharacterId ?? 0);
            writer.Write(stock.CharacterName ?? string.Empty);
            writer.Write(stock.World ?? string.Empty);
            writer.Write(stock.ObservedAtUtc?.UtcTicks ?? 0);
            writer.Write(stock.IsLive);
            writer.Write(stock.UnavailableReason ?? string.Empty);
        });
}
