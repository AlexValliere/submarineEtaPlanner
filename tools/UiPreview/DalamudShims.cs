using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lumina.Excel;

namespace SubmarineEtaPlanner.UiPreview
{
    /// <summary>Implements only the Dalamud members the planner window uses. Any other call fails loudly.</summary>
    internal class Stub : DispatchProxy
    {
        private Dictionary<string, Func<MethodInfo, object?[], object?>> members = [];

        internal static T Of<T>(Dictionary<string, Func<MethodInfo, object?[], object?>> members) where T : class
        {
            var proxy = Create<T, Stub>();
            ((Stub)(object)proxy).members = members;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (this.members.TryGetValue(method!.Name, out var member)) return member(method, args ?? []);
            if (method.Name.StartsWith("add_") || method.Name.StartsWith("remove_") || method.Name == "Dispose") return null;
            throw new NotSupportedException($"The UI preview does not implement {method.DeclaringType?.Name}.{method.Name}.");
        }
    }

    internal sealed class FontScope(ImFontPtr font) : IDisposable
    {
        internal static FontScope Push(ImFontPtr font)
        {
            ImGui.PushFont(font);
            return new FontScope(font);
        }

        public void Dispose() => ImGui.PopFont();
    }

    /// <summary>Records the sizes the plugin requests, then serves the fonts built from them.</summary>
    internal sealed class PreviewFonts
    {
        internal const float DefaultPx = 17f; // Dalamud's 12.75 pt default.
        internal readonly List<float> Requested = [];
        internal readonly Dictionary<float, ImFontPtr> Built = [];
        internal ImFontPtr Icon;

        internal IFontHandle IconHandle => Handle(() => this.Icon);

        internal IFontAtlas Atlas => Stub.Of<IFontAtlas>(new()
        {
            [nameof(IFontAtlas.NewDelegateFontHandle)] = (_, args) =>
            {
                var size = DefaultPx;
                var toolkit = Stub.Of<IFontAtlasBuildToolkitPreBuild>(new()
                {
                    ["get_BuildStep"] = (_, _) => FontAtlasBuildStep.PreBuild,
                    [nameof(IFontAtlasBuildToolkitPreBuild.AddDalamudDefaultFont)] = (_, font) =>
                    {
                        var requested = (float)font[0]!;
                        size = requested < 0 ? -requested * DefaultPx : requested;
                        return default(ImFontPtr);
                    },
                    ["set_Font"] = (_, _) => null,
                });
                ((FontAtlasBuildStepDelegate)args[0]!)(toolkit);
                this.Requested.Add(size);
                return Handle(() => this.Built[size]);
            },
        });

        private static IFontHandle Handle(Func<ImFontPtr> font) => Stub.Of<IFontHandle>(new()
        {
            [nameof(IFontHandle.Push)] = (_, _) => FontScope.Push(font()),
            ["get_Available"] = (_, _) => true,
        });
    }

    internal static class PluginServices
    {
        internal static void Install(PreviewFonts fonts, bool verbose)
        {
            var builder = Stub.Of<IUiBuilder>(new()
            {
                ["get_IconFontHandle"] = (_, _) => fonts.IconHandle,
                ["get_FontAtlas"] = (_, _) => fonts.Atlas,
            });
            Set("PluginInterface", Stub.Of<IDalamudPluginInterface>(new() { ["get_UiBuilder"] = (_, _) => builder }));
            Set("Log", Log(verbose));

            static void Set(string name, object value)
                => typeof(Plugin).GetProperty(name, BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, value);
        }

        internal static IPluginLog Log(bool verbose)
        {
            var members = new Dictionary<string, Func<MethodInfo, object?[], object?>>();
            foreach (var level in new[] { "Verbose", "Debug", "Information", "Info", "Warning", "Error", "Fatal" })
                members[level] = (_, args) =>
                {
                    if (verbose || level is "Error" or "Fatal")
                        Console.Error.WriteLine($"[{level}] " + string.Join(" | ", args.Select(arg => arg is object[] list
                            ? string.Join(", ", list) : arg?.ToString())));
                    return null;
                };
            return Stub.Of<IPluginLog>(members);
        }

        internal static IDataManager GameData(string sqpack) => new GameSheets(
            new Lumina.GameData(sqpack, new Lumina.LuminaOptions { PanicOnSheetChecksumMismatch = false }));
    }

    /// <summary>Reads the installed game's sheets directly. A dispatch proxy would lose the generic constraints.</summary>
    internal sealed class GameSheets(Lumina.GameData data) : IDataManager
    {
        public ClientLanguage Language => ClientLanguage.English;
        public Lumina.GameData GameData => data;
        public ExcelModule Excel => data.Excel;
        public bool HasModifiedGameDataFiles => false;
        public ExcelSheet<T> GetExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelRow<T>
            => data.Excel.GetSheet<T>(Lumina.Data.Language.English, name);
        public SubrowExcelSheet<T> GetSubrowExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelSubrow<T>
            => data.Excel.GetSubrowSheet<T>(Lumina.Data.Language.English, name);
        public Lumina.Data.FileResource? GetFile(string path) => data.GetFile(path);
        public T? GetFile<T>(string path) where T : Lumina.Data.FileResource => data.GetFile<T>(path);
        public Task<T> GetFileAsync<T>(string path, CancellationToken cancellationToken) where T : Lumina.Data.FileResource
            => Task.FromResult(data.GetFile<T>(path)!);
        public bool FileExists(string path) => data.FileExists(path);
    }
}

// The real helper takes its icon font from a running Dalamud. This keeps the same geometry and
// wins name lookup over `using Dalamud.Interface.Components`, so the plugin sources stay unmodified.
namespace SubmarineEtaPlanner.Ui
{
    internal static class ImGuiComponents
    {
        internal static bool IconButton(string id, FontAwesomeIcon icon)
        {
            using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
                return ImGui.Button($"{icon.ToIconString()}##{id}");
        }

        internal static bool IconButtonWithText(FontAwesomeIcon icon, string text, Vector2 size)
        {
            Vector2 iconSize;
            using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
                iconSize = ImGui.CalcTextSize(icon.ToIconString());
            var label = text.Contains("##") ? text[..text.IndexOf("##", StringComparison.Ordinal)] : text;
            var padding = ImGui.GetStyle().FramePadding;
            var gap = 3 * ImGuiHelpers.GlobalScale;
            var cursor = ImGui.GetCursorScreenPos();
            ImGui.PushID(text);
            var width = size.X != 0 ? size.X : iconSize.X + ImGui.CalcTextSize(label).X + padding.X * 2 + gap;
            var clicked = ImGui.Button(string.Empty, new Vector2(width, size.Y != 0 ? size.Y : ImGui.GetFrameHeight()));
            ImGui.PopID();
            var draw = ImGui.GetWindowDrawList();
            var color = ImGui.GetColorU32(ImGuiCol.Text);
            using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
                draw.AddText(cursor + padding, color, icon.ToIconString());
            draw.AddText(new Vector2(cursor.X + padding.X + iconSize.X + gap, cursor.Y + padding.Y), color, label);
            return clicked;
        }
    }
}
