namespace SubmarineEtaPlanner.Parts;

internal interface IPartInventoryReader
{
    // Return only fully read sources. An empty list means no source was observed.
    IReadOnlyList<PartObservation> Read(DateTimeOffset now, ICollection<string> warnings);
}

internal interface IPartObservationStore
{
    bool WritesBlocked { get; }
    IReadOnlyList<PartObservation> Load(ICollection<string> warnings);
    bool Save(IReadOnlyList<PartObservation> observations, ICollection<string> warnings);
}
