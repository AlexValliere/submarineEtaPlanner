using System.Globalization;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner;

public sealed record FuelStockSourcePresentation(
    string ResultLine,
    string? DetailLine);

public static class FuelStockPresentation
{
    public static IReadOnlyList<CharacterFuelObservation> CandidatesForFreeCompany(
        ulong? freeCompanyId,
        IReadOnlyList<CharacterFuelObservation> observations)
    {
        ArgumentNullException.ThrowIfNull(observations);
        if (freeCompanyId is null)
            return [];

        return observations
            .Select((observation, index) => (Observation: observation, Index: index))
            .Where(item => item.Observation.FreeCompanyId == freeCompanyId.Value)
            .GroupBy(item => item.Observation.CharacterId)
            .Select(group => group
                .OrderByDescending(item => item.Observation.IsLive)
                .ThenByDescending(item => item.Observation.ObservedAtUtc.UtcTicks)
                .ThenByDescending(item => item.Index)
                .First()
                .Observation)
            .OrderByDescending(observation => observation.IsLive)
            .ThenBy(observation => observation.CharacterName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(observation => observation.World, StringComparer.OrdinalIgnoreCase)
            .ThenBy(observation => observation.CharacterId)
            .ToArray();
    }

    public static string FormatCandidate(CharacterFuelObservation observation, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return $"{CharacterLabel(observation)}, {FormatTanks(observation.CeruleumTanks)} tanks, " +
            (observation.IsLive ? "logged in now" : $"counted {FormatAge(observation.ObservedAtUtc, now)}");
    }

    public static FuelStockSourcePresentation Describe(ResolvedFuelStock stock, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(stock);
        if (!stock.IsAvailable || stock.CeruleumTanks is not { } tanks || stock.Source is null)
        {
            var unavailable = stock.UnavailableReason ?? "Ceruleum stock is unavailable.";
            return new FuelStockSourcePresentation(unavailable, null);
        }

        if (stock.Source == FuelStockSourceKind.Manual)
            return new FuelStockSourcePresentation(
                stock.EnteredTanks is { } entered && entered != tanks
                    ? $"{FormatTanks(tanks)} tanks left of the {FormatTanks(entered)} you entered" : $"{FormatTanks(tanks)} tanks, entered by you",
                stock.ObservedAtUtc is not { } enteredAt ? null
                    : $"Entered {FormatAge(enteredAt, now)}" + (stock.CountNote is { } note ? $". {note}" : ""));

        var held = $"{FormatTanks(tanks)} tanks on {CharacterLabel(stock.CharacterName, stock.World)}";
        return new FuelStockSourcePresentation(held,
            stock.Source == FuelStockSourceKind.LiveCharacter ? "Logged in now"
                : stock.ObservedAtUtc is { } observedAt ? $"Counted {FormatAge(observedAt, now)}" : null);
    }

    public static string CharacterLabel(CharacterFuelObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return CharacterLabel(observation.CharacterName, observation.World);
    }

    internal static string CharacterLabel(string? characterName, string? world)
    {
        var name = string.IsNullOrWhiteSpace(characterName) ? "Unknown character" : characterName;
        var worldName = string.IsNullOrWhiteSpace(world) ? "Unknown world" : world;
        return $"{name}@{worldName}";
    }

    private static string FormatTanks(int tanks) =>
        tanks.ToString("N0", CultureInfo.InvariantCulture);

    private static string FormatAge(DateTimeOffset observedAt, DateTimeOffset now) => PlannerTime.Ago(now - observedAt);
}
