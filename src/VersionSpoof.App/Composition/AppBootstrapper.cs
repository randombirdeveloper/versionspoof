using VersionSpoof.App.Cli;
using VersionSpoof.App.ViewModels;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Services;
using VersionSpoof.Infrastructure.Services;

namespace VersionSpoof.App.Composition;

public sealed class AppBootstrapper
{
    public IProfileRepository ProfileRepository { get; }
    public ILocalizationService LocalizationService { get; }
    public IPresetCatalog PresetCatalog { get; }
    public IProfileValidator ProfileValidator { get; }
    public ICliParser CliParser { get; }
    public ISpoofLauncher SpoofLauncher { get; }
    public IVerificationService VerificationService { get; }
    public CliRunner CliRunner { get; }

    public AppBootstrapper()
    {
        ProfileRepository = new JsonProfileRepository();
        var settings = ProfileRepository.LoadSettings();

        LocalizationService = new JsonLocalizationService(preferredLanguage: settings.LanguageCode);
        PresetCatalog = new BuiltInPresetCatalog();
        ProfileValidator = new ProfileValidator();
        CliParser = new CliArgumentParser();
        SpoofLauncher = new NativeSpoofLauncher(LocalizationService);
        VerificationService = new LiveVerificationService(SpoofLauncher, LocalizationService);
        CliRunner = new CliRunner(
            CliParser,
            PresetCatalog,
            ProfileValidator,
            SpoofLauncher,
            VerificationService,
            LocalizationService);
    }

    public MainViewModel CreateMainViewModel()
    {
        return new MainViewModel(
            LocalizationService,
            PresetCatalog,
            ProfileRepository,
            ProfileValidator,
            SpoofLauncher,
            VerificationService);
    }
}
