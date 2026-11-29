using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using ModManager.Core;
using ModManager.Core.Channels;

namespace ModManager.App.ViewModels;

public sealed class ModRowViewModel : ObservableObject
{
    public CatalogMod? Remote { get; init; }

    public InstalledMod? Local { get; init; }

    public string Id { get; init; } = "";

    public string Name { get; init; } = "";

    public string Folder { get; init; } = "";

    /// <summary>List icon from ModIcons.xaml, keyed by folder, falling back to a generic icon.</summary>
    public System.Windows.Media.ImageSource? Icon =>
        (Application.Current?.TryFindResource($"ModIcon.{Folder}") ?? Application.Current?.TryFindResource("ModIcon.Default"))
            as System.Windows.Media.ImageSource;

    public ModStatus Status { get; init; } = new(ModState.NotInCatalog, "");

    public string InstalledText => Local is null ? "not installed" : Local.InformationalVersion ?? "unknown version";

    public string Marker => Status.State switch
    {
        ModState.UpToDate => "OK",
        ModState.UpdateAvailable => "UP",
        ModState.NotInstalled => "--",
        ModState.Disabled => "OFF",
        _ => "!",
    };

    /// <summary>Text of the main button, or null when there is nothing to do.</summary>
    public string? PrimaryText => Status.State switch
    {
        ModState.NotInstalled => "Install",
        ModState.UpdateAvailable => "Update",
        ModState.DiffersFromChannel => "Switch",
        ModState.OlderAvailable => "Switch (older)",
        ModState.ChangedOutsideManager => "Reinstall",
        ModState.Disabled => "Enable",
        _ => null,
    };

    public bool HasPrimary => PrimaryText is not null;

    public bool IsInstalled => Local is not null;

    public string DisableText => Local?.Disabled == true ? "" : "Disable";

    public bool CanDisable => Local is { Disabled: false };

    public IReadOnlyList<ModRequirement> MissingDependencies { get; init; } = [];

    public string DependencyWarning => MissingDependencies.Count == 0
        ? ""
        : "Needs on the Workshop: " + string.Join(", ", MissingDependencies.Select(r => r.Name ?? r.Workshop.ToString()));

    public bool HasDependencyWarning => MissingDependencies.Count > 0;
}

