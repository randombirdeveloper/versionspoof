using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using VersionSpoof.App.Services;
using VersionSpoof.App.ViewModels;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly IThemeService _themeService;
    private readonly IWindowChromeService _windowChromeService;
    private readonly TrayIconService _trayIcon;
    private bool _scrollPending;
    private bool _isExplicitExit;

    public MainWindow(
        MainViewModel viewModel,
        IThemeService themeService,
        IWindowChromeService windowChromeService,
        TrayIconService? trayIcon = null)
    {
        _viewModel = viewModel;
        _themeService = themeService;
        _windowChromeService = windowChromeService;
        _trayIcon = trayIcon ?? new TrayIconService(viewModel.LocalizationService);

        InitializeComponent();
        DataContext = viewModel;

        _trayIcon.UpdateStatus(viewModel.IsGlobalModeEnabled);
        _trayIcon.OpenRequested += OnTrayOpenRequested;
        _trayIcon.ToggleGlobalRequested += OnTrayToggleGlobalRequested;
        _trayIcon.RefreshStatusRequested += OnTrayRefreshStatusRequested;
        _trayIcon.ExitRequested += OnTrayExitRequested;

        viewModel.LogEntries.CollectionChanged += OnLogEntriesChanged;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.LocalizationService.LanguageChanged += OnLanguageChanged;
        _themeService.ThemeChanged += OnThemeChanged;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
        if (Application.Current is not null)
        {
            Application.Current.SessionEnding += OnSessionEnding;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _windowChromeService.ApplyWindowChrome(this, _themeService.CurrentTheme);
    }

    private void OnThemeChanged(object? sender, AppTheme theme)
    {
        _windowChromeService.ApplyWindowChrome(this, theme);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsGlobalModeEnabled))
        {
            _trayIcon.UpdateStatus(_viewModel.IsGlobalModeEnabled);
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        _trayIcon.UpdateStatus(_viewModel.IsGlobalModeEnabled);
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_isExplicitExit && _viewModel.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            _trayIcon.UpdateStatus(_viewModel.IsGlobalModeEnabled);
            _trayIcon.Show();
        }
    }

    private void OnTrayOpenRequested(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            _trayIcon.Hide();
            Show();
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            Activate();
        });
    }

    private void OnTrayToggleGlobalRequested(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            var command = _viewModel.IsGlobalModeEnabled
                ? _viewModel.StopGlobalCommand
                : _viewModel.StartGlobalCommand;
            if (command.CanExecute(null))
            {
                command.Execute(null);
            }
        });
    }

    private void OnTrayRefreshStatusRequested(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            if (_viewModel.RefreshGlobalCommand.CanExecute(null))
            {
                _viewModel.RefreshGlobalCommand.Execute(null);
            }
        });
    }

    private void OnTrayExitRequested(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            _isExplicitExit = true;
            Close();
        });
    }

    private void OnSessionEnding(object? sender, SessionEndingCancelEventArgs e)
    {
        _isExplicitExit = true;
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (Application.Current is not null)
        {
            Application.Current.SessionEnding -= OnSessionEnding;
        }
        Closing -= OnWindowClosing;
        _themeService.ThemeChanged -= OnThemeChanged;
        _viewModel.LogEntries.CollectionChanged -= OnLogEntriesChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.LocalizationService.LanguageChanged -= OnLanguageChanged;
        _trayIcon.OpenRequested -= OnTrayOpenRequested;
        _trayIcon.ToggleGlobalRequested -= OnTrayToggleGlobalRequested;
        _trayIcon.RefreshStatusRequested -= OnTrayRefreshStatusRequested;
        _trayIcon.ExitRequested -= OnTrayExitRequested;
        _trayIcon.Dispose();
    }

    private void OnLogEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || _scrollPending)
        {
            return;
        }

        _scrollPending = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _scrollPending = false;
            if (DiagnosticsListBox.Items.Count > 0)
            {
                DiagnosticsListBox.ScrollIntoView(DiagnosticsListBox.Items[^1]);
            }
        });
    }

    private void OnProfileDetailsClick(object sender, RoutedEventArgs e)
    {
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!IsLoaded || !ProfileDetailsPane.IsVisible)
            {
                return;
            }

            var top = ProfileDetailsPane.TranslatePoint(new Point(0, 0), WorkspaceScrollViewer).Y;
            WorkspaceScrollViewer.ScrollToVerticalOffset(WorkspaceScrollViewer.VerticalOffset + top - ProfileDetailsPane.Margin.Top);
        });
    }

    private void OnExecutableListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { DataContext: ExecutableListEditor editor })
        {
            _ = Dispatcher.BeginInvoke(DispatcherPriority.DataBind, editor.RemoveCommand.RaiseCanExecuteChanged);
        }
    }

    private void OnWorkspaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged)
        {
            return;
        }

        var wide = e.NewSize.Width >= 840;
        WorkspaceGutter.Width = new GridLength(wide ? 28 : 0);
        ProfileColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(ProfilePane, wide ? 2 : 0);
        Grid.SetRow(ProfilePane, 0);
        Grid.SetRow(TargetDropCard, wide ? 0 : 1);
        TargetDropCard.Margin = wide ? new Thickness() : new Thickness(0, 20, 0, 0);
    }

    private void OnTargetCardDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            TargetDropCard.BorderBrush = (Brush)FindResource("AccentPrimaryBrush");
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }

        e.Handled = true;
    }

    private void OnTargetCardDragLeave(object sender, DragEventArgs e)
    {
        TargetDropCard.BorderBrush = Brushes.Transparent;
    }

    private void OnTargetCardDrop(object sender, DragEventArgs e)
    {
        TargetDropCard.BorderBrush = Brushes.Transparent;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0 && DataContext is MainViewModel vm)
        {
            vm.SetTargetFromDrop(files[0]);
        }
    }
}
