namespace SubmarineEtaPlanner.Fuel;

internal sealed class CurrentCharacterFuelReader : ICurrentCharacterFuelReader
{
    private const string ReadFailureWarning =
        "The current character's ceruleum tank count could not be read.";

    private readonly IGameFuelInventoryReader gameReader;
    private readonly Action<Exception, string> logError;
    private bool readFailureLogged;

    public CurrentCharacterFuelReader(
        IGameFuelInventoryReader gameReader,
        Action<Exception, string> logError)
    {
        this.gameReader = gameReader ?? throw new ArgumentNullException(nameof(gameReader));
        this.logError = logError ?? throw new ArgumentNullException(nameof(logError));
    }

    public CharacterFuelObservation? TryRead(
        DateTimeOffset now,
        ICollection<string> warnings)
    {
        ArgumentNullException.ThrowIfNull(warnings);

        try
        {
            var data = this.gameReader.TryRead();
            if (data is null || data.CharacterId == 0 || data.FreeCompanyId == 0)
                return null;

            this.readFailureLogged = false;
            return new CharacterFuelObservation(
                data.CharacterId,
                data.FreeCompanyId,
                data.CharacterName,
                data.World,
                data.CeruleumTanks,
                now.ToUniversalTime(),
                IsLive: true);
        }
        catch (Exception ex)
        {
            if (!this.readFailureLogged)
            {
                this.logError(ex, "Failed to read current character ceruleum stock.");
                this.readFailureLogged = true;
            }
            if (!warnings.Contains(ReadFailureWarning))
                warnings.Add(ReadFailureWarning);
            return null;
        }
    }
}
