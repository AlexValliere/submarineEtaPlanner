using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Style;
using SubmarineEtaPlanner.Parts;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerRuntime;
using SubmarineEtaPlanner.TrackerData;
using SubmarineEtaPlanner.Ui;

namespace SubmarineEtaPlanner.UiPreview;

/// <summary>Owns the ImGui context, fonts and one planner window, and advances frames on demand.</summary>
internal sealed unsafe class PreviewHost : IDisposable
{
    private const float Margin = 0f;
    private readonly PreviewFonts fonts = new();
    private readonly SoftwareRasterizer rasterizer = new();
    private readonly List<GCHandle> pinned = [];
    private readonly PlannerTypography typography;
    private readonly DemoData.PartReader partReader = new();
    private readonly PartObservationCoordinator parts;
    private DateTimeOffset partsClock = DateTimeOffset.UtcNow;
    private bool resize = true;

    internal PreviewHost(string sqpack, string workDirectory, float scale, Vector2 logicalSize, bool verbose)
    {
        Scale = scale;
        LogicalSize = logicalSize;
        PluginServices.Install(this.fonts, verbose);
        var gameData = PluginServices.GameData(sqpack);
        var catalog = new DalamudSubmarineCatalog(gameData, AppContext.BaseDirectory, PluginServices.Log(verbose));
        Data = DemoData.Create(catalog, workDirectory);

        ImGui.CreateContext();
        this.typography = new PlannerTypography(Plugin.PluginInterface.UiBuilder.FontAtlas);
        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.DeltaTime = 1f / 30;
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;
        io.FontGlobalScale = scale;
        StyleModelV1.DalamudStandard.Apply();
        BuildFonts(io, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "XIVLauncher", "dalamudAssets", "dev", "UIRes"));

