using System.IO;
using VersionSpoof.App.Services;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;
using VersionSpoof.Infrastructure.Services;

namespace VersionSpoof.Tests.Fakes;

internal static class TestPaths
{
    public static string RepositoryRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "VersionSpoofApp.sln")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            return AppContext.BaseDirectory;
        }
    }

    public static string LocalesDirectory =>
        Path.Combine(RepositoryRoot, "src", "VersionSpoof.Infrastructure", "Locales");

    public static JsonLocalizationService CreateLocalization(string language = "en") =>
        new(LocalesDirectory, language);
}

internal sealed class FakeFileSystem : IFileSystem
{
    public HashSet<string> ExistingFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> ExistingDirectories { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool FileExists(string path) => ExistingFiles.Contains(path);
    public bool DirectoryExists(string path) => ExistingDirectories.Contains(path);
}

internal sealed class FakeSpoofLauncher : ISpoofLauncher
{
    public int ArchitectureToReturn { get; set; } = 64;
    public HostOsInfo HostOsToReturn { get; set; } = new(10, 0, 19045, 5011, true);
    public LaunchResult LaunchResultToReturn { get; set; } = new()
    {
        Success = true,
        ProcessId = 4242,
        TargetArchitecture = 64,
        ProcessExitCode = 0
    };
    public SpoofProfile? LastLaunchedProfile { get; private set; }

    public int DetectPeArchitecture(string exePath) =>
        string.IsNullOrWhiteSpace(exePath) ? 0 : ArchitectureToReturn;

    public HostOsInfo GetHostOsVersion() => HostOsToReturn;

    public LaunchResult Launch(SpoofProfile profile)
    {
        LastLaunchedProfile = profile.Clone();
        return LaunchResultToReturn;
    }
}

internal sealed class FakeVerificationService : IVerificationService
{
    public ProbeReport ReportToReturn { get; set; } = new()
    {
        Success = true,
        Checks =
        [
            new ProbeCheckItem("PEB", "10.0.26200", "10.0.26200", true),
            new ProbeCheckItem("Registry", "26200", "26200", true)
        ]
    };

    public Task<ProbeReport>? PendingReport { get; set; }

    public SpoofProfile? LastProbedProfile { get; private set; }

    public Task<ProbeReport> RunLiveProbeAsync(SpoofProfile profile, CancellationToken cancellationToken = default)
    {
        LastProbedProfile = profile.Clone();
        return PendingReport ?? Task.FromResult(ReportToReturn);
    }
}

internal sealed class FakeDialogService : IDialogService
{
    public string? NextExecutablePath { get; set; }
    public string? NextFolderPath { get; set; }
    public string? NextSaveFilePath { get; set; }
    public string? NextOpenFilePath { get; set; }

    public string? BrowseExecutable(string filter) => NextExecutablePath;
    public string? BrowseFolder() => NextFolderPath;
    public string? SaveFile(string title, string filter, string defaultFileName) => NextSaveFilePath;
    public string? OpenFile(string title, string filter) => NextOpenFilePath;
}

internal sealed class FakeClipboardService : IClipboardService
{
    public string LastCopiedText { get; private set; } = string.Empty;

    public void SetText(string text)
    {
        LastCopiedText = text;
    }
}

internal sealed class FakeThemeService : IThemeService
{
    public AppTheme CurrentTheme { get; private set; } = AppTheme.Dark;
    public event EventHandler<AppTheme>? ThemeChanged;

    public void ApplyTheme(AppTheme theme)
    {
        CurrentTheme = theme;
        ThemeChanged?.Invoke(this, theme);
    }
}

internal sealed class InMemoryProfileRepository : IProfileRepository, ISettingsRepository
{
    private readonly List<SpoofProfile> _profiles = [];
    private AppSettings _settings = new();

    public Dictionary<string, SpoofProfile> ExportedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<SpoofProfile> LoadProfiles() => _profiles.Select(p => p.Clone()).ToList();

    public SpoofProfile? GetProfile(string name) =>
        _profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Clone();

    public void SaveProfile(SpoofProfile profile)
    {
        var idx = _profiles.FindIndex(p => string.Equals(p.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            _profiles[idx] = profile.Clone();
        }
        else
        {
            _profiles.Add(profile.Clone());
        }
    }

    public bool DeleteProfile(string name) =>
        _profiles.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) > 0;

    public void ExportProfile(SpoofProfile profile, string filePath)
    {
        ExportedFiles[filePath] = profile.Clone();
    }

    public SpoofProfile? ImportProfile(string filePath) =>
        ExportedFiles.TryGetValue(filePath, out var profile) ? profile.Clone() : null;

    public AppSettings LoadSettings() => new()
    {
        LanguageCode = _settings.LanguageCode,
        LastProfileName = _settings.LastProfileName,
        LastTargetPath = _settings.LastTargetPath,
        Theme = _settings.Theme,
        MinimizeToTray = _settings.MinimizeToTray,
        CloseBehavior = _settings.CloseBehavior,
        AlwaysShowTrayIcon = _settings.AlwaysShowTrayIcon,
        HideUnsupportedGlobalProcesses = _settings.HideUnsupportedGlobalProcesses
    };

    public void SaveSettings(AppSettings settings)
    {
        _settings = new AppSettings
        {
            LanguageCode = settings.LanguageCode,
            LastProfileName = settings.LastProfileName,
            LastTargetPath = settings.LastTargetPath,
            Theme = settings.Theme,
            MinimizeToTray = settings.MinimizeToTray,
            CloseBehavior = settings.CloseBehavior,
            AlwaysShowTrayIcon = settings.AlwaysShowTrayIcon,
            HideUnsupportedGlobalProcesses = settings.HideUnsupportedGlobalProcesses
        };
    }
}