public sealed class ModsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Action<Exception> _onError;
    private readonly Action<string> _setStatus;
    private Catalog? _catalog;
    private string _summary = "";

    public ObservableCollection<ModRowViewModel> Rows { get; } = [];

    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public string GameLine => _services.Game is null
        ? "PlateUp was not found. Set the game folder on the Options tab."
        : _services.Game.GameDir;

    public AsyncCommand CheckCommand { get; }

    public AsyncCommand UpdateAllCommand { get; }

    public RelayCommand PrimaryCommand { get; }

    public RelayCommand DisableCommand { get; }

    public RelayCommand UninstallCommand { get; }

    public RelayCommand WhatsNewCommand { get; }

    public RelayCommand OpenWorkshopCommand { get; }

    public ModsViewModel(AppServices services, Action<Exception> onError, Action<string> setStatus)
    {
        _services = services;
        _onError = onError;
        _setStatus = setStatus;
        CheckCommand = new AsyncCommand(CheckAsync, onError);
        UpdateAllCommand = new AsyncCommand(UpdateAllAsync, onError, () => Rows.Any(r => r.Status.State == ModState.UpdateAvailable));
        PrimaryCommand = new RelayCommand(p => RunPrimary((ModRowViewModel)p!));
        DisableCommand = new RelayCommand(p => Guard(() => Disable((ModRowViewModel)p!)));
        UninstallCommand = new RelayCommand(p => Guard(() => Uninstall((ModRowViewModel)p!)));
        WhatsNewCommand = new RelayCommand(p => RunWhatsNew((ModRowViewModel)p!));
        OpenWorkshopCommand = new RelayCommand(p =>
            Process.Start(new ProcessStartInfo(Dependencies.WorkshopUrl(((ModRequirement)p!).Workshop)) { UseShellExecute = true }));
    }

    /// <summary>Runs a row action from a button. Async row actions use <see cref="RunPrimary"/> and <see cref="RunWhatsNew"/>.</summary>
    public async void RunPrimary(ModRowViewModel row)
    {
        try
        {
            await ApplyAsync(row);
        }
        catch (Exception ex)
        {
            _onError(ex);
        }
    }

    public async void RunWhatsNew(ModRowViewModel row)
    {
        try
        {
            await ShowWhatsNewAsync(row);
        }
        catch (Exception ex)
        {
            _onError(ex);
        }
    }

    private void Guard(Action a)
    {
        try
        {
            a();
        }
        catch (Exception ex)
        {
            _onError(ex);
        }
    }

    /// <summary>Re-reads the installed DLLs and rebuilds the list from the last catalog (if any).</summary>
    public void ReloadLocal()
    {
        OnPropertyChanged(nameof(GameLine));
        if (_catalog is not null && _catalog.Channel != _services.Options.Channel)
        {
            _catalog = null;
        }
        Rebuild();
    }

    public async Task CheckAsync()
    {
        if (_services.Game is null)
        {
            Rebuild();
            return;
        }
        _setStatus("Checking for updates...");
        _catalog = await _services.CreateChannel().LoadAsync();
        _services.State.Update(s =>
        {
            foreach (CatalogMod m in _catalog.Mods)
            {
                s.Known.RemoveAll(k => k.Id == m.Id);
                s.Known.Add(new KnownMod { Id = m.Id, Folder = m.Folder, Name = m.Name, Dev = m.Dev });
            }
        });
        Rebuild();
        _setStatus($"Checked {_services.Options.Channel} ({Short(_catalog.Reference)}).");
    }

    private static string Short(string reference) => reference.Length > 12 ? reference[..8] : reference;

    private void Rebuild()
    {
        Rows.Clear();
        GameInstall? game = _services.Game;
        List<InstalledMod> installed = game is null ? [] : ModScanner.Scan(game, _services.Paths);
        StateFile state = _services.State.Load();
        ChannelKind channel = _services.Options.Channel;
        HashSet<string> seen = [];

        foreach (CatalogMod remote in _catalog?.Mods ?? [])
        {
            if (remote.Dev && !_services.Options.ShowDevMods)
            {
                continue;
            }
            seen.Add(remote.Folder);
            InstalledMod? local = installed.FirstOrDefault(i => i.Folder == remote.Folder);
            ModStatus status = StatusCalculator.Compute(channel, remote, local, state.Mods.GetValueOrDefault(remote.Id));
            Rows.Add(new ModRowViewModel
            {
                Remote = remote,
                Local = local,
                Id = remote.Id,
                Name = remote.Name,
                Folder = remote.Folder,
                Status = status,
                MissingDependencies = game is null ? [] : Dependencies.Missing(game, remote.Requires),
            });
        }

        // Mods seen in an earlier check that are installed but not offered now (or when offline).
        foreach (KnownMod known in state.Known)
        {
            if (seen.Contains(known.Folder) || (known.Dev && !_services.Options.ShowDevMods))
            {
                continue;
            }
            InstalledMod? local = installed.FirstOrDefault(i => i.Folder == known.Folder);
            if (local is null)
            {
                continue;
            }
            string text = _catalog is null ? (local.Disabled ? "disabled" : "not checked") : "not offered by this channel";
            Rows.Add(new ModRowViewModel
            {
                Local = local,
                Id = known.Id,
                Name = known.Name,
                Folder = known.Folder,
                Status = local.Disabled ? new ModStatus(ModState.Disabled, "disabled") : new ModStatus(ModState.NotInCatalog, text),
            });
        }

        int updates = Rows.Count(r => r.Status.State == ModState.UpdateAvailable);
        Summary = _catalog is null ? "Not checked yet." : updates == 0 ? "Everything is up to date." : $"{updates} update(s) available.";
    }

    private async Task ApplyAsync(ModRowViewModel row)
    {
        ModInstaller installer = _services.Installer ?? throw new InvalidOperationException("PlateUp was not found.");
        if (row.Status.State == ModState.Disabled)
        {
            installer.Enable(row.Folder);
            _setStatus($"Enabled {row.Name}.");
            ReloadLocal();
            return;
        }
        if (row.Remote is null)
        {
            return;
        }
        if (row.Status.State == ModState.OlderAvailable &&
            MessageBox.Show($"Stable has {row.Remote.Version}, which is older than what you have. Switch anyway?", "Switch to older version",
                MessageBoxButton.YesNo) != MessageBoxResult.Yes)
        {
            return;
        }
        _setStatus($"Installing {row.Name}...");
        await installer.InstallAsync(row.Remote, _services.Options.Channel);
        _setStatus($"Installed {row.Name} {row.Remote.Version}.");
        ReloadLocal();
    }

    private async Task UpdateAllAsync()
    {
        ModInstaller installer = _services.Installer ?? throw new InvalidOperationException("PlateUp was not found.");
        foreach (ModRowViewModel row in Rows.Where(r => r.Status.State == ModState.UpdateAvailable && r.Remote is not null).ToList())
        {
            _setStatus($"Updating {row.Name}...");
            await installer.InstallAsync(row.Remote!, _services.Options.Channel);
        }
        _setStatus("Updated all.");
        ReloadLocal();
    }

    private void Disable(ModRowViewModel row)
    {
        _services.Installer?.Disable(row.Folder);
        _setStatus($"Disabled {row.Name}.");
        ReloadLocal();
    }

    private void Uninstall(ModRowViewModel row)
    {
        MessageBoxResult r = MessageBox.Show(
            $"Uninstall {row.Name}?\n\nYes: uninstall and also remove its settings and data.\nNo: uninstall but keep settings and data.",
            "Uninstall", MessageBoxButton.YesNoCancel);
        if (r == MessageBoxResult.Cancel)
        {
            return;
        }
        _services.Installer?.Uninstall(row.Id, row.Folder, removeData: r == MessageBoxResult.Yes);
        _setStatus($"Uninstalled {row.Name}.");
        ReloadLocal();
    }

    private async Task ShowWhatsNewAsync(ModRowViewModel row)
    {
        string? text = null;
        if (row.Remote is not null)
        {
            text = _services.Options.Channel == ChannelKind.Development
                ? await new DevChannel(_services.GitHub).GetUnreleasedNotesAsync(row.Remote)
                : _catalog?.ReleaseNotes;
        }
        MessageBox.Show(string.IsNullOrWhiteSpace(text) ? "No notes available." : text, $"What's new: {row.Name}");
    }
}
