using VersionSpoof.App.Cli;
using VersionSpoof.App.Services;
using VersionSpoof.App.ViewModels;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Services;
using VersionSpoof.Infrastructure.Services;

namespace VersionSpoof.App.Composition;

public sealed class AppBootstrapper
{
    public IFileSystem FileSystem { get; }
    public IProfileRepository ProfileRepository { get; }
    public ISettingsRepository SettingsRepository { get; }
    public ILocalizationService LocalizationService { get; }
    public IPresetCatalog PresetCatalog { get; }
    public IProfileValidator ProfileValidator { get; }
    public ICliParser CliParser { get; }
    public ICliCommandFormatter CliCommandFormatter { get; }
    public IGlobalSpoofController GlobalController { get; } = new ElevatedGlobalController();
    public IShellContextMenuService ShellContextMenuService { get; }
    public ISystemCleanupService SystemCleanupService { get; }
    public IGlobalStatusReader GlobalStatusReader { get; }
    public IAppCompatLayerService AppCompatLayerService { get; }
    public ISpoofLauncher SpoofLauncher { get; }
    public IProbePayloadEvaluator ProbePayloadEvaluator { get; }
    public IVerificationService VerificationService { get; }
    public IDialogService DialogService { get; }
    public IClipboardService ClipboardService { get; }
    public IThemeService ThemeService { get; }
    public IWindowChromeService WindowChromeService { get; }
    public IDiagnosticsLogService DiagnosticsLogService { get; }
    public CliRunner CliRunner { get; }

    public AppBootstrapper()
    {
        FileSystem = new PhysicalFileSystem();
        var repository = new JsonProfileRepository();
        ProfileRepository = repository;
        SettingsRepository = repository;

        var settings = SettingsRepository.LoadSettings();

        LocalizationService = new JsonLocalizationService(preferredLanguage: settings.LanguageCode);
        PresetCatalog = new BuiltInPresetCatalog();
        ProfileValidator = new ProfileValidator(FileSystem, PresetCatalog);
        CliParser = new CliArgumentParser();
        CliCommandFormatter = new CliCommandFormatter(PresetCatalog);
        SpoofLauncher = new NativeSpoofLauncher(LocalizationService);
        ProbePayloadEvaluator = new ProbePayloadEvaluator(LocalizationService);
        VerificationService = new LiveVerificationService(SpoofLauncher, LocalizationService, ProbePayloadEvaluator);
        DialogService = new WpfDialogService();
        ClipboardService = new WpfClipboardService();
        ThemeService = new WpfThemeService();
        WindowChromeService = new DwmWindowChromeService();
        DiagnosticsLogService = new DiagnosticsLogService();
        ShellContextMenuService = new ShellContextMenuService();
        SystemCleanupService = new ElevatedCleanupController(new SystemCleanupService(ShellContextMenuService, GlobalController));
        GlobalStatusReader = new SharedPolicyStatusReader();
        AppCompatLayerService = new WindowsAppCompatLayerService();

        CliRunner = new CliRunner(
            CliParser,
            PresetCatalog,
            ProfileRepository,
            ProfileValidator,
            SpoofLauncher,
            VerificationService,
            LocalizationService, globalController: GlobalController);
    }

    public MainViewModel CreateMainViewModel()
    {
        return new MainViewModel(
            LocalizationService,
            PresetCatalog,
            ProfileRepository,
            SettingsRepository,
            ProfileValidator,
            SpoofLauncher,
            VerificationService,
            CliCommandFormatter,
            DialogService,
            ClipboardService,
            ThemeService,
            DiagnosticsLogService,
            GlobalController,
            ShellContextMenuService,
            SystemCleanupService,
            GlobalStatusReader,
            AppCompatLayerService);
    }
}
