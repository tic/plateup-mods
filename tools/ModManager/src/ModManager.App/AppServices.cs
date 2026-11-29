using Microsoft.Win32;
using ModManager.Core;
using ModManager.Core.Backups;
using ModManager.Core.Channels;
using ModManager.Core.Settings;

namespace ModManager.App;

/// <summary>Wires the Core services together from the saved options. Call <see cref="Reconfigure"/> after options change.</summary>
public sealed class AppServices
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    public ManagerPaths Paths { get; } = ManagerPaths.Default();

    public OptionsStore OptionsStore { get; }

    public StateStore State { get; }

    public ManagerOptions Options { get; }

    public GitHubClient GitHub { get; }

    public IGameProcessCheck Process { get; } = new SystemGameProcessCheck();

    public string DataDir { get; } = GameLocator.DefaultDataDir(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    public GameInstall? Game { get; private set; }

    public BackupService Backups { get; private set; } = null!;

    public ModInstaller? Installer { get; private set; }

    public PreferencesStore Prefs { get; }

    public SettingsService SettingsSvc { get; }

    public AppServices()
    {
        Directory.CreateDirectory(Paths.DataDir);
        OptionsStore = new OptionsStore(Paths.OptionsPath);
        Options = OptionsStore.Load();
        State = new StateStore(Paths.StatePath);
        GitHub = new GitHubClient(Http, new FileEtagStore(Paths.EtagCachePath));
        Prefs = new PreferencesStore(DataDir);
        SettingsSvc = new SettingsService(Prefs, Process);
        Reconfigure();
    }

    public string BackupFolder => string.IsNullOrWhiteSpace(Options.BackupFolder) ? ManagerPaths.DefaultBackupDir() : Options.BackupFolder;

    public void Reconfigure()
    {
        Game = FindGame();
        Backups = new BackupService(
            BackupFolder,
            DataDir,
            Process,
            () => Game is null ? [] : ModScanner.Scan(Game, Paths),
            () => Game is null ? null : GameLocator.ReadBuildId(Game));
        Installer = Game is null ? null : new ModInstaller(Game, Paths, State, Process, GitHub, Backups);
    }

    public IChannel CreateChannel() => Options.Channel == ChannelKind.Development ? new DevChannel(GitHub) : new StableChannel(GitHub);

    private GameInstall? FindGame()
    {
        if (!string.IsNullOrWhiteSpace(Options.GameFolder))
        {
            GameInstall configured = new(Options.GameFolder);
            if (configured.IsValid)
            {
                return configured;
            }
        }
        List<string> roots = [];
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string steamPath)
            {
                roots.Add(steamPath.Replace('/', Path.DirectorySeparatorChar));
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
            // Fall through to the default locations.
        }
        roots.AddRange(GameLocator.DefaultSteamRoots());
        return GameLocator.Locate(roots);
    }
}
