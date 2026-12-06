using System.Windows;
using VersionSpoof.App.Composition;
using VersionSpoof.App.Views;

namespace VersionSpoof.App;

public partial class App : Application
{
    private readonly AppBootstrapper _bootstrapper;

    public App(AppBootstrapper bootstrapper)
    {
        _bootstrapper = bootstrapper;
        InitializeComponent();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var mainViewModel = _bootstrapper.CreateMainViewModel();
        var window = new MainWindow(
            mainViewModel,
            _bootstrapper.ThemeService,
            _bootstrapper.WindowChromeService);
        MainWindow = window;
        window.Show();
    }
}
