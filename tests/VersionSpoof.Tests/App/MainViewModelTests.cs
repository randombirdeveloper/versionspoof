using System.IO;
using VersionSpoof.App.Services;
using VersionSpoof.App.ViewModels;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Interfaces;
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

    private MainViewModel CreateViewModel(
        string language = "en",
        IGlobalSpoofController? globalController = null,
        IAppCompatLayerService? compatLayerService = null)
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
            _log,
            globalController,
            appCompatLayerService: compatLayerService);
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
    public async Task VerificationProgressEndsWhenTheProbeReturns()
    {
        var report = new TaskCompletionSource<ProbeReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        _verifier.PendingReport = report.Task;
        var vm = CreateViewModel("en");
        var commandCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.VerifyCommand.CanExecuteChanged += (_, _) =>
        {
            if (vm.VerifyCommand.CanExecute(null))
            {
                commandCompleted.TrySetResult();
            }
        };

        vm.VerifyCommand.Execute(null);

        Assert.True(vm.IsVerifying);
        Assert.False(vm.LaunchCommand.CanExecute(null));

        report.SetResult(_verifier.ReportToReturn);
        await commandCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(vm.IsVerifying);
        Assert.True(vm.LaunchCommand.CanExecute(null));
        Assert.NotEmpty(vm.VerificationChecks);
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
    public void LaunchAvailabilityFollowsScopeAndExecutableSelection()
    {
        var vm = CreateViewModel("tr");

        Assert.True(vm.LaunchCommand.CanExecute(null));

        vm.SelectSpecificApplicationScopeCommand.Execute(null);
        Assert.False(vm.LaunchCommand.CanExecute(null));
        Assert.Empty(vm.TargetLaunchHint);

        _launcher.ArchitectureToReturn = 0;
        vm.TargetPath = @"C:\Apps\invalid.exe";
        Assert.False(vm.LaunchCommand.CanExecute(null));
        Assert.NotEmpty(vm.TargetLaunchHint);

        _launcher.ArchitectureToReturn = 64;
        vm.TargetPath = @"C:\Apps\library.dll";
        Assert.False(vm.LaunchCommand.CanExecute(null));

        vm.TargetPath = @"C:\Apps\valid.EXE ";
        Assert.True(vm.LaunchCommand.CanExecute(null));
        Assert.Empty(vm.TargetLaunchHint);

        vm.TargetPath = string.Empty;
        Assert.False(vm.LaunchCommand.CanExecute(null));

        vm.SelectAllApplicationsScopeCommand.Execute(null);
        Assert.True(vm.LaunchCommand.CanExecute(null));
    }

    [Fact]
    public void SessionShowsPropagationEnabledAndKeepsSpecificApplicationPreference()
    {
        var vm = CreateViewModel("tr");
        vm.SelectSpecificApplicationScopeCommand.Execute(null);
        vm.EffectivePropagateToChildren = false;

        vm.SelectAllApplicationsScopeCommand.Execute(null);
        Assert.True(vm.EffectivePropagateToChildren);
        vm.EffectivePropagateToChildren = false;
        Assert.True(vm.EffectivePropagateToChildren);
        Assert.Contains("--session", vm.CliPreview, StringComparison.Ordinal);
        Assert.DoesNotContain("--no-children", vm.CliPreview, StringComparison.Ordinal);

        vm.SelectSpecificApplicationScopeCommand.Execute(null);
        Assert.False(vm.EffectivePropagateToChildren);
        Assert.Contains("--no-children", vm.CliPreview, StringComparison.Ordinal);
    }

    [Fact]
    public void LaunchButtonNamesTheActionForTheCurrentScopeAndLanguage()
    {
        var vm = CreateViewModel("tr");

        Assert.Equal("Komut İstemi Aç", vm.LaunchButtonLabel);
        Assert.True(vm.LaunchCommand.CanExecute(null));

        vm.SelectSpecificApplicationScopeCommand.Execute(null);
        Assert.Equal("Başlat", vm.LaunchButtonLabel);
        Assert.False(vm.LaunchCommand.CanExecute(null));

        vm.SelectLanguageCommand.Execute("en");
        Assert.Equal("Launch", vm.LaunchButtonLabel);

        vm.SelectAllApplicationsScopeCommand.Execute(null);
        Assert.Equal("Open Command Prompt", vm.LaunchButtonLabel);
        Assert.True(vm.LaunchCommand.CanExecute(null));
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
    public void SelectingLanguageCodeViaBindingUpdatesLabelsAndPersistsSetting()
    {
        var vm = CreateViewModel("en");
        var originalLabel = vm.Loc["Label_Language"];

        vm.CurrentLanguage = "tr";

        Assert.Equal("tr", vm.CurrentLanguage);
        Assert.NotEqual(originalLabel, vm.Loc["Label_Language"]);
        Assert.Equal("tr", _repository.LoadSettings().LanguageCode);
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
    public void IdleStatusAndUnknownTargetArchitectureHaveNoLabel()
    {
        var vm = CreateViewModel("en");

        Assert.Empty(vm.StatusText);
        Assert.Empty(vm.TargetArchLabel);

        vm.TargetPath = @"C:\Apps\sample.exe";
        Assert.Equal(vm.Loc["Arch_64"], vm.TargetArchLabel);

        vm.TargetPath = string.Empty;
        vm.SelectLanguageCommand.Execute("tr");

        Assert.Empty(vm.TargetArchLabel);
        Assert.Empty(vm.StatusText);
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

    [Fact]
    public async Task GlobalStartupLaunchWaitsForServiceAndKeepsGlobalScope()
    {
        _fileSystem.ExistingFiles.Add(@"C:\Apps\Unity Hub.exe");
        _dialogs.NextExecutablePath = @"C:\Apps\Unity Hub.exe";
        var global = new DeferredGlobalController();
        var vm = CreateViewModel("en", global);
        vm.TargetScope = TargetScope.MachineWide;
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.LaunchGlobalApplicationCommand.CanExecuteChanged += (_, _) =>
        {
            if (vm.LaunchGlobalApplicationCommand.CanExecute(null))
            {
                completed.TrySetResult();
            }
        };
        vm.LaunchGlobalApplicationCommand.Execute(null);
        Assert.Null(_launcher.LastLaunchedProfile);
        Assert.Equal("enable", global.Request?.Operation);
        global.Response.SetResult(new(new(true, [])));
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(_launcher.LastLaunchedProfile);
        Assert.Equal(@"C:\Apps\Unity Hub.exe", _launcher.LastLaunchedProfile.TargetPath);
        Assert.Equal(TargetScope.SpecificApplication, _launcher.LastLaunchedProfile.TargetScope);
        Assert.True(_launcher.LastLaunchedProfile.Flags.HasFlag(SpoofLayerFlags.PropagateToChildren));
        Assert.False(_launcher.LastLaunchedProfile.WaitForExit);
        Assert.Equal(TargetScope.MachineWide, vm.TargetScope);
        Assert.Equal("Success", vm.StatusKind);
    }

    [Fact]
    public async Task FailedGlobalServiceRequestPreventsStartupLaunch()
    {
        _fileSystem.ExistingFiles.Add(@"C:\Apps\Unity Hub.exe");
        _dialogs.NextExecutablePath = @"C:\Apps\Unity Hub.exe";
        var global = new DeferredGlobalController();
        global.Response.SetResult(new(new(false, []), 5));
        var vm = CreateViewModel("en", global);
        vm.TargetScope = TargetScope.MachineWide;
        vm.LaunchGlobalApplicationCommand.Execute(null);
        await Task.Yield();
        Assert.Null(_launcher.LastLaunchedProfile);
        Assert.Equal("Error", vm.StatusKind);
    }

    [Fact]
    public void GlobalStartupLaunchHonorsExclusionsBeforeEnablingService()
    {
        _fileSystem.ExistingFiles.Add(@"C:\Apps\Unity Hub.exe");
        _dialogs.NextExecutablePath = @"C:\Apps\Unity Hub.exe";
        var global = new DeferredGlobalController();
        var vm = CreateViewModel("en", global);
        vm.TargetScope = TargetScope.MachineWide;
        vm.GlobalExcludedPaths = @"C:\Apps\Unity Hub.exe";
        vm.LaunchGlobalApplicationCommand.Execute(null);
        Assert.Null(global.Request);
        Assert.Null(_launcher.LastLaunchedProfile);
        Assert.Equal("Error", vm.StatusKind);
    }

    [Fact]
    public async Task GlobalLaunchCommandTogglesStartAndStop()
    {
        var global = new SequenceGlobalController();
        var vm = CreateViewModel("en", global);
        vm.TargetScope = TargetScope.MachineWide;

        Assert.False(vm.IsGlobalModeEnabled);
        Assert.False(vm.IsGlobalStopPrimary);
        Assert.Equal(vm.Loc["Global_Enable"], vm.LaunchButtonLabel);

        vm.LaunchCommand.Execute(null);
        await Task.Yield();
        Assert.Equal("enable", global.Operations[0]);
        Assert.True(vm.IsGlobalModeEnabled);
        Assert.True(vm.IsGlobalStopPrimary);
        Assert.Equal(vm.Loc["Global_Disable"], vm.LaunchButtonLabel);

        vm.LaunchCommand.Execute(null);
        await Task.Yield();
        Assert.Equal("disable", global.Operations[1]);
        Assert.False(vm.IsGlobalModeEnabled);
        Assert.False(vm.IsGlobalStopPrimary);
        Assert.Equal(vm.Loc["Global_Enable"], vm.LaunchButtonLabel);
    }

    [Fact]
    public async Task EditingAnActivePolicyRequiresAnExplicitApply()
    {
        var global = new CapturingGlobalController();
        var vm = CreateViewModel("en", global);
        vm.TargetScope = TargetScope.MachineWide;
        vm.LaunchCommand.Execute(null);
        await Task.Yield();
        var original = global.LastRequest;
        vm.Exclusions.AddMany([@"C:\Apps\Example.exe"]);
        vm.GlobalAllSessions = true;
        Assert.Same(original, global.LastRequest);
        Assert.True(vm.HasPendingGlobalChanges);
        Assert.Equal(vm.Loc["Global_ApplyChanges"], vm.LaunchButtonLabel);
        vm.LaunchCommand.Execute(null);
        await Task.Yield();
        Assert.Equal("enable", global.LastRequest?.Operation);
        Assert.Null(global.LastRequest?.Policy?.SessionId);
        Assert.Equal(@"C:\Apps\Example.exe", Assert.Single(global.LastRequest?.Policy?.ExcludedPaths ?? []));
        Assert.False(vm.HasPendingGlobalChanges);
    }

    [Fact]
    public void CleanupSelectAllSynchronizesAllSixCleanupOptions()
    {
        var vm = CreateViewModel("en");
        Assert.False(vm.CleanupSelectAll);
        Assert.False(vm.CanExecuteCleanup);

        vm.CleanupSelectAll = true;
        Assert.True(vm.CleanupRemoveService);
        Assert.True(vm.CleanupRemoveContextMenu);
        Assert.True(vm.CleanupRemoveIfeo);
        Assert.True(vm.CleanupRemovePersistedPolicy);
        Assert.True(vm.CleanupRemoveServiceFiles);
        Assert.True(vm.CleanupRemoveSavedProfiles);
        Assert.True(vm.CanExecuteCleanup);

        vm.CleanupRemoveContextMenu = false;
        Assert.False(vm.CleanupSelectAll);
        Assert.True(vm.CanExecuteCleanup);

        vm.CleanupRemoveContextMenu = true;
        Assert.True(vm.CleanupSelectAll);

        vm.CleanupSelectAll = false;
        Assert.False(vm.CleanupRemoveService);
        Assert.False(vm.CleanupRemoveSavedProfiles);
        Assert.False(vm.CanExecuteCleanup);
    }

    [Fact]
    public async Task GlobalAppRulesAndProcessQuickActionsPopulatePolicy()
    {
        var global = new CapturingGlobalController();
        var vm = CreateViewModel("en", global);
        vm.TargetScope = TargetScope.MachineWide;
        vm.GlobalRuleTargetInput = "Unity Hub.exe";
        vm.AddGlobalAppRuleCommand.Execute(null);
        Assert.Single(vm.GlobalAppRules);

        vm.GlobalOnlyMatchingRules = true;
        vm.GlobalPersistAcrossRestarts = true;
        vm.LaunchCommand.Execute(null);
        await Task.Yield();

        Assert.NotNull(global.LastRequest?.Policy);
        Assert.True(global.LastRequest.Policy.OnlyMatchingRules);
        Assert.True(global.LastRequest.Policy.PersistAcrossRestarts);
        Assert.Single(global.LastRequest.Policy.AppRules!);
        Assert.Equal("Unity Hub.exe", global.LastRequest.Policy.AppRules![0].Target);
        Assert.Single(vm.GlobalProcesses);

        var item = vm.GlobalProcesses[0];
        vm.ExcludeGlobalProcessCommand.Execute(item);
        vm.AddGlobalProcessIfeoCommand.Execute(item);
        vm.AddGlobalProcessRuleCommand.Execute(item);
        Assert.Contains(@"C:\Games\Sample.exe", vm.GlobalExcludedPaths, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Sample.exe", vm.GlobalIfeoTargets, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, vm.GlobalAppRules.Count);
    }

    [Fact]
    public void GlobalAppRuleValidationRejectsWildcardsAndBareExtensionWithErrorStatus()
    {
        var vm = CreateViewModel("en", new CapturingGlobalController());
        vm.TargetScope = TargetScope.MachineWide;

        vm.GlobalRuleTargetInput = ".exe";
        vm.AddGlobalAppRuleCommand.Execute(null);
        Assert.Empty(vm.GlobalAppRules);
        Assert.Equal("Error", vm.StatusKind);

        vm.GlobalRuleTargetInput = @"C:\Tools\app*.exe";
        vm.AddGlobalAppRuleCommand.Execute(null);
        Assert.Empty(vm.GlobalAppRules);
        Assert.Equal("Error", vm.StatusKind);
    }

    [Fact]
    public void BuildCurrentProfileKeepsPropagateToChildrenTrueInAllApplicationsScope()
    {
        var vm = CreateViewModel("en");
        vm.SelectSpecificApplicationScopeCommand.Execute(null);
        vm.PropagateToChildren = false;

        vm.SelectAllApplicationsScopeCommand.Execute(null);
        var profile = vm.BuildCurrentProfile();

        Assert.True(vm.EffectivePropagateToChildren);
        Assert.True(profile.Flags.HasFlag(SpoofLayerFlags.PropagateToChildren));
    }

    [Fact]
    public void LogEntriesCapsAtMaxEntriesAndDropsOldest()
    {
        var vm = CreateViewModel("en");
        _log.Clear();

        for (var i = 1; i <= 520; i++)
        {
            _log.Log(DiagnosticSeverity.Info, $"entry-{i}");
        }

        Assert.Equal(DiagnosticsLogService.MaxEntries, vm.LogEntries.Count);
        Assert.Equal("entry-21", vm.LogEntries[0].Message);
        Assert.Equal("entry-520", vm.LogEntries[^1].Message);
    }

    [Fact]
    public async Task GlobalValidationFailureSetsErrorStatusAndSkipsController()
    {
        var global = new CapturingGlobalController();
        var vm = CreateViewModel("en", global);
        vm.TargetScope = TargetScope.MachineWide;
        vm.BuildText = "65536";

        vm.LaunchCommand.Execute(null);
        await Task.Yield();

        Assert.Equal("Error", vm.StatusKind);
        Assert.Equal(vm.Loc["Validation_BuildRange"], vm.StatusText);
        Assert.Null(global.LastRequest);
    }

    [Fact]
    public void InitializationRestoresLastTargetPathWhenNoSavedProfileSetsTarget()
    {
        _repository.SaveSettings(new AppSettings
        {
            LanguageCode = "en",
            LastTargetPath = @"C:\Apps\Remembered.exe"
        });

        var vm = CreateViewModel("en");

        Assert.Equal(@"C:\Apps\Remembered.exe", vm.TargetPath);
    }

    [Fact]
    public void SaveAndExportProfileIoExceptionSetsErrorStatusWithoutThrowing()
    {
        var failingRepo = new FailingProfileRepository();
        var localization = TestPaths.CreateLocalization("en");
        var validator = new ProfileValidator(_fileSystem);
        var formatter = new CliCommandFormatter(_presets);
        var vm = new MainViewModel(
            localization,
            _presets,
            failingRepo,
            _repository,
            validator,
            _launcher,
            _verifier,
            formatter,
            _dialogs,
            _clipboard,
            _theme,
            _log);

        vm.ProfileNameInput = "BlockedProfile";
        vm.SaveProfileCommand.Execute(null);
        Assert.Equal("Error", vm.StatusKind);
        Assert.Contains("disk full", vm.StatusText, StringComparison.Ordinal);

        var exportVm = new MainViewModel(
            localization,
            _presets,
            failingRepo,
            _repository,
            validator,
            _launcher,
            _verifier,
            formatter,
            _dialogs,
            _clipboard,
            _theme,
            _log);
        exportVm.ProfileNameInput = "BlockedProfile";
        _dialogs.NextSaveFilePath = @"C:\exports\blocked.json";
        exportVm.ExportProfileCommand.Execute(null);
        Assert.Equal("Error", exportVm.StatusKind);
        Assert.Contains("readonly target", exportVm.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnsupportedGlobalProcessesAreHiddenByDefaultAndTogglePersists()
    {
        var global = new CustomGlobalController([
            new GlobalProcessState(9001, 200L, @"C:\Windows\System32\ProtectedApp.exe", 577, false, GlobalCaptureMode.PreStart)
        ]);
        var vm = CreateViewModel("en", global);
        vm.TargetScope = TargetScope.MachineWide;

        vm.RefreshGlobalCommand.Execute(null);
        await Task.Yield();

        Assert.True(vm.HideUnsupportedGlobalProcesses);
        Assert.Equal(1, vm.UnsupportedGlobalProcessCount);
        Assert.Empty(vm.GlobalProcesses);
        Assert.True(vm.HasAnyGlobalProcesses);
        Assert.True(vm.ShowGlobalProcessesFilteredEmpty);
        Assert.False(vm.ShowGlobalProcessesEmpty);

        vm.HideUnsupportedGlobalProcesses = false;

        Assert.Single(vm.GlobalProcesses);
        Assert.False(vm.ShowGlobalProcessesFilteredEmpty);
        Assert.Equal(vm.Loc["Global_SignatureBlockedHint"], vm.GlobalProcesses[0].StatusDetailText);
        Assert.True(vm.GlobalProcesses[0].HasStatusDetail);
        Assert.True(vm.GlobalProcesses[0].IsSignatureBlocked);
        Assert.False(_repository.LoadSettings().HideUnsupportedGlobalProcesses);
    }

    [Fact]
    public async Task ApplyGlobalProcessCompatLayerCommandRespectsActivePresetSupport()
    {
        var global = new CustomGlobalController([
            new GlobalProcessState(9002, 201L, @"C:\Apps\Legacy.exe", 577, false, GlobalCaptureMode.PreStart)
        ]);
        var compat = new FakeAppCompatLayerService();
        var vm = CreateViewModel("en", global, compat);
        vm.TargetScope = TargetScope.MachineWide;
        vm.HideUnsupportedGlobalProcesses = false;

        vm.RefreshGlobalCommand.Execute(null);
        await Task.Yield();

        var item = Assert.Single(vm.GlobalProcesses);
        vm.SelectedPreset = vm.Presets.First(p => p.Id == "win11_25h2");
        Assert.False(vm.HasActiveCompatLayerToken);

        vm.ApplyGlobalProcessCompatLayerCommand.Execute(item);
        Assert.Null(compat.LastLayerToken);
        Assert.Equal("Warning", vm.StatusKind);
        Assert.Equal(vm.Loc["Global_CompatLayerUnsupportedProfile"], vm.StatusText);

        vm.SelectedPreset = vm.Presets.First(p => p.Id == "win7_sp1");
        Assert.True(vm.HasActiveCompatLayerToken);
        Assert.Equal("WIN7RTM", vm.ActiveCompatLayerToken);

        vm.ApplyGlobalProcessCompatLayerCommand.Execute(item);
        Assert.Equal(@"C:\Apps\Legacy.exe", compat.LastExecutablePath);
        Assert.Equal("WIN7RTM", compat.LastLayerToken);
        Assert.Equal("Success", vm.StatusKind);
    }

    [Fact]
    public void CloseBehaviorAndAlwaysShowTrayIconPersistAndSyncMinimizeToTray()
    {
        var vm = CreateViewModel("en");

        Assert.Equal(CloseBehavior.Ask, vm.CloseBehavior);
        Assert.True(vm.AlwaysShowTrayIcon);
        Assert.False(vm.MinimizeToTray);

        vm.CloseBehavior = CloseBehavior.MinimizeToTray;
        Assert.True(vm.MinimizeToTray);

        vm.CloseBehavior = CloseBehavior.ExitCompletely;
        Assert.False(vm.MinimizeToTray);

        vm.AlwaysShowTrayIcon = false;

        var saved = _repository.LoadSettings();
        Assert.Equal(CloseBehavior.ExitCompletely, saved.CloseBehavior);
        Assert.False(saved.AlwaysShowTrayIcon);
        Assert.False(saved.MinimizeToTray);
    }

    [Fact]
    public void SelectPresetByIdSwitchesActivePresetAndRejectsUnknownId()
    {
        var vm = CreateViewModel("en");

        Assert.True(vm.SelectPresetById("win7_sp1"));
        Assert.Equal("win7_sp1", vm.SelectedPreset?.Id);

        Assert.False(vm.SelectPresetById("nonexistent"));
        Assert.Equal("win7_sp1", vm.SelectedPreset?.Id);
    }

    private sealed class FakeAppCompatLayerService : IAppCompatLayerService
    {
        private readonly Dictionary<string, string> _layers = new(StringComparer.OrdinalIgnoreCase);

        public string? LastExecutablePath { get; private set; }
        public string? LastLayerToken { get; private set; }

        public string? GetLayer(string executablePath) =>
            _layers.TryGetValue(executablePath, out var value) ? value : null;

        public void SetLayer(string executablePath, string layerToken)
        {
            LastExecutablePath = executablePath;
            LastLayerToken = layerToken;
            _layers[executablePath] = layerToken;
        }

        public void ClearLayer(string executablePath) => _layers.Remove(executablePath);
    }

    private sealed class CustomGlobalController(IReadOnlyList<GlobalProcessState> processes) : IGlobalSpoofController
    {
        public Task<GlobalSpoofResponse> ExecuteAsync(GlobalSpoofRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new GlobalSpoofResponse(new(true, processes)));
    }

    private sealed class FailingProfileRepository : IProfileRepository
    {
        public IReadOnlyList<SpoofProfile> LoadProfiles() => [];
        public SpoofProfile? GetProfile(string name) => null;
        public void SaveProfile(SpoofProfile profile) => throw new IOException("disk full");
        public bool DeleteProfile(string name) => false;
        public void ExportProfile(SpoofProfile profile, string filePath) => throw new IOException("readonly target");
        public SpoofProfile? ImportProfile(string filePath) => null;
    }

    private sealed class CapturingGlobalController : IGlobalSpoofController
    {
        public GlobalSpoofRequest? LastRequest { get; private set; }
        public Task<GlobalSpoofResponse> ExecuteAsync(GlobalSpoofRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            GlobalProcessState[] processes = [new(4242, 100L, @"C:\Games\Sample.exe", 0, true, GlobalCaptureMode.PreStart)];
            return Task.FromResult(new GlobalSpoofResponse(new(request.Operation == "enable", processes)));
        }
    }

    private sealed class SequenceGlobalController : IGlobalSpoofController
    {
        public List<string> Operations { get; } = [];
        public Task<GlobalSpoofResponse> ExecuteAsync(GlobalSpoofRequest request, CancellationToken cancellationToken = default)
        {
            Operations.Add(request.Operation);
            return Task.FromResult(new GlobalSpoofResponse(new(request.Operation == "enable", [])));
        }
    }

    private sealed class DeferredGlobalController : IGlobalSpoofController
    {
        public TaskCompletionSource<GlobalSpoofResponse> Response { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public GlobalSpoofRequest? Request { get; private set; }
        public Task<GlobalSpoofResponse> ExecuteAsync(GlobalSpoofRequest request, CancellationToken cancellationToken = default)
        {
            Request = request;
            return Response.Task;
        }
    }
}
