using System.Collections.Specialized;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using VersionSpoof.App.Services;
using VersionSpoof.App.ViewModels;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.Views;

public partial class MainWindow : Window
{
    private readonly IThemeService _themeService;
    private readonly IWindowChromeService _windowChromeService;
    private bool _scrollPending;

    public MainWindow(
        MainViewModel viewModel,
        IThemeService themeService,
        IWindowChromeService windowChromeService)
    {
        _themeService = themeService;
        _windowChromeService = windowChromeService;

        InitializeComponent();
        DataContext = viewModel;

        viewModel.LogEntries.CollectionChanged += OnLogEntriesChanged;
        _themeService.ThemeChanged += OnThemeChanged;
        Closed += OnWindowClosed;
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

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _themeService.ThemeChanged -= OnThemeChanged;
        if (DataContext is MainViewModel vm)
        {
            vm.LogEntries.CollectionChanged -= OnLogEntriesChanged;
        }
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
        TargetDropCard.BorderBrush = (Brush)FindResource("BorderSubtleBrush");
    }

    private void OnTargetCardDrop(object sender, DragEventArgs e)
    {
        TargetDropCard.BorderBrush = (Brush)FindResource("BorderSubtleBrush");
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0 && DataContext is MainViewModel vm)
        {
            vm.SetTargetFromDrop(files[0]);
        }
    }
}
