using System.Windows;
using VersionSpoof.App.ViewModels;

namespace VersionSpoof.App.Views;

public enum ClosePromptChoice
{
    Cancel = 0,
    MinimizeToTray = 1,
    ExitCompletely = 2
}

public sealed partial class ClosePromptWindow : Window
{
    public ClosePromptWindow(MainViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        InitializeComponent();
    }

    public ClosePromptChoice Choice { get; private set; } = ClosePromptChoice.Cancel;

    public bool RememberChoice => RememberCheckBox.IsChecked == true;

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        Choice = ClosePromptChoice.MinimizeToTray;
        DialogResult = true;
        Close();
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        Choice = ClosePromptChoice.ExitCompletely;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Choice = ClosePromptChoice.Cancel;
        DialogResult = false;
        Close();
    }
}
