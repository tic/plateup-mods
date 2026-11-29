using System.Windows;
using ModManager.App.ViewModels;
using ModManager.Core;

namespace ModManager.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "PlateUp Mod Manager", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        // Remove the PlateUpModManager.old.exe left by the previous self-update.
        if (Environment.ProcessPath is { } exe)
        {
            SelfUpdater.CleanupOld(exe);
        }

        AppServices services = new();
        MainViewModel vm = new(services);
        MainWindow window = new() { DataContext = vm };
        window.Show();
        try
        {
            await vm.StartAsync();
        }
        catch (Exception ex)
        {
            vm.Status = ex.Message;
        }
    }
}
