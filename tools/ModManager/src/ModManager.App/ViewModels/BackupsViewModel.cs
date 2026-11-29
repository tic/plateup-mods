using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using ModManager.Core;
using ModManager.Core.Backups;

namespace ModManager.App.ViewModels;

public sealed class CategoryOption(BackupCategory category) : ObservableObject
{
    private bool _checked = true;

    public BackupCategory Category { get; } = category;

    public string Name => BackupCategories.Display(Category);

    public bool IsChecked
    {
        get => _checked;
        set => Set(ref _checked, value);
    }
}

public sealed class BackupRowViewModel(BackupEntry entry)
{
    public BackupEntry Entry { get; } = entry;

    public string Time => Entry.Meta.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string Kind => Entry.Meta.Kind;

    public string Description => string.IsNullOrWhiteSpace(Entry.Meta.Label)
        ? (Entry.Meta.Kind == "auto" ? "auto: " : "") + Entry.Meta.Reason
        : $"{Entry.Meta.Reason}  \"{Entry.Meta.Label}\"";

    public string Size => $"{Entry.SizeBytes / 1024.0 / 1024.0:0.0} MB";
}

public sealed class BackupsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Action<Exception> _onError;
    private readonly Action<string> _setStatus;
    private string _label = "";

    public ObservableCollection<CategoryOption> Categories { get; } = [];

    public ObservableCollection<BackupRowViewModel> Backups { get; } = [];

    public string Label
    {
        get => _label;
        set => Set(ref _label, value);
    }

    public string FolderText => "Backups folder: " + _services.BackupFolder;

    public RelayCommand BackupNowCommand { get; }

    public RelayCommand RestoreCommand { get; }

    public RelayCommand OpenFolderCommand { get; }

    public BackupsViewModel(AppServices services, Action<Exception> onError, Action<string> setStatus)
    {
        _services = services;
        _onError = onError;
        _setStatus = setStatus;
        foreach (BackupCategory c in BackupCategories.All)
        {
            Categories.Add(new CategoryOption(c));
        }
        BackupNowCommand = new RelayCommand(() => Guard(BackupNow));
        RestoreCommand = new RelayCommand(p => Guard(() => Restore((BackupRowViewModel)p!)));
        OpenFolderCommand = new RelayCommand(() =>
        {
            Directory.CreateDirectory(_services.BackupFolder);
            Process.Start(new ProcessStartInfo(_services.BackupFolder) { UseShellExecute = true });
        });
    }

    public void Reload()
    {
        OnPropertyChanged(nameof(FolderText));
        Backups.Clear();
        foreach (BackupEntry e in _services.Backups.List())
        {
            Backups.Add(new BackupRowViewModel(e));
        }
    }

    private void BackupNow()
    {
        List<BackupCategory> chosen = Categories.Where(c => c.IsChecked).Select(c => c.Category).ToList();
        if (chosen.Count == 0)
        {
            _setStatus("Tick at least one category to back up.");
            return;
        }
        string? label = string.IsNullOrWhiteSpace(Label) ? null : Label.Trim();
        BackupEntry b = _services.Backups.Create("manual", auto: false, label, chosen);
        Label = "";
        Reload();
        _setStatus(_services.Process.IsRunning()
            ? $"Backed up (PlateUp is running, so files may be mid-write): {Path.GetFileName(b.Path)}"
            : $"Backed up: {Path.GetFileName(b.Path)}");
    }

    private void Restore(BackupRowViewModel row)
    {
        if (_services.Process.IsRunning())
        {
            throw new GameRunningException();
        }
        List<string> notes = _services.Game is null
            ? []
            : BackupService.DescribeModDifferences(row.Entry.Meta, ModScanner.Scan(_services.Game, _services.Paths));
        List<BackupCategory>? chosen = AskCategories(row, notes);
        if (chosen is null || chosen.Count == 0)
        {
            return;
        }
        RestoreResult r = _services.Backups.Restore(row.Entry.Path, chosen);
        Reload();
        _setStatus($"Restored {string.Join(", ", r.Restored.Select(BackupCategories.Display))}. {r.CloudNote}");
    }

    /// <summary>A small modal dialog built in code: which categories of this backup to restore.</summary>
    private static List<BackupCategory>? AskCategories(BackupRowViewModel row, List<string> notes)
    {
        List<(BackupCategory Cat, CheckBox Box)> boxes = [];
        StackPanel panel = new() { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = $"Restore from {row.Time} ({row.Description})", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock
        {
            Text = "Each ticked category's folder is replaced completely. An automatic backup of everything is taken first.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 8),
        });
        foreach (BackupCategory c in BackupCategories.All.Where(c => row.Entry.Meta.Categories.Contains(c.ToString())))
        {
            CheckBox cb = new() { Content = BackupCategories.Display(c), IsChecked = true, Margin = new Thickness(0, 2, 0, 2) };
            boxes.Add((c, cb));
            panel.Children.Add(cb);
        }
        foreach (string n in notes)
        {
            panel.Children.Add(new TextBlock { Text = "Note: " + n, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
        }
        Window win = new()
        {
            Title = "Restore backup",
            SizeToContent = SizeToContent.WidthAndHeight,
            MaxWidth = 520,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current.MainWindow,
            ResizeMode = ResizeMode.NoResize,
        };
        Button ok = new() { Content = "Restore", IsDefault = true, Width = 80, Margin = new Thickness(0, 12, 8, 0) };
        Button cancel = new() { Content = "Cancel", IsCancel = true, Width = 80, Margin = new Thickness(0, 12, 0, 0) };
        ok.Click += (_, _) => win.DialogResult = true;
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        win.Content = panel;
        return win.ShowDialog() == true
            ? boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Cat).ToList()
            : null;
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
