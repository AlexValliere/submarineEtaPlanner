using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using SubmarineEtaPlanner.UiPreview;

// Resolve Dalamud's remaining managed dependencies from its own folder.
var dalamud = Environment.GetEnvironmentVariable("DALAMUD_HOME") ?? Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "addon", "Hooks", "dev");
AssemblyLoadContext.Default.Resolving += (context, name) =>
    Path.Combine(dalamud, $"{name.Name}.dll") is var path && File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;

return Preview.Run(args);

internal static class Preview
{
    internal static int Run(string[] args)
    {
        string Option(string name, string fallback)
            => Array.IndexOf(args, $"--{name}") is >= 0 and var at && at + 1 < args.Length ? args[at + 1] : fallback;
        if (args.Length == 0 || args[0] is not ("shots" or "docs" or "serve" or "bench"))
        {
            Console.WriteLine("""
                UiPreview shots [--out DIR] [--only TEXT]   Save a PNG of every scene.
                UiPreview docs  [--out DIR]                 Recreate the pictures of the README and user guide.
                UiPreview serve [--port 5178]               Drive the live window from a browser.
                UiPreview bench [--only TEXT]               Time each scene and count what a frame allocates.
                Options: --scale 1.5  --size 1040x700  --culture en-US  --game PATH\game\sqpack  --verbose true  --stretch 1
                """);
            return 1;
        }

        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = new CultureInfo(Option("culture", "en-US"));
        var size = Option("size", "1040x700").Split('x').Select(float.Parse).ToArray();
        var sqpack = Option("game", FindSqpack());
        DemoData.Stretch = double.Parse(Option("stretch", "1"), CultureInfo.InvariantCulture);
        var work = Path.Combine(Path.GetTempPath(), $"seta-ui-preview-{Environment.ProcessId}");
        try
        {
            using var host = new PreviewHost(sqpack, work, float.Parse(Option("scale", "1.5"), CultureInfo.InvariantCulture),
                new Vector2(size[0], size[1]), bool.Parse(Option("verbose", "false")));
            host.Settle(TimeSpan.FromMinutes(3));
            if (args[0] == "serve") LiveServer.Run(host, int.Parse(Option("port", Environment.GetEnvironmentVariable("PORT") ?? "5178")));
            else if (args[0] == "bench") Scenes.Measure(host, Option("only", ""));
            else if (args[0] == "docs") Scenes.SavePictures(host, Path.GetFullPath(Option("out", "docs/images")));
            else Scenes.Save(host, Path.GetFullPath(Option("out", "artifacts/ui-preview")), Option("only", ""));
            return 0;
        }
        finally
        {
            System.Data.SQLite.SQLiteConnection.ClearAllPools();
            try { Directory.Delete(work, true); } catch (IOException) { }
        }
    }

    private static string FindSqpack()
    {
        var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "launcherConfigV3.json");
        var game = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(config))["GamePath"]?.ToString()
            ?? throw new InvalidOperationException("XIVLauncher has no game path. Pass --game PATH\\game\\sqpack.");
        return Path.Combine(game, "game", "sqpack");
    }
}
