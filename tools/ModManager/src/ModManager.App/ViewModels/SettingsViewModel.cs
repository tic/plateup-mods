using System.Collections.ObjectModel;
using System.Globalization;
using ModManager.Core;
using ModManager.Core.Settings;

namespace ModManager.App.ViewModels;

public sealed record ChoiceOption(string Value, string Label);

public sealed class SettingItemViewModel : ObservableObject
{
    private string _raw;
    private readonly string _original;

    public SettingDef Def { get; }

    public string Label => Def.Label;

    public string? Description => Def.Description;

    public bool IsChoice { get; }

    public bool IsText => !IsChoice;

    public List<ChoiceOption> Choices { get; } = [];

    public string Hint { get; }

    public SettingItemViewModel(SettingDef def, string stored)
    {
        Def = def;
        _raw = stored;
        _original = stored;
        IsChoice = def.Type is "bool" or "choice";
        if (def.Type == "bool")
        {
            Choices.Add(new ChoiceOption("False", "Off"));
            Choices.Add(new ChoiceOption("True", "On"));
            // KitchenLib stores "True"/"False"; match case-insensitively so a hand-edited "true" still selects.
            if (bool.TryParse(stored, out bool b))
            {
                _raw = _original = b ? "True" : "False";
            }
        }
        else if (def.Type == "choice")
        {
            foreach (ChoiceDef c in def.Choices ?? [])
            {
                Choices.Add(new ChoiceOption(c.Value.ToString(CultureInfo.InvariantCulture), c.Label));
            }
        }
        if (IsChoice && Choices.All(c => c.Value != _raw))
        {
            // A stored value outside the declared choices is shown as "Custom (n)" and left alone unless changed.
            Choices.Add(new ChoiceOption(_raw, $"Custom ({_raw})"));
        }
        Hint = BuildHint(def);
    }

    public string RawValue
    {
        get => _raw;
        set
        {
            if (Set(ref _raw, value))
            {
                OnPropertyChanged(nameof(Error));
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(IsDirty));
                OnPropertyChanged(nameof(Display));
            }
        }
    }

    public bool IsDirty => _raw != _original;

    public string? Error => IsDirty ? SettingsValidator.Validate(Def, _raw).Error : null;

    public bool HasError => Error is not null;

    public string Display => SettingsValidator.Display(Def, _raw);

    public void ResetTo(string value)
    {
        RawValue = value;
    }

    private static string BuildHint(SettingDef d)
    {
        string unit = d.Unit is null ? "" : " " + d.Unit;
        double scale = d.Scale ?? 1.0;
        string F(double v) => (v * scale).ToString("0.###", CultureInfo.InvariantCulture);
        return d.Type switch
        {
            "int" or "float" when d.Min is { } min && d.Max is { } max => $"{F(min)} to {F(max)}{unit}" + (d.Scale is { } s && s != 1.0 ? $" (stored x{s.ToString("0.###", CultureInfo.InvariantCulture)})" : ""),
            "string" when d.MaxLength is { } n => $"up to {n} characters",
            _ => "",
        };
    }
}

public sealed class SettingGroupViewModel(SettingGroup group, IReadOnlyList<SettingItemViewModel> items) : ObservableObject
{
    public SettingGroup Group { get; } = group;

    public IReadOnlyList<SettingItemViewModel> Items { get; } = items;

    public string Title => Group.Title;

    public string Note => Group.RunLocked ? "applies from the next run (the host's toggles are what a run locks in)" : "";

    public bool HasNote => Group.RunLocked;

    public bool IsDirty => Items.Any(i => i.IsDirty);
}

public sealed record SettingsModEntry(string Id, string Folder, string Name, InstalledMod Installed)
{
    public string Display => $"{Name} {Installed.InformationalVersion}{(Installed.Disabled ? " (disabled)" : "")}";
}

