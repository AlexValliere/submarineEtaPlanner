namespace SubmarineEtaPlanner.Balances;

internal sealed class BalanceObservationCoordinator : IDisposable
{
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan TimestampCheckpointInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan FailedSaveRetryInterval = TimeSpan.FromSeconds(30);
    // Saves run on the game thread, so frequent gil-only changes (vendors, market board) are
    // written at most this often. Character, FC, and logout changes still save immediately.
    private static readonly TimeSpan GilChangeSaveInterval = TimeSpan.FromSeconds(30);
    private readonly ICurrentBalanceReader reader;
    private readonly IBalanceObservationStore store;
    private readonly ICollection<string> warnings;
    private DateTimeOffset nextPollAtUtc = DateTimeOffset.MinValue;
    private DateTimeOffset lastSavedAtUtc = DateTimeOffset.MinValue;
    private DateTimeOffset nextSaveAttemptAtUtc = DateTimeOffset.MinValue;
    private bool pending;
    private bool unsavedGilChange;
    private bool disposed;

    public BalanceObservationCoordinator(ICurrentBalanceReader reader, IBalanceObservationStore store,
        ICollection<string> warnings)
    {
        this.reader = reader;
        this.store = store;
        this.warnings = warnings;
        Snapshot = GilBalanceCalculator.Normalize(store.Load(warnings), clearLive: true);
    }

    public GilBalanceSnapshot Snapshot { get; private set; }
    public BalanceReadResult? LastRead { get; private set; }

    public ObservationStorageStatus StorageStatus => new(this.store.WritesBlocked,
        this.nextSaveAttemptAtUtc == DateTimeOffset.MinValue ? null : this.nextSaveAttemptAtUtc);

    public void Tick(DateTimeOffset now)
    {
        if (this.disposed || now < this.nextPollAtUtc) return;
        now = now.ToUniversalTime();
        this.nextPollAtUtc = now.Add(PollingInterval);
        BalanceReadResult? read;
        try { read = this.reader.TryRead(now, this.warnings); }
        catch (Exception)
        {
            JsonBalanceObservationStore.Warn(this.warnings, "The current gil balances could not be read.");
            read = null;
        }

        if (read is null || read.Character.CharacterId == 0 || read.Character.Gil is < 0 or > uint.MaxValue)
        {
            LastRead = null;
            if (Snapshot.Characters.Any(character => character.IsLive))
                Snapshot = Snapshot with { Characters = Snapshot.Characters.Select(character => character with { IsLive = false }).ToArray() };
            SavePending(now);
            return;
        }

        LastRead = read;
        var previous = Snapshot.Characters.FirstOrDefault(character => character.CharacterId == read.Character.CharacterId);
        var current = read.Character with
        {
            // A visiting character or a temporarily unloaded FC proxy does not prove an FC change.
            FreeCompanyId = read.Character.FreeCompanyId ?? previous?.FreeCompanyId,
            IncludeInTotals = previous?.IncludeInTotals,
            ObservedAtUtc = now,
            IsLive = true,
        };
        var identityChange = previous is null ||
            previous.FreeCompanyId != current.FreeCompanyId ||
            previous.CharacterName != current.CharacterName || previous.World != current.World ||
            !previous.IsLive;
        this.unsavedGilChange |= previous is not null && previous.Gil != current.Gil;
        var characters = Snapshot.Characters.Where(character => character.CharacterId != current.CharacterId)
            .Select(character => character.IsLive ? character with { IsLive = false } : character)
            .Append(current).OrderBy(character => character.CharacterId).ToArray();
        var chests = Snapshot.Chests;
        if (read.Chest is { } chest && chest.FreeCompanyId != 0 &&
            chest.FreeCompanyId == read.Character.FreeCompanyId && chest.Gil is >= 0 and <= uint.MaxValue)
        {
            var previousChest = chests.FirstOrDefault(candidate => candidate.FreeCompanyId == chest.FreeCompanyId);
            identityChange |= previousChest is null;
            this.unsavedGilChange |= previousChest is not null && previousChest.Gil != chest.Gil;
            chests = chests.Where(candidate => candidate.FreeCompanyId != chest.FreeCompanyId)
                .Append(chest with { ObservedAtUtc = now }).OrderBy(candidate => candidate.FreeCompanyId).ToArray();
        }
        Snapshot = new(characters, chests);
        this.pending = true;
        var sinceLastSave = now - this.lastSavedAtUtc;
        if (identityChange ||
            (this.unsavedGilChange && sinceLastSave >= GilChangeSaveInterval) ||
            sinceLastSave >= TimestampCheckpointInterval ||
            this.nextSaveAttemptAtUtc != DateTimeOffset.MinValue)
            SavePending(now);
    }

    public bool SetWalletIncluded(ulong characterId, bool included)
    {
        if (this.disposed || this.store.WritesBlocked || characterId == 0 ||
            Snapshot.Characters.All(character => character.CharacterId != characterId || character.IncludeInTotals == included))
            return false;
        SaveWallets(Snapshot.Characters.Select(character => character.CharacterId == characterId
            ? character with { IncludeInTotals = included } : character).ToArray());
        return true;
    }

    public bool ForgetCharacter(ulong characterId)
    {
        if (this.disposed || this.store.WritesBlocked || characterId == 0 ||
            Snapshot.Characters.All(character => character.CharacterId != characterId || character.IsLive))
            return false;
        SaveWallets(Snapshot.Characters.Where(character => character.CharacterId != characterId).ToArray());
        return true;
    }

    private void SaveWallets(CharacterGilObservation[] characters)
    {
        Snapshot = Snapshot with { Characters = characters };
        this.pending = true;
        SavePending(DateTimeOffset.UtcNow, force: true);
    }

    public void Dispose()
    {
        if (this.disposed) return;
        SavePending(DateTimeOffset.UtcNow, force: true);
        this.disposed = true;
    }

    private void SavePending(DateTimeOffset now, bool force = false)
    {
        if (!this.pending || this.store.WritesBlocked || (!force && now < this.nextSaveAttemptAtUtc)) return;
        if (this.store.Save(Snapshot, this.warnings))
        {
            this.pending = false;
            this.unsavedGilChange = false;
            this.lastSavedAtUtc = now;
            this.nextSaveAttemptAtUtc = DateTimeOffset.MinValue;
        }
        else this.nextSaveAttemptAtUtc = now.Add(FailedSaveRetryInterval);
    }
}
