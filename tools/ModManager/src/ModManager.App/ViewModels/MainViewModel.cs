using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using ModManager.Core;
using ModManager.Core.Channels;

namespace ModManager.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly AppServices _services;
    private string _status = "";
    private bool _gameRunning;
    private SelfUpdateInfo? _update;

    public OptionsViewModel Options { get; }

    public ModsViewModel Mods { get; }

    public SettingsViewModel Settings { get; }

    public BackupsViewModel Backups { get; }

    public AsyncCommand UpdateSelfCommand { get; }

    public string Title { get; } = $"PlateUp Mod Manager {SelfUpdater.CurrentVersion().Precedence}";

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    public bool GameRunning
    {
        get => _gameRunning;
        private set
        {
            if (Set(ref _gameRunning, value))
            {
                OnPropertyChanged(nameof(GameRunningText));
            }
        }
    }

    public string GameRunningText => GameRunning ? "PlateUp: running (changes are blocked)" : "PlateUp: not running";

    public SelfUpdateInfo? PendingUpdate
    {
        get => _update;
        private set
        {
            if (Set(ref _update, value))
            {
                OnPropertyChanged(nameof(UpdateBanner));
                OnPropertyChanged(nameof(HasUpdate));
            }
        }
    }

    public bool HasUpdate => PendingUpdate is not null;

    public string UpdateBanner => PendingUpdate is null ? "" : $"Mod Manager {PendingUpdate.Latest.Precedence} is available (you have {PendingUpdate.Current.Precedence}).";

    public MainViewModel(AppServices services)
    {
        _services = services;
        Options = new OptionsViewModel(services);
        Mods = new ModsViewModel(services, ReportError, SetStatus);
        Settings = new SettingsViewModel(services, ReportError, SetStatus);
        Backups = new BackupsViewModel(services, ReportError, SetStatus);
        UpdateSelfCommand = new AsyncCommand(ApplySelfUpdateAsync, ReportError);
        Options.Changed += OnOptionsChanged;

        DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => GameRunning = services.Process.IsRunning();
        timer.Start();
        GameRunning = services.Process.IsRunning();
    }

    public async Task StartAsync()
    {
        Mods.ReloadLocal();
        Settings.Reload();
        Backups.Reload();
        if (_services.Options.CheckForUpdatesOnStartup)
        {
            await Mods.CheckAsync();
            await CheckSelfUpdateAsync();
        }
    }

    private async void OnOptionsChanged(bool channelOrGameChanged)
    {
        Mods.ReloadLocal();
        Settings.Reload();
        Backups.Reload();
        if (channelOrGameChanged)
        {
            try
            {
                await Mods.CheckAsync();
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
        }
    }

    /// <summary>The manager always updates from Stable, whatever the mod channel.</summary>
    private async Task CheckSelfUpdateAsync()
    {
        try
        {
            Catalog stable = await new StableChannel(_services.GitHub).LoadAsync();
            PendingUpdate = SelfUpdater.Check(stable, SelfUpdater.CurrentVersion());
        }
        catch (Exception ex) when (ex is HttpRequestException or GitHubRateLimitException or InvalidDataException or TaskCanceledException)
        {
            // Self-update is best effort; the Mods tab shows its own error if the check fails.
        }
    }

    private async Task ApplySelfUpdateAsync()
    {
        if (PendingUpdate is null)
        {
            return;
        }
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot find the running exe.");
        if (!exe.EndsWith(Constants.ManagerAssetName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Self-update only works from the published PlateUpModManager.exe.");
        }
        Status = $"Downloading Mod Manager {PendingUpdate.Latest.Precedence}...";
        string started = await new SelfUpdater(_services.GitHub).ApplyAsync(PendingUpdate, exe);
        Process.Start(new ProcessStartInfo(started) { UseShellExecute = true });
        Application.Current.Shutdown();
    }

    private void SetStatus(string message) => Status = message;

    private void ReportError(Exception ex)
    {
        Status = ex switch
        {
            GameRunningException => ex.Message,
            GitHubRateLimitException => ex.Message + " Try again later.",
            HttpRequestException => "Network problem: " + ex.Message,
            _ => ex.Message,
        };
    }
}
