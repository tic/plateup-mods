using System.Windows;
using System.Windows.Controls;
using ModManager.App.ViewModels;

namespace ModManager.App.Views;

public partial class OptionsView : UserControl
{
    public OptionsView() => InitializeComponent();

    // Folder boxes commit when they lose focus, so half-typed paths never trigger a rescan.
    private void GameFolder_LostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is OptionsViewModel vm && GameBox.Text != vm.GameFolder)
        {
            vm.GameFolder = GameBox.Text;
        }
    }

    private void BackupFolder_LostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is OptionsViewModel vm && BackupBox.Text != vm.BackupFolder)
        {
            vm.BackupFolder = BackupBox.Text;
        }
    }
}
