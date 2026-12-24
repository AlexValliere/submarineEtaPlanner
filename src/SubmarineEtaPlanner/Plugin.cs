using Dalamud.IoC;
using Dalamud.Game.Command;
using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using SubmarineEtaPlanner.Fuel;
using SubmarineEtaPlanner.Balances;
using SubmarineEtaPlanner.Parts;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerRuntime;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using SubmarineEtaPlanner.TrackerData;
using SubmarineEtaPlanner.Ui;

namespace SubmarineEtaPlanner;

public sealed class Plugin : IDalamudPlugin
{
#if PLANNER_DEV
    internal const string DisplayName = "Submarine ETA Planner (Dev)";
    private const string CommandName = "/setadev";
    private const bool OpenOnFirstLoad = false;
#else
    internal const string DisplayName = "Submarine ETA Planner";
    private const string CommandName = "/seta";
    private const bool OpenOnFirstLoad = true;
#endif
    internal static readonly string InternalName = typeof(Plugin).Assembly.GetName().Name!;
    // Unloading waits this long for a cancelled calculation so it stops using plugin services.
    private static readonly TimeSpan RefreshStopTimeout = TimeSpan.FromSeconds(2);

    public string Name => DisplayName;

    /// <summary>The release version shown in the window, e.g. "1.2.4", taken from the assembly version.</summary>
    internal static string DisplayVersion { get; } = typeof(Plugin).Assembly.GetName().Version is { } version
        ? $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}"
        : "unknown";

    [PluginService]
    internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    [PluginService]
    internal static IPluginLog Log { get; private set; } = null!;

    [PluginService]
    internal static IDataManager Data { get; private set; } = null!;

    [PluginService]
    internal static ICommandManager CommandManager { get; private set; } = null!;

    [PluginService]
    internal static IChatGui ChatGui { get; private set; } = null!;

    [PluginService]
    internal static IClientState ClientState { get; private set; } = null!;

    [PluginService]
    internal static IPlayerState PlayerState { get; private set; } = null!;

    [PluginService]
    internal static IFramework Framework { get; private set; } = null!;

    [PluginService]
    internal static IGameGui GameGui { get; private set; } = null!;

    private readonly PlannerWindow plannerWindow;
    private readonly PlannerTypography typography;
    private readonly FuelObservationCoordinator fuelObservationCoordinator;
    private readonly BalanceObservationCoordinator balanceObservationCoordinator;
    private readonly PartObservationCoordinator partObservationCoordinator;
    private readonly List<string> fuelObservationWarnings = [];
    private readonly List<string> balanceObservationWarnings = [];
    private readonly List<string> partObservationWarnings = [];
    private readonly Dalamud.Interface.Windowing.WindowSystem windowSystem = new(InternalName);
    private int loggedFuelObservationWarningCount;
    private int loggedBalanceObservationWarningCount;
    private int loggedPartObservationWarningCount;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration { WindowOpen = OpenOnFirstLoad };
        if (Configuration.Migrate())
            SaveConfiguration();

        var fuelObservationPath = Path.Combine(
            PluginInterface.GetPluginConfigDirectory(),
            "workshop-fuel-observations.json");
        var fuelReader = new CurrentCharacterFuelReader(
            new DalamudGameFuelInventoryReader(ClientState, PlayerState, Framework),
            (exception, message) => Log.Error(exception, message));
        this.fuelObservationCoordinator = new FuelObservationCoordinator(
            fuelReader,
            new JsonFuelObservationStore(fuelObservationPath),
            this.fuelObservationWarnings);
        LogFuelObservationWarnings();

        this.balanceObservationCoordinator = new BalanceObservationCoordinator(
            new DalamudBalanceReader(ClientState, PlayerState, Framework, GameGui),
            new JsonBalanceObservationStore(Path.Combine(
                PluginInterface.GetPluginConfigDirectory(), "gil-balances.json")),
            this.balanceObservationWarnings);
        LogBalanceObservationWarnings();

        this.partObservationCoordinator = new PartObservationCoordinator(
            new DalamudPartInventoryReader(ClientState, PlayerState, Framework, GameGui, Data),
            new JsonPartObservationStore(Path.Combine(
                PluginInterface.GetPluginConfigDirectory(), "submarine-parts.json")),
            this.partObservationWarnings,
            fcId => DalamudInventoryAccess.ReadCurrentFcLabel(PlayerState, fcId));
        LogPartObservationWarnings();

        ISubmarineCatalog catalog = new DalamudSubmarineCatalog(Data, PluginInterface.AssemblyLocation.DirectoryName!, Log);
        var stateReader = new SubmarineTrackerStateReader(new DalamudSalvageValueCatalog(Data),
            SubmarineTrackerStateReader.DatabaseBeside(PluginInterface.GetPluginConfigDirectory()));
        var buildResolver = new BuildResolver(catalog);
        var unlockGraph = new RouteUnlockGraph(catalog);
        var routeSelector = new RouteSelector(catalog, unlockGraph);
        var simulator = new EtaSimulator(buildResolver, unlockGraph, routeSelector, catalog);
        var service = new EtaPlannerService(
            stateReader,
            simulator,
            catalog as IRouteSearchDiagnostics,
            catalog as IPlannerDataDiagnostics,
            catalog.MaximumRank);

        this.typography = new PlannerTypography(PluginInterface.UiBuilder.FontAtlas);
        this.plannerWindow = new PlannerWindow(
            this.typography,
            Configuration,
            SaveConfiguration,
            service,
            catalog,
            () => this.fuelObservationCoordinator.Observations,
            () => this.fuelObservationCoordinator.StorageStatus,
            characterId => this.fuelObservationCoordinator.ForgetObservation(characterId),
            () => this.balanceObservationCoordinator.Snapshot,
            () => this.balanceObservationCoordinator.StorageStatus,
            (characterId, included) => this.balanceObservationCoordinator.SetWalletIncluded(characterId, included),
            characterId => this.balanceObservationCoordinator.ForgetCharacter(characterId),
            this.partObservationCoordinator,
            GetSubmarineTrackerState,
            OpenSubmarineTrackerInstaller);
        this.windowSystem.AddWindow(this.plannerWindow);

        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenConfigUi += this.plannerWindow.OpenSettings;
        PluginInterface.UiBuilder.OpenMainUi += this.plannerWindow.OpenResults;
        Framework.Update += OnFrameworkUpdate;
        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = $"Toggle {DisplayName}. Subcommands: settings, refresh, balance-debug, help.",
            ShowInHelp = true,
        });
    }

    internal Configuration Configuration { get; }

    public void Dispose()
    {
        Framework.Update -= OnFrameworkUpdate;
        CommandManager.RemoveHandler(CommandName);
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= this.plannerWindow.OpenSettings;
        PluginInterface.UiBuilder.OpenMainUi -= this.plannerWindow.OpenResults;
        if (!this.plannerWindow.StopRefresh(RefreshStopTimeout))
            Log.Warning("A submarine ETA calculation did not stop within {TimeoutSeconds} s of unloading.",
                RefreshStopTimeout.TotalSeconds);
        this.windowSystem.RemoveAllWindows();
        this.typography.Dispose();
        this.fuelObservationCoordinator.Dispose();
        this.balanceObservationCoordinator.Dispose();
        this.partObservationCoordinator.Dispose();
        LogFuelObservationWarnings();
        LogBalanceObservationWarnings();
        LogPartObservationWarnings();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        try
        {
            this.fuelObservationCoordinator.Tick(DateTimeOffset.UtcNow);
            LogFuelObservationWarnings();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to update locally observed workshop fuel stock.");
        }

        try
        {
            this.balanceObservationCoordinator.Tick(DateTimeOffset.UtcNow);
            LogBalanceObservationWarnings();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to update locally observed gil balances.");
        }

        try
        {
            this.partObservationCoordinator.Tick(DateTimeOffset.UtcNow);
            LogPartObservationWarnings();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to update locally observed submarine parts.");
        }
    }

    private void LogPartObservationWarnings()
    {
        while (this.loggedPartObservationWarningCount < this.partObservationWarnings.Count)
            Log.Warning("{Warning}", this.partObservationWarnings[this.loggedPartObservationWarningCount++]);
    }

    private void LogFuelObservationWarnings()
    {
        while (this.loggedFuelObservationWarningCount < this.fuelObservationWarnings.Count)
        {
            Log.Warning("{Warning}", this.fuelObservationWarnings[this.loggedFuelObservationWarningCount]);
            this.loggedFuelObservationWarningCount++;
        }
    }

    private void LogBalanceObservationWarnings()
    {
        while (this.loggedBalanceObservationWarningCount < this.balanceObservationWarnings.Count)
        {
            Log.Warning("{Warning}", this.balanceObservationWarnings[this.loggedBalanceObservationWarningCount]);
            this.loggedBalanceObservationWarningCount++;
        }
    }

    private void Draw()
    {
        try
        {
            using var theme = PlannerTheme.Push();
            this.windowSystem.Draw();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error while drawing Submarine ETA Planner UI.");
        }
    }

    private void OnCommand(string command, string arguments)
    {
        var subcommand = arguments.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant();
        switch (subcommand)
        {
            case null:
                this.plannerWindow.ToggleDashboard();
                break;
            case "settings":
                this.plannerWindow.OpenSettings();
                break;
            case "refresh":
                this.plannerWindow.OpenAndRefresh();
                break;
            case "balance-debug":
                PrintBalanceDiagnostics();
                break;
            case "help":
                PrintCommandHelp();
                break;
            default:
                ChatGui.PrintError($"Unknown {DisplayName} command: {subcommand}");
                PrintCommandHelp();
                break;
        }
    }

    private static void PrintCommandHelp()
    {
        ChatGui.Print($"{DisplayName} commands:");
        ChatGui.Print($"{CommandName} — Toggle the dashboard");
        ChatGui.Print($"{CommandName} settings — Open simulation settings");
        ChatGui.Print($"{CommandName} refresh — Open the dashboard and refresh the forecast");
        ChatGui.Print($"{CommandName} balance-debug — Show the latest wallet-to-FC association diagnostic");
        ChatGui.Print($"{CommandName} help — Show this help");
    }

    private void PrintBalanceDiagnostics()
    {
        var read = this.balanceObservationCoordinator.LastRead;
        if (read?.Association is not { } association)
        {
            ChatGui.Print($"No current balance diagnostic is available. Wait until fully logged in, then try {CommandName} balance-debug again.");
            return;
        }

        var character = read.Character;
        var recordedFreeCompanyId = this.balanceObservationCoordinator.Snapshot.Characters
            .FirstOrDefault(candidate => candidate.CharacterId == character.CharacterId)?.FreeCompanyId;
        string[] lines =
        [
            $"Balance diagnostic for {character.CharacterName} @ {character.World} "
                + $"({character.ObservedAtUtc:yyyy-MM-dd HH:mm:ss} UTC):",
            .. association.FormatLines(recordedFreeCompanyId),
        ];
        foreach (var line in lines)
        {
            ChatGui.Print(line);
            Log.Information("{BalanceDiagnostic}", line);
        }
    }

    private static SubmarineTrackerDependencyState GetSubmarineTrackerState()
    {
        var tracker = PluginInterface.InstalledPlugins.FirstOrDefault(plugin =>
            plugin.InternalName.Equals("SubmarineTracker", StringComparison.OrdinalIgnoreCase));
        return new SubmarineTrackerDependencyState(tracker is not null, tracker?.IsLoaded == true);
    }

    private static void OpenSubmarineTrackerInstaller(bool installed)
        => PluginInterface.OpenPluginInstallerTo(
            installed ? PluginInstallerOpenKind.InstalledPlugins : PluginInstallerOpenKind.AllPlugins,
            "Submarine Tracker");

    private void SaveConfiguration() => PluginInterface.SavePluginConfig(Configuration);
}
