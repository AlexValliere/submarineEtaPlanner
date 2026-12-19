using System.Text.Json;
using SubmarineEtaPlanner.Fuel;

namespace SubmarineEtaPlanner.Parts;

internal sealed class JsonPartObservationStore(string filePath, IAtomicFileWriter? writer = null) : IPartObservationStore
{
    private const int CurrentVersion = 1;
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };
    private readonly string path = Path.GetFullPath(filePath);
    private readonly IAtomicFileWriter atomicWriter = writer ?? new AtomicFileWriter();

    public bool WritesBlocked { get; private set; }

    public IReadOnlyList<PartObservation> Load(ICollection<string> warnings)
    {
        WritesBlocked = false;
        try
        {
            var file = JsonObservationFile.Read<StoredParts>(this.path, SerializerOptions, CurrentVersion, out var version);
            if (file is not null) return PartObservation.Normalize(file.Sources);
            WritesBlocked = true;
            Warn(warnings, $"Submarine part observations use unsupported version {version}. The file was left unchanged.");
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        catch (JsonException)
        {
            var name = Path.GetFileNameWithoutExtension(this.path);
            var backup = Path.Combine(Path.GetDirectoryName(this.path)!, $"{name}.corrupt-{Guid.NewGuid():N}.json");
            try
            {
                File.Move(this.path, backup);
                Warn(warnings, "Saved submarine part observations could not be loaded. The corrupt file was preserved.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                WritesBlocked = true;
                Warn(warnings, "The corrupt submarine part observation file could not be renamed and will not be overwritten.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            WritesBlocked = true;
            Warn(warnings, "Saved submarine part observations could not be read. The file was left unchanged.");
        }
        return [];
    }

    public bool Save(IReadOnlyList<PartObservation> observations, ICollection<string> warnings)
    {
        if (WritesBlocked) return false;
        try
        {
            var file = new StoredParts(PartObservation.Normalize(observations));
            this.atomicWriter.Write(this.path, stream => JsonSerializer.Serialize(stream, file, SerializerOptions));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Warn(warnings, "Submarine part observations could not be saved. The previous file was preserved.");
            return false;
        }
    }

    internal static void Warn(ICollection<string> warnings, string message)
    {
        if (!warnings.Contains(message)) warnings.Add(message);
    }

    private sealed record StoredParts(IReadOnlyList<PartObservation> Sources, int Version = CurrentVersion);
}
