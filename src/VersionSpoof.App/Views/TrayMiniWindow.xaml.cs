using System.Windows;
using VersionSpoof.App.ViewModels;

namespace VersionSpoof.App.Views;

public sealed partial class TrayMiniWindow : Window
{
    public TrayMiniWindow(MainViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        InitializeComponent();
    }

    public event EventHandler? OpenFullWindowRequested;

    public event EventHandler? ExitRequested;

    public void ShowNearTray()
    {
        if (!IsVisible)
        {
            Show();
        }

        UpdateLayout();
        var workArea = SystemParameters.WorkArea;
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : 320;
        Left = Math.Max(workArea.Left + 12, workArea.Right - width - 12);
        Top = Math.Max(workArea.Top + 12, workArea.Bottom - height - 12);
        _ = Activate();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (!IsVisible)
        {
            return;
        }

        Hide();
    }

    private void OnOpenFullClick(object sender, RoutedEventArgs e)
    {
        Hide();
        OpenFullWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        Hide();
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnClosePopupClick(object sender, RoutedEventArgs e)
    {
        Hide();
    }
}