        var graph = new RouteUnlockGraph(catalog);
        var service = new EtaPlannerService(
            new SubmarineTrackerStateReader(new DalamudSalvageValueCatalog(gameData)),
            new EtaSimulator(new BuildResolver(catalog), graph, new RouteSelector(catalog, graph), catalog),
            catalog, catalog, catalog.MaximumRank);
        Window = new PlannerWindow(this.typography, Data.Configuration, () => { }, service, catalog,
            () => Data.Fuel, () => default, id => Data.Fuel.RemoveAll(item => item.CharacterId == id),
            () => Data.Balances, () => default,
            (id, include) => Data.Balances = Data.Balances with
            {
                Characters = Data.Balances.Characters.Select(item => item.CharacterId == id
                    ? item with { IncludeInTotals = include } : item).ToArray(),
            },
            id => Data.Balances = Data.Balances with
            {
                Characters = Data.Balances.Characters.Where(item => item.CharacterId != id).ToArray(),
            },
            this.parts = new PartObservationCoordinator(this.partReader, new DemoData.PartStore(Data), new List<string>(), _ => DemoData.NewcomerTag),
            () => new SubmarineTrackerDependencyState(TrackerInstalled, TrackerInstalled && TrackerEnabled), _ => { });
    }

    internal DemoData Data { get; }
    internal PlannerWindow Window { get; }
    internal bool TrackerEnabled { get; set; } = true;
    internal bool TrackerInstalled { get; set; } = true;
    internal float Scale { get; }
    internal Vector2 LogicalSize { get; private set; }
    internal int Width => (int)(LogicalSize.X * Scale + Margin * 2);
    internal int Height => (int)(LogicalSize.Y * Scale + Margin * 2);

    /// <summary>Logs a character in, or out again. Its FC stays known, as it would in game.</summary>
    internal void Play(PartObservation? character)
    {
        this.partReader.Playing = character;
        this.parts.Tick(this.partsClock += TimeSpan.FromSeconds(1));
    }

    internal void Resize(Vector2 logicalSize)
    {
        LogicalSize = logicalSize;
        this.resize = true;
    }

    internal void Frame()
    {
        var io = ImGui.GetIO();
        io.DisplaySize = new Vector2(Width, Height);
        ImGui.NewFrame();
        using (PlannerTheme.Push())
        {
            if (this.resize)
            {
                ImGui.SetNextWindowPos(new Vector2(Margin));
                ImGui.SetNextWindowSize(LogicalSize * Scale);
                this.resize = false;
            }
            var open = true;
            if (ImGui.Begin(Window.WindowName, ref open, Window.Flags))
            {
                Window.Draw();
            }
            ImGui.End();
        }
        ImGui.Render();
    }

    /// <summary>Runs frames until the forecast is complete, as a player would after opening the window.</summary>
    internal void Settle(TimeSpan timeout)
    {
        Window.IsOpen = true;
        var deadline = DateTime.UtcNow + timeout;
        do
        {
            Frame();
            Thread.Sleep(5);
        } while (Window.PreviewBusy && DateTime.UtcNow < deadline);
        for (var frame = 0; frame < 4; frame++) Frame();
    }

    internal uint[] Pixels() => this.rasterizer.Render(ImGui.GetDrawData(), Width, Height, 0xFF0D0906);

    internal void Save(string path) => SoftwareRasterizer.SavePng(path, Pixels(), Width, 0, 0, Width, Height);

    internal void MoveMouse(Vector2 position) => ImGui.GetIO().AddMousePosEvent(position.X, position.Y);

    internal void Click(Vector2 position)
    {
        MoveMouse(position);
        Frame();
        ImGui.GetIO().AddMouseButtonEvent(0, true);
        Frame();
        ImGui.GetIO().AddMouseButtonEvent(0, false);
        Frame();
        Frame();
    }

    internal void Wheel(Vector2 position, float amount)
    {
        MoveMouse(position);
        Frame();
        ImGui.GetIO().AddMouseWheelEvent(0, amount);
        Frame();
        Frame();
    }

    /// <summary>Presses keys with keyboard navigation on, as players with a gamepad or keyboard would.</summary>
    internal void Keys(params ImGuiKey[] keys)
    {
        var io = ImGui.GetIO();
        io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
        Frame();
        foreach (var key in keys)
        {
            io.AddKeyEvent(key, true);
            Frame();
            io.AddKeyEvent(key, false);
            Frame();
        }
    }

    internal bool PopupOpen => ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel);

    internal void HideMouse() => ImGui.GetIO().AddMousePosEvent(-float.MaxValue, -float.MaxValue);

    private void BuildFonts(ImGuiIOPtr io, string assets)
    {
        var text = Path.Combine(assets, "NotoSansCJKjp-Medium.otf");
        var body = Add(text, PreviewFonts.DefaultPx, [0x20, 0x24F, 0x370, 0x3FF, 0x2000, 0x2BFF, 0x3000, 0x30FF, 0]);
        this.fonts.Icon = Add(Path.Combine(assets, "FontAwesome710FreeSolid.otf"), PreviewFonts.DefaultPx, [0xE000, 0xF8FF, 0]);
        foreach (var size in this.fonts.Requested.Distinct())
            this.fonts.Built[size] = Add(text, size, [0x20, 0x24F, 0x2000, 0x2BFF, 0]);
        io.FontDefault = body;
        if (!io.Fonts.Build()) throw new InvalidOperationException("ImGui could not build the preview fonts.");
        for (var index = 0; index < io.Fonts.Textures.Size; index++)
        {
            byte* pixels = null;
            int width = 0, height = 0;
            io.Fonts.GetTexDataAsRGBA32(index, &pixels, &width, &height);
            this.rasterizer.SetTexture(index + 1, pixels, width, height);
            io.Fonts.SetTexID(index, new ImTextureID((nint)(index + 1)));
        }

        ImFontPtr Add(string path, float size, ushort[] ranges)
        {
            var pin = GCHandle.Alloc(ranges, GCHandleType.Pinned);
            this.pinned.Add(pin);
            var config = ImGui.ImFontConfig();
            config.PixelSnapH = true;
            config.OversampleH = 1;
            config.OversampleV = 1;
            // Dalamud rasterizes at the scaled size, then restores the logical size under FontGlobalScale.
            var font = io.Fonts.AddFontFromFileTTF(path, size * Scale, config, (ushort*)pin.AddrOfPinnedObject());
            font.Scale = 1f / Scale;
            return font;
        }
    }

    public void Dispose()
    {
        Window.StopRefresh(TimeSpan.FromSeconds(5));
        this.typography.Dispose();
        ImGui.DestroyContext();
        foreach (var pin in this.pinned) pin.Free();
    }
}
