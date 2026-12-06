using VersionSpoof.App.Services;
using VersionSpoof.App.ViewModels;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.App;

public sealed class MainViewModelTests
{
    private readonly FakeFileSystem _fileSystem = new();
    private readonly InMemoryProfileRepository _repository = new();
    private readonly FakeSpoofLauncher _launcher = new();
    private readonly FakeVerificationService _verifier = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeClipboardService _clipboard = new();
    private readonly FakeThemeService _theme = new();
    private readonly DiagnosticsLogService _log = new();
    private readonly BuiltInPresetCatalog _presets = new();

    private MainViewModel CreateViewModel(string language = "en")
    {
        var localization = TestPaths.CreateLocalization(language);
        var validator = new ProfileValidator(_fileSystem);
        var formatter = new CliCommandFormatter(_presets);

        return new MainViewModel(
            localization,
            _presets,
            _repository,
            _repository,
            validator,
            _launcher,
            _verifier,
            formatter,
            _dialogs,
            _clipboard,
            _theme,
            _log);
    }

    [Fact]
    public void InitializesWithAllLanguagesPresetsAndCliPreview()
    {
        var vm = CreateViewModel("en");

        Assert.Equal(5, vm.Languages.Count);
        Assert.Contains(vm.Languages, l => l.Code == "en" && l.IsSelected);
        Assert.Equal("10.0.19045.5011", vm.HostOsVersion);
        Assert.Contains("--preset win11_25h2", vm.CliPreview, StringComparison.Ordinal);
        Assert.Single(vm.LogEntries);
        Assert.True(vm.IsAllApplicationsScope);
        Assert.False(vm.IsSpecificApplicationScope);
        Assert.False(vm.IsDetailedEditOpen);
        Assert.Contains("10.0.26200.2894", vm.ActiveVersionSummary, StringComparison.Ordinal);
    }

    [Fact]
    public void ScopeAndDetailedEditToggleStateProperly()
    {
        var vm = CreateViewModel("tr");

        Assert.True(vm.IsAllApplicationsScope);
        Assert.Equal("Ayrıntılı Düzenle", vm.DetailedEditButtonLabel);

        vm.SelectSpecificApplicationScopeCommand.Execute(null);
        Assert.True(vm.IsSpecificApplicationScope);
        Assert.False(vm.IsAllApplicationsScope);

        vm.ToggleDetailedEditCommand.Execute(null);
        Assert.True(vm.IsDetailedEditOpen);
        Assert.Equal("Ayrıntıları Gizle", vm.DetailedEditButtonLabel);

        vm.SelectAllApplicationsScopeCommand.Execute(null);
        Assert.True(vm.IsAllApplicationsScope);
    }

    [Fact]
    public void SelectingCustomPresetAutoOpensDetailedEdit()
    {
        var vm = CreateViewModel("en");
        Assert.False(vm.IsDetailedEditOpen);

        var custom = vm.Presets.First(p => p.Id == "custom");
        vm.SelectedPreset = custom;

        Assert.True(vm.IsDetailedEditOpen);
    }

    [Fact]
    public void DetailedEditTabsSwitchCleanlyAndIgnoreInvalidIndex()
    {
        var vm = CreateViewModel("en");
        Assert.True(vm.IsVersionTabSelected);

        vm.SelectDetailedTabCommand.Execute("1");
        Assert.True(vm.IsLayersTabSelected);
        Assert.False(vm.IsVersionTabSelected);

        vm.SelectDetailedTabCommand.Execute("2");
        Assert.True(vm.IsProfilesTabSelected);
        Assert.False(vm.IsLayersTabSelected);

        vm.SelectDetailedTabCommand.Execute("99");
        Assert.True(vm.IsProfilesTabSelected);
    }

    [Fact]
    public async Task VerifyCommandHandlesRapidMultiLayerBatchSafely()
    {
        _verifier.ReportToReturn = new ProbeReport
        {
            Success = true,
            Checks =
            [
                new ProbeCheckItem("L1", "1", "1", true),
                new ProbeCheckItem("L2", "2", "2", true),
                new ProbeCheckItem("L3", "3", "3", true),
                new ProbeCheckItem("L4", "4", "4", true),
                new ProbeCheckItem("L5", "5", "5", true),
                new ProbeCheckItem("L6", "6", "6", true),
                new ProbeCheckItem("L7", "7", "7", true)
            ]
        };

        var vm = CreateViewModel("tr");
        vm.VerifyCommand.Execute(null);
        await Task.Delay(50);

        Assert.Equal(7, vm.VerificationChecks.Count);
        Assert.True(vm.LogEntries.Count >= 9);
        Assert.Equal("Success", vm.StatusKind);
    }

