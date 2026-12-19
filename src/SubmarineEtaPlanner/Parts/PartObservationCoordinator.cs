namespace SubmarineEtaPlanner.Parts;

internal sealed class PartObservationCoordinator : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan CharacterRefreshInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CheckpointInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan SaveRetryInterval = TimeSpan.FromSeconds(30);
    private readonly IPartInventoryReader reader;
    private readonly IPartObservationStore store;
    private readonly ICollection<string> warnings;
    private readonly Func<ulong, string?>? getFcLabel;
    private DateTimeOffset nextPoll;
    private DateTimeOffset lastSaved;
    private DateTimeOffset lastCharacterSeen;
    private DateTimeOffset? retryAt;
    private bool storageOpen;
    private bool pending;
    private bool disposed;

    public PartObservationCoordinator(IPartInventoryReader reader, IPartObservationStore store,
        ICollection<string> warnings, Func<ulong, string?>? getFcLabel = null)
    {
        this.reader = reader;
        this.store = store;
        this.warnings = warnings;
        this.getFcLabel = getFcLabel;
        Observations = PartObservation.Normalize(store.Load(warnings));
    }

    public IReadOnlyList<PartObservation> Observations { get; private set; }
    public ulong? LiveCharacterId { get; private set; }
    public PartObservation? LiveCharacter => LiveCharacterId is { } id
        ? Observations.FirstOrDefault(item => item.IsCharacter && item.CharacterId == id)
        : null;
    public string? LiveFcLabel { get; private set; }
    public ObservationStorageStatus StorageStatus => new(this.store.WritesBlocked, this.retryAt);

    public void Tick(DateTimeOffset now)
    {
        if (this.disposed || now < this.nextPoll) return;
        now = now.ToUniversalTime();
        this.nextPoll = now.Add(PollInterval);
        IReadOnlyList<PartObservation> read;
        try { read = this.reader.Read(now, this.warnings); }
        catch (Exception)
        {
            JsonPartObservationStore.Warn(this.warnings, "The current submarine part inventory could not be read.");
            read = [];
        }

        var changed = false;
        ulong? characterId = null;
        var storageOpen = false;
        List<PartObservation>? updates = null;
        foreach (var source in read)
        {
            if (source is not { IsValid: true }) continue;
            // A confirmed departure moves existing records out of the old FC. A character
            // with no FC and no prior observations has no fleet inventory to update.
            if (source.FreeCompanyId == 0 && !Observations.Any(item => item.CharacterId == source.CharacterId))
                continue;
            var previous = Observations.FirstOrDefault(item => item.SourceKey == source.SourceKey);
            var same = previous is not null && previous.Matches(source);
            if (source.IsCharacter)
            {
                characterId = source.CharacterId;
                // Personal bags are continuously readable. Keep the planner's cached snapshot
                // while the counts are unchanged, but remember the exact last successful poll.
                var cached = same && LiveCharacterId == characterId && now - previous!.ObservedAtUtc < CharacterRefreshInterval;
                if (!cached || LiveFcLabel is null) LiveFcLabel = ReadFcLabel(source.FreeCompanyId);
                var newTag = LiveFcLabel is not null && LiveFcLabel != previous?.FreeCompanyTag;
                if (cached && !newTag) continue;
                changed |= newTag;
            }
            else storageOpen = true;
            changed |= !same;
            (updates ??= []).Add(source with
            {
                FreeCompanyTag = source.IsCharacter ? LiveFcLabel : null,
                Counts = new Dictionary<int, int>(source.Counts),
                ObservedAtUtc = now,
            });
        }

        var switched = LiveCharacterId != characterId;
        if (switched) FlushCharacterTimestamp();
        LiveCharacterId = characterId;
        if (characterId is not null) this.lastCharacterSeen = now;
        else LiveFcLabel = null;
        var closed = this.storageOpen && !storageOpen;
        this.storageOpen = storageOpen;
        if (updates is not null)
        {
            Observations = PartObservation.Normalize(Observations.Concat(updates));
            this.pending = true;
        }
        // Save changed quantities promptly. Repeated reads only need a checkpoint or a save on close.
        if (changed || switched || closed || now - this.lastSaved >= CheckpointInterval || this.retryAt is not null)
            SavePending(now);
    }

    public bool ForgetObservation(PartObservation source)
    {
        if (this.disposed || this.store.WritesBlocked || (source.IsCharacter && source.CharacterId == LiveCharacterId))
            return false;
        // A stale dialog must never remove a newer read or a retainer now associated with another FC.
        var current = Observations.FirstOrDefault(item => item.SourceKey == source.SourceKey);
        if (current is null || current.FreeCompanyId != source.FreeCompanyId ||
            current.CharacterId != source.CharacterId || current.ObservedAtUtc != source.ObservedAtUtc)
            return false;

        Observations = Observations.Where(item => item.SourceKey != source.SourceKey).ToArray();
        this.pending = true;
        SavePending(DateTimeOffset.UtcNow, force: true);
        return true;
    }

    public void Dispose()
    {
        if (this.disposed) return;
        FlushCharacterTimestamp();
        LiveCharacterId = null;
        LiveFcLabel = null;
        SavePending(DateTimeOffset.UtcNow, force: true);
        this.disposed = true;
    }

    private string? ReadFcLabel(ulong fcId)
    {
        if (fcId == 0 || this.getFcLabel is null) return null;
        try
        {
            var label = this.getFcLabel(fcId);
            return string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        }
        catch (Exception)
        {
            JsonPartObservationStore.Warn(this.warnings, "The current FC tag could not be read.");
            return null;
        }
    }

    private void FlushCharacterTimestamp()
    {
        var character = LiveCharacter;
        if (character is null || character.ObservedAtUtc >= this.lastCharacterSeen) return;
        Observations = Observations.Select(item => item == character
            ? item with { ObservedAtUtc = this.lastCharacterSeen } : item).ToArray();
        this.pending = true;
    }

    private void SavePending(DateTimeOffset now, bool force = false)
    {
        if (!this.pending || this.store.WritesBlocked || (!force && now < this.retryAt)) return;
        if (this.store.Save(Observations, this.warnings))
        {
            this.pending = false;
            this.lastSaved = now;
            this.retryAt = null;
        }
        else this.retryAt = now.Add(SaveRetryInterval);
    }
}
