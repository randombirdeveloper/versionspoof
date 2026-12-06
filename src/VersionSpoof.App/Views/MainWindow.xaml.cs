using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using VersionSpoof.App.ViewModels;

namespace VersionSpoof.App.Views;

public partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var useDark = 1;
        if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int)) != 0)
        {
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref useDark, sizeof(int));
        }
    }

    private void OnBrowseTargetClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Executable Files (*.exe)|*.exe|All Files (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true && DataContext is MainViewModel vm)
        {
            vm.SetTargetFromDrop(dialog.FileName);
        }
    }

    private void OnBrowseWorkDirClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) == true && DataContext is MainViewModel vm)
        {
            vm.WorkingDirectory = dialog.FolderName;
        }
    }

    private void OnTargetCardDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            TargetDropCard.BorderBrush = (Brush)FindResource("AccentBlueBrush");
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

    private void OnDiagnosticsTextChanged(object sender, TextChangedEventArgs e)
    {
        DiagnosticsTextBox.ScrollToEnd();
    }
}
