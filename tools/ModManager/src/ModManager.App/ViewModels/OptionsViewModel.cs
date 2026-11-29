using Microsoft.Win32;
using ModManager.Core;

namespace ModManager.App.ViewModels;

public sealed class OptionsViewModel : ObservableObject
{
    private readonly AppServices _services;

    /// <summary>Raised after any option is saved. The argument is true when the channel or a folder changed.</summary>
    public event Action<bool>? Changed;

    public ChannelKind[] Channels { get; } = [ChannelKind.Stable, ChannelKind.Development];

    public ChannelKind Channel
    {
        get => _services.Options.Channel;
        set
        {
            if (_services.Options.Channel != value)
            {
                _services.Options.Channel = value;
                Commit(reconfigure: true);
            }
        }
    }

    public string GameFolder
    {
        get => _services.Game?.GameDir ?? _services.Options.GameFolder ?? "";
        set
        {
            _services.Options.GameFolder = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            Commit(reconfigure: true);
        }
    }

    public string GameFolderStatus => _services.Game is null ? "PlateUp.exe not found in this folder" : "Found PlateUp.exe";

    public string BackupFolder
    {
        get => _services.BackupFolder;
        set
        {
            _services.Options.BackupFolder = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            Commit(reconfigure: true);
        }
    }

    public bool ShowDevMods
    {
        get => _services.Options.ShowDevMods;
        set
        {
            _services.Options.ShowDevMods = value;
            Commit(reconfigure: false);
        }
    }

    public bool ShowDevSettings
    {
        get => _services.Options.ShowDevSettings;
        set
        {
            _services.Options.ShowDevSettings = value;
            Commit(reconfigure: false);
        }
    }

    public bool CheckForUpdatesOnStartup
    {
        get => _services.Options.CheckForUpdatesOnStartup;
        set
        {
            _services.Options.CheckForUpdatesOnStartup = value;
            Commit(reconfigure: false);
        }
    }

    public RelayCommand BrowseGameCommand { get; }

    public RelayCommand BrowseBackupCommand { get; }

    public OptionsViewModel(AppServices services)
    {
        _services = services;
        BrowseGameCommand = new RelayCommand(() => Browse(GameFolder, v => GameFolder = v));
        BrowseBackupCommand = new RelayCommand(() => Browse(BackupFolder, v => BackupFolder = v));
    }

    private static void Browse(string current, Action<string> apply)
    {
        OpenFolderDialog dlg = new() { InitialDirectory = current };
        if (dlg.ShowDialog() == true)
        {
            apply(dlg.FolderName);
        }
    }

    private void Commit(bool reconfigure)
    {
        _services.OptionsStore.Save(_services.Options);
        if (reconfigure)
        {
            _services.Reconfigure();
        }
        OnPropertyChanged(string.Empty);
        Changed?.Invoke(reconfigure);
    }
}