public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Action<Exception> _onError;
    private readonly Action<string> _setStatus;
    private SettingsModEntry? _selected;
    private string _note = "";

    public ObservableCollection<SettingsModEntry> Mods { get; } = [];

    public ObservableCollection<SettingGroupViewModel> Groups { get; } = [];

    public SettingsModEntry? SelectedMod
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                LoadGroups();
            }
        }
    }

    public bool ShowAdvanced
    {
        get => _services.Options.ShowAdvancedSettings;
        set
        {
            _services.Options.ShowAdvancedSettings = value;
            _services.OptionsStore.Save(_services.Options);
            OnPropertyChanged();
            LoadGroups();
        }
    }

    public string Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    public RelayCommand SaveCommand { get; }

    public RelayCommand ResetGroupCommand { get; }

    public RelayCommand ResetAllCommand { get; }

    public SettingsViewModel(AppServices services, Action<Exception> onError, Action<string> setStatus)
    {
        _services = services;
        _onError = onError;
        _setStatus = setStatus;
        SaveCommand = new RelayCommand(Save);
        ResetGroupCommand = new RelayCommand(p => Guard(() => ResetGroup((SettingGroupViewModel)p!)));
        ResetAllCommand = new RelayCommand(() => Guard(ResetAll));
    }

    /// <summary>Re-scans installed mods (and re-reads values). Needs no network: schemas come from the installed DLLs.</summary>
    public void Reload()
    {
        string? keep = SelectedMod?.Folder;
        Mods.Clear();
        if (_services.Game is not null)
        {
            Dictionary<string, KnownMod> known = _services.State.Load().Known.GroupBy(k => k.Folder).ToDictionary(g => g.Key, g => g.First());
            foreach (InstalledMod m in ModScanner.Scan(_services.Game, _services.Paths).OrderBy(m => m.Folder, StringComparer.OrdinalIgnoreCase))
            {
                known.TryGetValue(m.Folder, out KnownMod? k);
                if (k is null && !HasSchema(m))
                {
                    continue; // not one of ours and nothing to edit
                }
                if (k?.Dev == true && !_services.Options.ShowDevMods)
                {
                    continue;
                }
                Mods.Add(new SettingsModEntry(k?.Id ?? "", m.Folder, k?.Name ?? m.Folder, m));
            }
        }
        _selected = Mods.FirstOrDefault(m => m.Folder == keep) ?? Mods.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedMod));
        OnPropertyChanged(nameof(ShowAdvanced));
        LoadGroups();
    }

    private static bool HasSchema(InstalledMod m)
    {
        try
        {
            return PeReader.ReadManifestResource(m.DllPath, Constants.SettingsResourceName) is not null;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    private void LoadGroups()
    {
        Groups.Clear();
        Note = "";
        if (SelectedMod is null)
        {
            Note = _services.Game is null ? "PlateUp was not found." : "No installed mods with settings.";
            return;
        }
        try
        {
            SettingsSchema? schema = SettingsSchema.ReadFromDll(SelectedMod.Installed.DllPath);
            List<SettingGroup> groups;
            if (schema is not null)
            {
                groups = schema.Groups;
            }
            else
            {
                // Older build without the embedded declaration: plain editor, one control per stored key.
                groups = _services.Prefs.FallbackGroups(SelectedMod.Id.Length > 0 ? SelectedMod.Id : SelectedMod.Folder);
                Note = groups.Count == 0
                    ? "This build has no settings declaration and no saved settings yet. Run the game once or update the mod."
                    : "This build predates settings declarations; showing the stored keys as plain values.";
            }
            bool showAdv = _services.Options.ShowAdvancedSettings;
            bool showDev = _services.Options.ShowDevSettings;
            foreach (SettingGroup g in groups)
            {
                Dictionary<string, string> values = _services.Prefs.LoadValues(g);
                List<SettingItemViewModel> items = g.Settings
                    .Where(s => SettingsValidator.IsVisible(s, showAdv, showDev))
                    .Select(s => new SettingItemViewModel(s, values[s.Key]))
                    .ToList();
                if (items.Count > 0)
                {
                    Groups.Add(new SettingGroupViewModel(g, items));
                }
            }
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException or IOException)
        {
            Note = "Could not read settings: " + ex.Message;
        }
    }

    private void Save()
    {
        Guard(() =>
        {
            int saved = 0;
            foreach (SettingGroupViewModel g in Groups.Where(g => g.IsDirty))
            {
                Dictionary<string, string> changes = g.Items.Where(i => i.IsDirty).ToDictionary(i => i.Def.Key, i => i.RawValue);
                _services.SettingsSvc.Save(g.Group, changes);
                saved++;
            }
            LoadGroups();
            _setStatus(saved == 0 ? "Nothing to save." : $"Saved {saved} group(s).");
        });
    }

    private void ResetGroup(SettingGroupViewModel g)
    {
        _services.SettingsSvc.Reset(g.Group);
        LoadGroups();
        _setStatus($"Reset {g.Title} to defaults.");
    }

    private void ResetAll()
    {
        foreach (SettingGroupViewModel g in Groups.ToList())
        {
            _services.SettingsSvc.Reset(g.Group);
        }
        LoadGroups();
        _setStatus("Reset all shown groups to defaults.");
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
}
