namespace SubmarineEtaPlanner.Balances;

internal interface ICurrentBalanceReader
{
    BalanceReadResult? TryRead(DateTimeOffset now, ICollection<string> warnings);
}

internal sealed record BalanceReadResult(
    CharacterGilObservation Character,
    FcChestGilObservation? Chest,
    BalanceAssociationDiagnostics? Association = null);

internal interface IBalanceObservationStore
{
    bool WritesBlocked => false;

    GilBalanceSnapshot Load(ICollection<string> warnings);
    bool Save(GilBalanceSnapshot snapshot, ICollection<string> warnings);
}