    [Fact]
    public async Task LaunchInAllApplicationsModeSucceedsWithoutTargetPath()
    {
        var vm = CreateViewModel("en");
        Assert.True(vm.IsAllApplicationsScope);

        vm.LaunchCommand.Execute(null);
        await Task.Delay(50);

        Assert.NotNull(_launcher.LastLaunchedProfile);
        Assert.Equal(TargetScope.AllApplications, _launcher.LastLaunchedProfile.TargetScope);
        Assert.Equal("Success", vm.StatusKind);
    }

    [Fact]
    public void SwitchingLanguageUpdatesSelectionAndPersistsSetting()
    {
        var vm = CreateViewModel("en");

        vm.SelectLanguageCommand.Execute("fr");

        Assert.Equal("fr", vm.CurrentLanguage);
        Assert.Contains(vm.Languages, l => l.Code == "fr" && l.IsSelected);
        Assert.DoesNotContain(vm.Languages, l => l.Code == "en" && l.IsSelected);
        Assert.Equal("fr", _repository.LoadSettings().LanguageCode);
    }

    [Fact]
    public void TogglingThemeSwitchesPaletteAndPersistsSetting()
    {
        var vm = CreateViewModel("en");
        Assert.True(vm.IsDarkTheme);

        vm.ToggleThemeCommand.Execute(null);

        Assert.False(vm.IsDarkTheme);
        Assert.Equal(AppTheme.Light, _theme.CurrentTheme);
        Assert.Equal(AppTheme.Light, _repository.LoadSettings().Theme);
        Assert.Equal("Alabaster Light", vm.ThemeLabel);
    }

    [Fact]
    public void QuickLayerCommandsAndCopyCliUpdatePreviewAndClipboard()
    {
        var vm = CreateViewModel("en");

        vm.EnableMinimalLayersCommand.Execute(null);

        Assert.True(vm.SpoofPeb);
        Assert.False(vm.SpoofSystemFiles);
        Assert.False(vm.SpoofRegistry);
        Assert.False(vm.SpoofBranding);
        Assert.False(vm.PropagateToChildren);
        Assert.Contains("--no-files", vm.CliPreview, StringComparison.Ordinal);

        vm.CopyCliCommand.Execute(null);
        Assert.Equal(vm.CliPreview, _clipboard.LastCopiedText);

        vm.EnableAllLayersCommand.Execute(null);
        Assert.DoesNotContain("--no-files", vm.CliPreview, StringComparison.Ordinal);
    }

    [Fact]
    public void SaveExportImportAndDeleteProfileWorkEndToEnd()
    {
        var vm = CreateViewModel("en");
        vm.ProfileNameInput = "StudioProfile";
        vm.BuildText = "26250";

        vm.SaveProfileCommand.Execute(null);
        Assert.Single(vm.SavedProfiles);
        Assert.Equal("StudioProfile", vm.SelectedSavedProfile?.Name);

        _dialogs.NextSaveFilePath = @"C:\exports\studio.json";
        vm.ExportProfileCommand.Execute(null);
        Assert.True(_repository.ExportedFiles.ContainsKey(@"C:\exports\studio.json"));

        vm.BuildText = "19045";
        _dialogs.NextOpenFilePath = @"C:\exports\studio.json";
        vm.ImportProfileCommand.Execute(null);
        Assert.Equal("26250", vm.BuildText);

        vm.DeleteProfileCommand.Execute(null);
        Assert.Empty(vm.SavedProfiles);
        Assert.Null(vm.SelectedSavedProfile);
    }

    [Fact]
    public async Task VerifyCommandPopulatesVerificationChecks()
    {
        var vm = CreateViewModel("en");
        Assert.False(vm.HasVerificationChecks);

        vm.VerifyCommand.Execute(null);
        await Task.Delay(50);

        Assert.True(vm.HasVerificationChecks);
        Assert.Equal(2, vm.VerificationChecks.Count);
        Assert.Equal("Success", vm.StatusKind);
    }

    [Fact]
    public async Task LaunchCommandValidatesTargetAndLaunchesProcess()
    {
        _fileSystem.ExistingFiles.Add(@"C:\Apps\sample.exe");
        _fileSystem.ExistingDirectories.Add(@"C:\Apps");

        var vm = CreateViewModel("en");
        vm.SetTargetFromDrop(@"C:\Apps\sample.exe");
        Assert.Equal(64, vm.TargetArchCode);

        vm.LaunchCommand.Execute(null);
        await Task.Delay(50);

        Assert.NotNull(_launcher.LastLaunchedProfile);
        Assert.Equal(@"C:\Apps\sample.exe", _launcher.LastLaunchedProfile.TargetPath);
        Assert.Equal("Success", vm.StatusKind);
    }
}
