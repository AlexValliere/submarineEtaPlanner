using System.Text.Json;

namespace SubmarineEtaPlanner;

internal static class JsonObservationFile
{
    // A newer file can change the shape of the observations. Only bind the
    // payload after checking its version, so it cannot be mistaken for corruption.
    public static T? Read<T>(string path, JsonSerializerOptions options, int supportedVersion, out int version)
        where T : class
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("The observation file did not contain a JSON object.");

        // Files without an explicit version use the original schema.
        version = root.TryGetProperty("Version", out var value) ? value.Deserialize<int>() : 1;
        if (version != supportedVersion) return null;
        return root.Deserialize<T>(options) ?? throw new JsonException("The observation file was empty.");
    }
}
