using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Input;
using VersionSpoof.App.Mvvm;
using VersionSpoof.App.Services;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;

namespace VersionSpoof.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private readonly IPresetCatalog _presetCatalog;
    private readonly IProfileRepository _profileRepository;
    private readonly ISettingsRepository _settingsRepository;
    private readonly IProfileValidator _validator;
    private readonly ISpoofLauncher _launcher;
    private readonly IVerificationService _verificationService;
    private readonly ICliCommandFormatter _cliCommandFormatter;
    private readonly IDialogService _dialogService;
    private readonly IClipboardService _clipboardService;
    private readonly IThemeService _themeService;
    private readonly IDiagnosticsLogService _diagnosticsLog;

    private const int LiveProcessesTabIndex = 4;
    private bool _suppressPresetSync;
    private bool _isBusy;
    private bool _isDetailedEditOpen;
    private int _activeDetailedTab;
    private int _selectedOutputTabIndex;
    private TargetScope _targetScope = TargetScope.AllApplications;
    private string _statusText = string.Empty;
    private string _statusKind = "Ready";
    private string _cliPreview = string.Empty;

    private string _profileNameInput = string.Empty;
    private SpoofProfile? _selectedSavedProfile;
    private PresetOptionViewModel? _selectedPreset;
    private DeviceFamilyOptionViewModel? _selectedDeviceFamily;

    private string _targetPath = string.Empty;
    private string _arguments = string.Empty;
    private string _workingDirectory = string.Empty;
    private int _targetArchCode;

    private string _majorText = "10";
    private string _minorText = "0";
    private string _buildText = "26200";
    private string _revisionText = "2894";
    private string _servicePackText = "0";
    private string _displayVersion = "25H2";
    private string _releaseId = "2009";
    private string _productName = "Windows 11 Pro";
    private string _editionId = "Professional";
    private string _extraSystemFiles = string.Empty;

    private bool _spoofPeb = true;
    private bool _spoofSystemFiles = true;
    private bool _spoofRegistry = true;
    private bool _spoofBranding = true;
    private bool _propagateToChildren = true;
    private bool _waitForExit;

    private readonly IGlobalSpoofController? _globalController;
    private readonly IShellContextMenuService? _shellContextMenu;
    private readonly ISystemCleanupService? _systemCleanup;
    private readonly IAppCompatLayerService? _appCompatLayerService;
    private string _globalStatus = string.Empty;
    private string _globalTelemetrySummary = string.Empty;
    private string? _appliedGlobalDraft;
    private DateTimeOffset? _globalStatusUpdatedAt;
    public ExecutableListEditor Exclusions { get; }
    public ExecutableListEditor IfeoTargets { get; }
    public string GlobalAdvancedTitle => _localization.Format("Global_AdvancedTitle", IfeoTargets.Count, GlobalAppRules.Count);
    public string GlobalStatusUpdated => _globalStatusUpdatedAt is { } updated
        ? _localization.Format("Global_StatusUpdated", updated.ToLocalTime().ToString("t", CultureInfo.CurrentCulture))
        : _localization.GetString("Global_StatusUnknown");
    public bool HasPendingGlobalChanges => IsGlobalModeEnabled && _appliedGlobalDraft is not null &&
        _appliedGlobalDraft != SerializeGlobalDraft(BuildGlobalPolicy());
    private SpoofProfile? _globalRuleProfile;
    private string? _editingGlobalRuleTarget;
    private SpoofProfile? _editingGlobalRuleProfile;
    public string GlobalRuleProfileHint => _editingGlobalRuleProfile is { } profile
        ? profile.ProductName + " (" + profile.VersionString + ")"
        : _localization.GetString("Global_RuleProfile");
    public string GlobalRuleActionLabel => _localization.GetString(_editingGlobalRuleTarget is null ? "Global_AddRule" : "List_Update");
    public RelayCommand CancelGlobalRuleEditCommand { get; }
    public SpoofProfile? GlobalRuleProfile
    {
        get => _globalRuleProfile;
        set => SetProperty(ref _globalRuleProfile, value);
    }
    public RelayCommand BrowseGlobalRuleCommand { get; }
    public RelayCommand<GlobalAppRuleItemViewModel> EditGlobalRuleCommand { get; }
    private bool _globalIncludeExisting;
    private bool _globalAllSessions;
    private string _globalRuleTargetInput = string.Empty;
    private bool _globalOnlyMatchingRules;
    private bool _globalPersistAcrossRestarts;
    private GlobalSpoofStatus? _lastGlobalStatus;
    private bool _isGlobalModeEnabled;
    private bool _isContextMenuInstalled;
    private bool _minimizeToTray;
    private CloseBehavior _closeBehavior = CloseBehavior.Ask;
    private bool _alwaysShowTrayIcon = true;
    private bool _hideUnsupportedGlobalProcesses = true;
    private bool _cleanupRemoveService;
    private bool _cleanupRemoveContextMenu;
    private bool _cleanupRemoveIfeo;
    private bool _cleanupRemovePersistedPolicy;
    private bool _cleanupRemoveServiceFiles;
    private bool _cleanupRemoveSavedProfiles;
    private bool _cleanupSelectAll;
    private bool _suppressCleanupSelectAllSync;
    private string _cleanupStatusText = string.Empty;

    public string GlobalStatus { get => _globalStatus; private set => SetProperty(ref _globalStatus, value); }
    public string GlobalTelemetrySummary { get => _globalTelemetrySummary; private set => SetProperty(ref _globalTelemetrySummary, value); }
    public bool GlobalIncludeExisting
    {
        get => _globalIncludeExisting;
        set
        {
            if (SetProperty(ref _globalIncludeExisting, value))
            {
                NotifyGlobalDraft();
            }
        }
    }
    public bool GlobalAllSessions
    {
        get => _globalAllSessions;
        set
        {
            if (SetProperty(ref _globalAllSessions, value))
            {
                NotifyGlobalDraft();
            }
        }
    }
    public string GlobalExcludedPaths { get => Exclusions.Text; set => Exclusions.Replace(value); }
    public string GlobalIfeoTargets { get => IfeoTargets.Text; set => IfeoTargets.Replace(value); }
    public string GlobalRuleTargetInput
    {
        get => _globalRuleTargetInput;
        set
        {
            if (SetProperty(ref _globalRuleTargetInput, value))
            {
                AddGlobalAppRuleCommand.RaiseCanExecuteChanged();
            }
        }
    }
    public bool GlobalOnlyMatchingRules
    {
        get => _globalOnlyMatchingRules;
        set
        {
            if (SetProperty(ref _globalOnlyMatchingRules, value))
            {
                NotifyGlobalDraft();
            }
        }
    }
    public bool GlobalPersistAcrossRestarts
    {
        get => _globalPersistAcrossRestarts;
        set
        {
            if (SetProperty(ref _globalPersistAcrossRestarts, value))
            {
                NotifyGlobalDraft();
            }
        }
    }
    public ObservableCollection<GlobalAppRuleItemViewModel> GlobalAppRules { get; } = [];
    public bool HasGlobalAppRules => GlobalAppRules.Count > 0;
    public ObservableCollection<GlobalProcessItemViewModel> GlobalProcesses { get; } = [];
    public bool HasGlobalProcesses => GlobalProcesses.Count > 0;
    public bool HasAnyGlobalProcesses => (_lastGlobalStatus?.Processes.Count ?? 0) > 0;
    public bool ShowGlobalProcessesEmpty => !HasAnyGlobalProcesses;
    public bool ShowGlobalProcessesFilteredEmpty => HasAnyGlobalProcesses && !HasGlobalProcesses;
    public int UnsupportedGlobalProcessCount => _lastGlobalStatus?.Processes.Count(state => state.Unsupported) ?? 0;
    public string HideUnsupportedGlobalProcessesLabel => _localization.Format("Global_HideUnsupported", UnsupportedGlobalProcessCount);
    public bool HideUnsupportedGlobalProcesses
    {
        get => _hideUnsupportedGlobalProcesses;
        set
        {
            if (SetProperty(ref _hideUnsupportedGlobalProcesses, value))
            {
                RebuildVisibleGlobalProcesses();
                PersistSettings();
            }
        }
    }
    public string ActiveCompatLayerToken => WindowsCompatLayerMapper.TryResolveLayerToken(BuildCurrentProfile(), out var token) ? token : string.Empty;
    public bool HasActiveCompatLayerToken => !string.IsNullOrEmpty(ActiveCompatLayerToken);
    public string ApplyCompatLayerActionLabel => HasActiveCompatLayerToken ? _localization.Format("Global_Action_CompatLayer", ActiveCompatLayerToken) : string.Empty;
    public bool IsGlobalScope => _targetScope == TargetScope.MachineWide;
    public bool IsGlobalModeEnabled
    {
        get => _isGlobalModeEnabled;
        private set
        {
            if (SetProperty(ref _isGlobalModeEnabled, value))
            {
                NotifyGlobalDraft();
            }
        }
    }
    public bool ShowSeparateGlobalStop => IsGlobalScope && HasPendingGlobalChanges;
    public bool IsGlobalStopPrimary => IsGlobalScope && IsGlobalModeEnabled && !HasPendingGlobalChanges;
    public bool IsContextMenuInstalled
    {
        get => _isContextMenuInstalled;
        private set
        {
            if (SetProperty(ref _isContextMenuInstalled, value))
            {
                OnPropertyChanged(nameof(ContextMenuStatusText));
                InstallContextMenuCommand.RaiseCanExecuteChanged();
                UninstallContextMenuCommand.RaiseCanExecuteChanged();
            }
        }
    }
    public string ContextMenuStatusText => _localization.GetString(
        IsContextMenuInstalled ? "ContextMenu_Installed" : "ContextMenu_NotInstalled");
    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set
        {
            if (SetProperty(ref _minimizeToTray, value))
            {
                if (value)
                {
                    CloseBehavior = CloseBehavior.MinimizeToTray;
                }
                else if (CloseBehavior == CloseBehavior.MinimizeToTray)
                {
                    CloseBehavior = CloseBehavior.ExitCompletely;
                }
                else
                {
                    PersistSettings();
                }
            }
        }
    }
    public CloseBehavior CloseBehavior
    {
        get => _closeBehavior;
        set
        {
            if (SetProperty(ref _closeBehavior, value))
            {
                var minimize = value == CloseBehavior.MinimizeToTray;
                if (_minimizeToTray != minimize)
                {
                    _minimizeToTray = minimize;
                    OnPropertyChanged(nameof(MinimizeToTray));
                }

                PersistSettings();
            }
        }
    }
    public bool AlwaysShowTrayIcon
    {
        get => _alwaysShowTrayIcon;
        set
        {
            if (SetProperty(ref _alwaysShowTrayIcon, value))
            {
                PersistSettings();
            }
        }
    }
    public bool CleanupRemoveService
    {
        get => _cleanupRemoveService;
        set
        {
            if (SetProperty(ref _cleanupRemoveService, value))
            {
                SyncCleanupSelectionState();
            }
        }
    }
    public bool CleanupRemoveContextMenu
    {
        get => _cleanupRemoveContextMenu;
        set
        {
            if (SetProperty(ref _cleanupRemoveContextMenu, value))
            {
                SyncCleanupSelectionState();
            }
        }
    }
    public bool CleanupRemoveIfeo
    {
        get => _cleanupRemoveIfeo;
        set
        {
            if (SetProperty(ref _cleanupRemoveIfeo, value))
            {
                SyncCleanupSelectionState();
            }
        }
    }
    public bool CleanupRemovePersistedPolicy
    {
        get => _cleanupRemovePersistedPolicy;
        set
        {
            if (SetProperty(ref _cleanupRemovePersistedPolicy, value))
            {
                SyncCleanupSelectionState();
            }
        }
    }
    public bool CleanupRemoveServiceFiles
    {
        get => _cleanupRemoveServiceFiles;
        set
        {
            if (SetProperty(ref _cleanupRemoveServiceFiles, value))
            {
                SyncCleanupSelectionState();
            }
        }
    }
    public bool CleanupRemoveSavedProfiles
    {
        get => _cleanupRemoveSavedProfiles;
        set
        {
            if (SetProperty(ref _cleanupRemoveSavedProfiles, value))
            {
                SyncCleanupSelectionState();
            }
        }
    }
    public bool CleanupSelectAll
    {
        get => _cleanupSelectAll;
        set
        {
            if (SetProperty(ref _cleanupSelectAll, value) && !_suppressCleanupSelectAllSync)
            {
                _suppressCleanupSelectAllSync = true;
                CleanupRemoveService = value;
                CleanupRemoveContextMenu = value;
                CleanupRemoveIfeo = value;
                CleanupRemovePersistedPolicy = value;
                CleanupRemoveServiceFiles = value;
                CleanupRemoveSavedProfiles = value;
                _suppressCleanupSelectAllSync = false;
                OnPropertyChanged(nameof(CanExecuteCleanup));
                ExecuteSystemCleanupCommand.RaiseCanExecuteChanged();
            }
        }
    }
    public bool CanExecuteCleanup => !IsBusy && (
        CleanupRemoveService ||
        CleanupRemoveContextMenu ||
        CleanupRemoveIfeo ||
        CleanupRemovePersistedPolicy ||
        CleanupRemoveServiceFiles ||
        CleanupRemoveSavedProfiles);
    public string CleanupStatusText { get => _cleanupStatusText; private set => SetProperty(ref _cleanupStatusText, value); }
    public RelayCommand SelectGlobalScopeCommand { get; }
    public AsyncRelayCommand LaunchGlobalApplicationCommand { get; }
    public AsyncRelayCommand StartGlobalCommand { get; }
    public AsyncRelayCommand StopGlobalCommand { get; }
    public AsyncRelayCommand RefreshGlobalCommand { get; }
    public RelayCommand AddGlobalAppRuleCommand { get; }
    public RelayCommand<GlobalAppRuleItemViewModel> RemoveGlobalAppRuleCommand { get; }
    public RelayCommand<GlobalProcessItemViewModel> ExcludeGlobalProcessCommand { get; }
    public RelayCommand<GlobalProcessItemViewModel> AddGlobalProcessIfeoCommand { get; }
    public RelayCommand<GlobalProcessItemViewModel> AddGlobalProcessRuleCommand { get; }
    public ICommand ApplyGlobalProcessCompatLayerCommand { get; }
    public RelayCommand InstallContextMenuCommand { get; }
    public RelayCommand UninstallContextMenuCommand { get; }
    public AsyncRelayCommand ExecuteSystemCleanupCommand { get; }
    private readonly HostOsInfo _hostOsInfo;

    public MainViewModel(
        ILocalizationService localization,
        IPresetCatalog presetCatalog,
        IProfileRepository profileRepository,
        ISettingsRepository settingsRepository,
        IProfileValidator validator,
        ISpoofLauncher launcher,
        IVerificationService verificationService,
        ICliCommandFormatter cliCommandFormatter,
        IDialogService dialogService,
        IClipboardService clipboardService,
        IThemeService themeService,
        IDiagnosticsLogService diagnosticsLog,
        IGlobalSpoofController? globalController = null,
        IShellContextMenuService? shellContextMenu = null,
        ISystemCleanupService? systemCleanup = null,
        IGlobalStatusReader? globalStatusReader = null,
        IAppCompatLayerService? appCompatLayerService = null)
    {
        _globalController = globalController;
        _shellContextMenu = shellContextMenu;
        _systemCleanup = systemCleanup;
        _appCompatLayerService = appCompatLayerService;
        _localization = localization;
        _presetCatalog = presetCatalog;
        _profileRepository = profileRepository;
        _settingsRepository = settingsRepository;
        _validator = validator;
        _launcher = launcher;
        _verificationService = verificationService;
        _cliCommandFormatter = cliCommandFormatter;
        _dialogService = dialogService;
        _clipboardService = clipboardService;
        _themeService = themeService;
        _diagnosticsLog = diagnosticsLog;

        Exclusions = new(true, dialogService, localization, clipboardService, maxItems: 64);
        IfeoTargets = new(false, dialogService, localization, clipboardService);
        Exclusions.Changed += (_, _) => NotifyGlobalDraft();
        IfeoTargets.Changed += (_, _) => NotifyGlobalDraft();
        GlobalAppRules.CollectionChanged += (_, _) => NotifyGlobalDraft();
        BrowseGlobalRuleCommand = new RelayCommand(() =>
        {
            if (_dialogService.BrowseExecutable(_localization.GetString("Dialog_ExeFilter")) is { } path)
            {
                GlobalRuleTargetInput = path;
            }
        });
        CancelGlobalRuleEditCommand = new RelayCommand(ResetGlobalRuleEditor);
        EditGlobalRuleCommand = new RelayCommand<GlobalAppRuleItemViewModel>(item =>
        {
            if (item is not null)
            {
                _editingGlobalRuleTarget = item.Target;
                GlobalRuleTargetInput = item.Target;
                _editingGlobalRuleProfile = item.Profile;
                GlobalRuleProfile = null;
                OnPropertyChanged(nameof(GlobalRuleProfileHint));
                OnPropertyChanged(nameof(GlobalRuleActionLabel));
            }
        });

        Loc = new LocalizationProxy(_localization);
        _localization.LanguageChanged += OnLanguageChanged;
        _themeService.ThemeChanged += OnThemeChanged;
        _diagnosticsLog.EntryAdded += OnLogEntryAdded;
        _diagnosticsLog.Cleared += OnLogCleared;

        _hostOsInfo = _launcher.GetHostOsVersion();

        Languages = new ObservableCollection<LanguageOptionViewModel>(
            _localization.AvailableLanguages.Select(code => new LanguageOptionViewModel(
                code,
                _localization.GetLanguageDisplayName(code),
                string.Equals(code, _localization.CurrentLanguage, StringComparison.OrdinalIgnoreCase))));

        Presets = new ObservableCollection<PresetOptionViewModel>(
            _presetCatalog.GetAll().Select(p => new PresetOptionViewModel(p, _localization)));

        DeviceFamilies = new ObservableCollection<DeviceFamilyOptionViewModel>
        {
            new(3, "DeviceFamily_Desktop", _localization),
            new(4, "DeviceFamily_Server", _localization),
            new(5, "DeviceFamily_Xbox", _localization),
            new(10, "DeviceFamily_Team", _localization),
            new(11, "DeviceFamily_IoT", _localization)
        };

        SavedProfiles = new ObservableCollection<SpoofProfile>(_profileRepository.LoadProfiles());
        VerificationChecks = [];
        LogEntries = [];

        LaunchCommand = new AsyncRelayCommand(ExecuteLaunchAsync, () => !IsBusy && (IsGlobalScope || IsAllApplicationsScope || CanLaunchTarget), HandleUnexpectedCommandError);
        VerifyCommand = new AsyncRelayCommand(ExecuteVerifyAsync, () => !IsBusy, HandleUnexpectedCommandError);
        ClearLogCommand = new RelayCommand(ExecuteClearLog);
        SaveProfileCommand = new RelayCommand(ExecuteSaveProfile);
        DeleteProfileCommand = new RelayCommand(ExecuteDeleteProfile, () => SelectedSavedProfile is not null);
        ImportProfileCommand = new RelayCommand(ExecuteImportProfile);
        ExportProfileCommand = new RelayCommand(ExecuteExportProfile);
        BrowseTargetCommand = new RelayCommand(ExecuteBrowseTarget);
        BrowseWorkingDirectoryCommand = new RelayCommand(ExecuteBrowseWorkingDirectory);
        CopyCliCommand = new RelayCommand(ExecuteCopyCli);
        ToggleThemeCommand = new RelayCommand(ExecuteToggleTheme);
        SelectLanguageCommand = new RelayCommand<string>(ExecuteSelectLanguage);
        EnableAllLayersCommand = new RelayCommand(ExecuteEnableAllLayers);
        EnableMinimalLayersCommand = new RelayCommand(ExecuteEnableMinimalLayers);
        ResetPresetCommand = new RelayCommand(ExecuteResetPreset);
        ToggleDetailedEditCommand = new RelayCommand(ExecuteToggleDetailedEdit);
        SelectDetailedTabCommand = new RelayCommand<string>(ExecuteSelectDetailedTab);
        SelectGlobalScopeCommand = new RelayCommand(() => TargetScope = TargetScope.MachineWide);
        LaunchGlobalApplicationCommand = new AsyncRelayCommand(ExecuteGlobalApplicationAsync, () => !IsBusy, HandleUnexpectedCommandError);
        StartGlobalCommand = new AsyncRelayCommand(() => ExecuteGlobalAsync("enable"), () => !IsBusy, HandleUnexpectedCommandError);
        StopGlobalCommand = new AsyncRelayCommand(() => ExecuteGlobalAsync("disable"), () => !IsBusy, HandleUnexpectedCommandError);
        RefreshGlobalCommand = new AsyncRelayCommand(() => ExecuteGlobalAsync("status"), () => !IsBusy, HandleUnexpectedCommandError);
        AddGlobalAppRuleCommand = new RelayCommand(ExecuteAddGlobalAppRule, () => !string.IsNullOrWhiteSpace(GlobalRuleTargetInput));
        RemoveGlobalAppRuleCommand = new RelayCommand<GlobalAppRuleItemViewModel>(ExecuteRemoveGlobalAppRule);
        ExcludeGlobalProcessCommand = new RelayCommand<GlobalProcessItemViewModel>(ExecuteExcludeGlobalProcess);
        AddGlobalProcessIfeoCommand = new RelayCommand<GlobalProcessItemViewModel>(ExecuteAddGlobalProcessIfeo);
        AddGlobalProcessRuleCommand = new RelayCommand<GlobalProcessItemViewModel>(ExecuteAddGlobalProcessRule);
        ApplyGlobalProcessCompatLayerCommand = new RelayCommand<GlobalProcessItemViewModel>(ExecuteApplyGlobalProcessCompatLayer);
        InstallContextMenuCommand = new RelayCommand(ExecuteInstallContextMenu, () => _shellContextMenu is not null && !IsBusy);
        UninstallContextMenuCommand = new RelayCommand(ExecuteUninstallContextMenu, () => _shellContextMenu is not null && !IsBusy);
        ExecuteSystemCleanupCommand = new AsyncRelayCommand(ExecuteSystemCleanupAsync, () => CanExecuteCleanup, HandleUnexpectedCommandError);
        SelectAllApplicationsScopeCommand = new RelayCommand(() => TargetScope = TargetScope.AllApplications);
        SelectSpecificApplicationScopeCommand = new RelayCommand(() => TargetScope = TargetScope.SpecificApplication);

        _selectedDeviceFamily = DeviceFamilies[0];
        var defaultPreset = Presets.FirstOrDefault(p => p.Id == "win11_25h2") ?? Presets.FirstOrDefault();
        if (defaultPreset is not null)
        {
            _suppressPresetSync = true;
            _selectedPreset = defaultPreset;
            ApplyPresetToFields(defaultPreset.Preset);
            _suppressPresetSync = false;
        }

        var settings = _settingsRepository.LoadSettings();
        _themeService.ApplyTheme(settings.Theme);
        _closeBehavior = settings.CloseBehavior == CloseBehavior.Ask && settings.MinimizeToTray
            ? CloseBehavior.MinimizeToTray
            : settings.CloseBehavior;
        _minimizeToTray = _closeBehavior == CloseBehavior.MinimizeToTray || settings.MinimizeToTray;
        _alwaysShowTrayIcon = settings.AlwaysShowTrayIcon;
        _hideUnsupportedGlobalProcesses = settings.HideUnsupportedGlobalProcesses;
        _isContextMenuInstalled = shellContextMenu?.IsInstalled() ?? false;
        if (globalStatusReader is not null && globalStatusReader.TryReadLiveEnabled(out var liveEnabled) && liveEnabled)
        {
            _isGlobalModeEnabled = true;
        }

        if (!string.IsNullOrWhiteSpace(settings.LastProfileName))
        {
            var lastProfile = SavedProfiles.FirstOrDefault(p =>
                string.Equals(p.Name, settings.LastProfileName, StringComparison.OrdinalIgnoreCase));
            if (lastProfile is not null)
            {
                SelectedSavedProfile = lastProfile;
            }
        }

        if (string.IsNullOrWhiteSpace(TargetPath) && !string.IsNullOrWhiteSpace(settings.LastTargetPath))
        {
            TargetPath = settings.LastTargetPath;
        }

        UpdateCliPreview();
        _appliedGlobalDraft = SerializeGlobalDraft(BuildGlobalPolicy());
        _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.Format("Log_AppInitialized", HostOsVersion));
    }

    public LocalizationProxy Loc { get; }
    public ILocalizationService LocalizationService => _localization;

    public ObservableCollection<LanguageOptionViewModel> Languages { get; }
    public ObservableCollection<PresetOptionViewModel> Presets { get; }
    public ObservableCollection<DeviceFamilyOptionViewModel> DeviceFamilies { get; }
    public ObservableCollection<SpoofProfile> SavedProfiles { get; }
    public ObservableCollection<ProbeCheckItemViewModel> VerificationChecks { get; }
    public ObservableCollection<DiagnosticLogEntryViewModel> LogEntries { get; }

    public AsyncRelayCommand LaunchCommand { get; }
    public AsyncRelayCommand VerifyCommand { get; }
    public RelayCommand ClearLogCommand { get; }
    public RelayCommand SaveProfileCommand { get; }
    public RelayCommand DeleteProfileCommand { get; }
    public RelayCommand ImportProfileCommand { get; }
    public RelayCommand ExportProfileCommand { get; }
    public RelayCommand BrowseTargetCommand { get; }
    public RelayCommand BrowseWorkingDirectoryCommand { get; }
    public RelayCommand CopyCliCommand { get; }
    public RelayCommand ToggleThemeCommand { get; }
    public RelayCommand<string> SelectLanguageCommand { get; }
    public RelayCommand EnableAllLayersCommand { get; }
    public RelayCommand EnableMinimalLayersCommand { get; }
    public RelayCommand ResetPresetCommand { get; }
    public RelayCommand ToggleDetailedEditCommand { get; }
    public RelayCommand<string> SelectDetailedTabCommand { get; }
    public RelayCommand SelectAllApplicationsScopeCommand { get; }
    public RelayCommand SelectSpecificApplicationScopeCommand { get; }

    public string HostOsVersion => _hostOsInfo.FormatVersion(_localization.GetString("Value_Unknown"));
    public string CurrentLanguage
    {
        get => _localization.CurrentLanguage;
        set => ExecuteSelectLanguage(value);
    }
    public bool IsDarkTheme => _themeService.CurrentTheme == AppTheme.Dark;
    public string ThemeLabel => _localization.GetString(IsDarkTheme ? "Theme_Dark" : "Theme_Light");
    private bool _isVerifying;

    public bool IsVerifying
    {
        get => _isVerifying;
        private set => SetProperty(ref _isVerifying, value);
    }

    private string _profileWarningText = string.Empty;

    public string ProfileWarningText
    {
        get => _profileWarningText;
        private set => SetProperty(ref _profileWarningText, value);
    }

    public bool HasVerificationChecks => VerificationChecks.Count > 0;
    public string DiagnosticsLog => _diagnosticsLog.FormatPlainText();

    public TargetScope TargetScope
    {
        get => _targetScope;
        set
        {
            if (SetProperty(ref _targetScope, value))
            {
                OnPropertyChanged(nameof(IsGlobalScope));
                OnPropertyChanged(nameof(ShowSeparateGlobalStop));
                OnPropertyChanged(nameof(IsGlobalStopPrimary));
                OnPropertyChanged(nameof(IsAllApplicationsScope));
                OnPropertyChanged(nameof(IsSpecificApplicationScope));
                OnPropertyChanged(nameof(EffectivePropagateToChildren));
                OnPropertyChanged(nameof(ScopeHintText));
                OnPropertyChanged(nameof(LaunchButtonLabel));
                if (!IsGlobalScope && SelectedOutputTabIndex == LiveProcessesTabIndex)
                {
                    SelectedOutputTabIndex = 0;
                }
                LaunchCommand.RaiseCanExecuteChanged();
                UpdateCliPreview();
            }
        }
    }

    public bool IsAllApplicationsScope => _targetScope == TargetScope.AllApplications;
    public bool IsSpecificApplicationScope => _targetScope == TargetScope.SpecificApplication;

    private bool CanLaunchTarget => TargetArchCode is 32 or 64 &&
        string.Equals(Path.GetExtension(TargetPath.Trim()), ".exe", StringComparison.OrdinalIgnoreCase);

    public string TargetLaunchHint => !string.IsNullOrWhiteSpace(TargetPath) && !CanLaunchTarget
        ? _localization.GetString("Hint_LaunchInvalidTarget")
        : string.Empty;

    public string ScopeHintText => _localization.GetString(
        IsGlobalScope ? "Global_Hint" : IsAllApplicationsScope ? "Scope_AllHint" : "Scope_SpecificHint");

    public string LaunchButtonLabel => _localization.GetString(
        IsGlobalScope
            ? (HasPendingGlobalChanges ? "Global_ApplyChanges" : IsGlobalModeEnabled ? "Global_Disable" : "Global_Enable")
            : IsAllApplicationsScope ? "Button_OpenCommandPrompt" : "Button_Launch");

    public bool IsDetailedEditOpen
    {
        get => _isDetailedEditOpen;
        set
        {
            if (SetProperty(ref _isDetailedEditOpen, value))
            {
                OnPropertyChanged(nameof(DetailedEditButtonLabel));
            }
        }
    }

    public string DetailedEditButtonLabel => _localization.GetString(
        IsDetailedEditOpen ? "Button_HideDetails" : "Button_DetailedEdit");

    public int ActiveDetailedTab
    {
        get => _activeDetailedTab;
        set
        {
            if (SetProperty(ref _activeDetailedTab, value))
            {
                OnPropertyChanged(nameof(IsVersionTabSelected));
                OnPropertyChanged(nameof(IsLayersTabSelected));
                OnPropertyChanged(nameof(IsProfilesTabSelected));
            }
        }
    }

    public bool IsVersionTabSelected => _activeDetailedTab == 0;
    public bool IsLayersTabSelected => _activeDetailedTab == 1;
    public bool IsProfilesTabSelected => _activeDetailedTab == 2;

    public int SelectedOutputTabIndex
    {
        get => _selectedOutputTabIndex;
        set => SetProperty(ref _selectedOutputTabIndex, value);
    }

    public string ActiveVersionSummary
    {
        get
        {
            var version = $"{MajorText.Trim()}.{MinorText.Trim()}.{BuildText.Trim()}.{RevisionText.Trim()}";
            var parts = new List<string> { version };
            if (!string.IsNullOrWhiteSpace(DisplayVersion))
            {
                parts.Add(DisplayVersion.Trim());
            }
            if (!string.IsNullOrWhiteSpace(ProductName))
            {
                parts.Add(ProductName.Trim());
            }
            return string.Join(" · ", parts);
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                LaunchCommand.RaiseCanExecuteChanged();
                VerifyCommand.RaiseCanExecuteChanged();
                LaunchGlobalApplicationCommand.RaiseCanExecuteChanged();
                StartGlobalCommand.RaiseCanExecuteChanged();
                StopGlobalCommand.RaiseCanExecuteChanged();
                RefreshGlobalCommand.RaiseCanExecuteChanged();
                InstallContextMenuCommand.RaiseCanExecuteChanged();
                UninstallContextMenuCommand.RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(CanExecuteCleanup));
                ExecuteSystemCleanupCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string StatusKind
    {
        get => _statusKind;
        private set => SetProperty(ref _statusKind, value);
    }

    public string CliPreview
    {
        get => _cliPreview;
        private set => SetProperty(ref _cliPreview, value);
    }

    public string ProfileNameInput
    {
        get => _profileNameInput;
        set => SetProperty(ref _profileNameInput, value);
    }

    public SpoofProfile? SelectedSavedProfile
    {
        get => _selectedSavedProfile;
        set
        {
            if (SetProperty(ref _selectedSavedProfile, value))
            {
                DeleteProfileCommand.RaiseCanExecuteChanged();
                if (value is not null)
                {
                    LoadProfileToUi(value);
                    ProfileNameInput = value.Name;
                    PersistSettings();
                    _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.Format("Log_ProfileLoaded", value.Name));
                }
            }
        }
    }

    public PresetOptionViewModel? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (SetProperty(ref _selectedPreset, value) && value is not null && !_suppressPresetSync)
            {
                if (string.Equals(value.Id, "custom", StringComparison.OrdinalIgnoreCase))
                {
                    IsDetailedEditOpen = true;
                }
                ApplyPresetToFields(value.Preset);
                OnPropertyChanged(nameof(SelectedPresetDescription));
                OnPropertyChanged(nameof(ActiveVersionSummary));
                UpdateCliPreview();
                _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.Format("Log_PresetApplied", value.DisplayName));
            }
            else
            {
                OnPropertyChanged(nameof(SelectedPresetDescription));
                OnPropertyChanged(nameof(ActiveVersionSummary));
                UpdateCliPreview();
            }
        }
    }

    public string SelectedPresetDescription => SelectedPreset?.Description ?? string.Empty;

    public DeviceFamilyOptionViewModel? SelectedDeviceFamily
    {
        get => _selectedDeviceFamily;
        set
        {
            if (SetProperty(ref _selectedDeviceFamily, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public string TargetPath
    {
        get => _targetPath;
        set
        {
            if (SetProperty(ref _targetPath, value))
            {
                UpdateTargetArchitecture();
                OnPropertyChanged(nameof(TargetLaunchHint));
                LaunchCommand.RaiseCanExecuteChanged();
                UpdateCliPreview();
            }
        }
    }

    public string Arguments
    {
        get => _arguments;
        set
        {
            if (SetProperty(ref _arguments, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public string WorkingDirectory
    {
        get => _workingDirectory;
        set
        {
            if (SetProperty(ref _workingDirectory, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public int TargetArchCode
    {
        get => _targetArchCode;
        private set
        {
            if (SetProperty(ref _targetArchCode, value))
            {
                OnPropertyChanged(nameof(TargetArchLabel));
            }
        }
    }

    public string TargetArchLabel => TargetArchCode switch
    {
        64 => _localization.GetString("Arch_64"),
        32 => _localization.GetString("Arch_32"),
        _ => string.Empty
    };

    public string MajorText
    {
        get => _majorText;
        set
        {
            if (SetProperty(ref _majorText, value))
            {
                OnPropertyChanged(nameof(ActiveVersionSummary));
                UpdateCliPreview();
            }
        }
    }

    public string MinorText
    {
        get => _minorText;
        set
        {
            if (SetProperty(ref _minorText, value))
            {
                OnPropertyChanged(nameof(ActiveVersionSummary));
                UpdateCliPreview();
            }
        }
    }

    public string BuildText
    {
        get => _buildText;
        set
        {
            if (SetProperty(ref _buildText, value))
            {
                OnPropertyChanged(nameof(ActiveVersionSummary));
                UpdateCliPreview();
            }
        }
    }

    public string RevisionText
    {
        get => _revisionText;
        set
        {
            if (SetProperty(ref _revisionText, value))
            {
                OnPropertyChanged(nameof(ActiveVersionSummary));
                UpdateCliPreview();
            }
        }
    }

    public string ServicePackText
    {
        get => _servicePackText;
        set
        {
            if (SetProperty(ref _servicePackText, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public string DisplayVersion
    {
        get => _displayVersion;
        set
        {
            if (SetProperty(ref _displayVersion, value))
            {
                OnPropertyChanged(nameof(ActiveVersionSummary));
                UpdateCliPreview();
            }
        }
    }

    public string ReleaseId
    {
        get => _releaseId;
        set
        {
            if (SetProperty(ref _releaseId, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public string ProductName
    {
        get => _productName;
        set
        {
            if (SetProperty(ref _productName, value))
            {
                OnPropertyChanged(nameof(ActiveVersionSummary));
                UpdateCliPreview();
            }
        }
    }

    public string EditionId
    {
        get => _editionId;
        set
        {
            if (SetProperty(ref _editionId, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public string ExtraSystemFiles
    {
        get => _extraSystemFiles;
        set
        {
            if (SetProperty(ref _extraSystemFiles, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public bool SpoofPeb
    {
        get => _spoofPeb;
        set
        {
            if (SetProperty(ref _spoofPeb, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public bool SpoofSystemFiles
    {
        get => _spoofSystemFiles;
        set
        {
            if (SetProperty(ref _spoofSystemFiles, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public bool SpoofRegistry
    {
        get => _spoofRegistry;
        set
        {
            if (SetProperty(ref _spoofRegistry, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public bool SpoofBranding
    {
        get => _spoofBranding;
        set
        {
            if (SetProperty(ref _spoofBranding, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public bool PropagateToChildren
    {
        get => _propagateToChildren;
        set
        {
            if (SetProperty(ref _propagateToChildren, value))
            {
                OnPropertyChanged(nameof(EffectivePropagateToChildren));
                UpdateCliPreview();
            }
        }
    }

    public bool EffectivePropagateToChildren
    {
        get => IsAllApplicationsScope || PropagateToChildren;
        set
        {
            if (IsSpecificApplicationScope)
            {
                PropagateToChildren = value;
            }
        }
    }

    public bool WaitForExit
    {
        get => _waitForExit;
        set
        {
            if (SetProperty(ref _waitForExit, value))
            {
                UpdateCliPreview();
            }
        }
    }

    public void SetTargetFromDrop(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        TargetScope = TargetScope.SpecificApplication;
        TargetPath = filePath;
        if (string.IsNullOrWhiteSpace(WorkingDirectory))
        {
            WorkingDirectory = Path.GetDirectoryName(filePath) ?? string.Empty;
        }

        _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.Format("Log_TargetDropped", filePath));
    }

    public SpoofProfile BuildCurrentProfile()
    {
        _ = uint.TryParse(MajorText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var major);
        _ = uint.TryParse(MinorText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var minor);
        _ = uint.TryParse(BuildText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var build);
        _ = uint.TryParse(RevisionText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var revision);
        _ = uint.TryParse(ServicePackText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var servicePack);

        var flags = SpoofLayerFlags.None;
        if (SpoofPeb)
        {
            flags |= SpoofLayerFlags.SpoofPeb;
        }
        if (SpoofSystemFiles)
        {
            flags |= SpoofLayerFlags.SpoofSystemFiles;
        }
        if (SpoofRegistry)
        {
            flags |= SpoofLayerFlags.SpoofRegistry;
        }
        if (SpoofBranding)
        {
            flags |= SpoofLayerFlags.SpoofBranding;
        }
        if (EffectivePropagateToChildren)
        {
            flags |= SpoofLayerFlags.PropagateToChildren;
        }

        return new SpoofProfile
        {
            Name = ProfileNameInput.Trim(),
            PresetId = SelectedPreset?.Id ?? "custom",
            Major = major,
            Minor = minor,
            Build = build,
            Revision = revision,
            ServicePack = servicePack,
            DeviceFamily = SelectedDeviceFamily?.Value ?? 3u,
            DisplayVersion = DisplayVersion.Trim(),
            ReleaseId = ReleaseId.Trim(),
            ProductName = ProductName.Trim(),
            EditionId = EditionId.Trim(),
            ExtraSystemFiles = ExtraSystemFiles.Trim(),
            Flags = flags,
            TargetScope = TargetScope,
            TargetPath = IsSpecificApplicationScope ? TargetPath.Trim() : string.Empty,
            Arguments = IsSpecificApplicationScope ? Arguments : string.Empty,
            WorkingDirectory = IsSpecificApplicationScope ? WorkingDirectory.Trim() : string.Empty,
            WaitForExit = WaitForExit
        };
    }

    private void UpdateTargetArchitecture()
    {
        TargetArchCode = _launcher.DetectPeArchitecture(TargetPath.Trim());
    }

    private void UpdateCliPreview()
    {
        if (_cliCommandFormatter is null)
        {
            return;
        }

        var profile = BuildCurrentProfile();
        CliPreview = _cliCommandFormatter.FormatCommand(profile);
        NotifyGlobalDraft();
        OnPropertyChanged(nameof(ActiveCompatLayerToken));
        OnPropertyChanged(nameof(HasActiveCompatLayerToken));
        OnPropertyChanged(nameof(ApplyCompatLayerActionLabel));
        ProfileWarningText = string.Join(Environment.NewLine, _validator.GetVersionWarnings(profile)
            .Select(warning => _localization.GetString(warning.MessageKey)));
    }

    private void LoadProfileToUi(SpoofProfile profile)
    {
        _suppressPresetSync = true;
        var matchedPreset = Presets.FirstOrDefault(p =>
            string.Equals(p.Id, profile.PresetId, StringComparison.OrdinalIgnoreCase)) ?? Presets.FirstOrDefault();
        SelectedPreset = matchedPreset;
        _suppressPresetSync = false;

        MajorText = profile.Major.ToString(CultureInfo.InvariantCulture);
        MinorText = profile.Minor.ToString(CultureInfo.InvariantCulture);
        BuildText = profile.Build.ToString(CultureInfo.InvariantCulture);
        RevisionText = profile.Revision.ToString(CultureInfo.InvariantCulture);
        ServicePackText = profile.ServicePack.ToString(CultureInfo.InvariantCulture);

        var family = DeviceFamilies.FirstOrDefault(d => d.Value == profile.DeviceFamily) ?? DeviceFamilies[0];
        SelectedDeviceFamily = family;

        DisplayVersion = profile.DisplayVersion;
        ReleaseId = profile.ReleaseId;
        ProductName = profile.ProductName;
        EditionId = profile.EditionId;
        ExtraSystemFiles = profile.ExtraSystemFiles;

        SpoofPeb = profile.Flags.HasFlag(SpoofLayerFlags.SpoofPeb);
        SpoofSystemFiles = profile.Flags.HasFlag(SpoofLayerFlags.SpoofSystemFiles);
        SpoofRegistry = profile.Flags.HasFlag(SpoofLayerFlags.SpoofRegistry);
        SpoofBranding = profile.Flags.HasFlag(SpoofLayerFlags.SpoofBranding);
        PropagateToChildren = profile.Flags.HasFlag(SpoofLayerFlags.PropagateToChildren);

        TargetScope = profile.TargetScope;
        TargetPath = profile.TargetPath;
        Arguments = profile.Arguments;
        WorkingDirectory = profile.WorkingDirectory;
        WaitForExit = profile.WaitForExit;

        OnPropertyChanged(nameof(ActiveVersionSummary));
        UpdateCliPreview();
    }

    private void ApplyPresetToFields(OsPreset preset)
    {
        if (string.Equals(preset.Id, "custom", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        MajorText = preset.Major.ToString(CultureInfo.InvariantCulture);
        MinorText = preset.Minor.ToString(CultureInfo.InvariantCulture);
        BuildText = preset.Build.ToString(CultureInfo.InvariantCulture);
        RevisionText = preset.Revision.ToString(CultureInfo.InvariantCulture);
        ServicePackText = preset.ServicePack.ToString(CultureInfo.InvariantCulture);
        DisplayVersion = preset.DisplayVersion;
        ReleaseId = preset.ReleaseId;
        ProductName = preset.ProductName;
        EditionId = preset.EditionId;

        var family = DeviceFamilies.FirstOrDefault(d => d.Value == preset.DeviceFamily);
        if (family is not null)
        {
            SelectedDeviceFamily = family;
        }
    }

    private async Task<bool> ExecuteGlobalAsync(string operation)
    {
        if (_globalController is null)
        {
            _lastGlobalStatus = null;
            StatusKind = "Error";
            GlobalStatus = _localization.GetString("Global_Hint");
            GlobalTelemetrySummary = string.Empty;
            return false;
        }
        IsBusy = true;
        try
        {
            var profile = BuildCurrentProfile();
            if (operation == "enable")
            {
                var validation = _validator.Validate(profile, false);
                if (!validation.IsValid)
                {
                    LogValidationErrors(validation);
                    StatusKind = "Error";
                    StatusText = _localization.GetString(validation.Errors[0].MessageKey);
                    return false;
                }
            }
            using var currentProcess = System.Diagnostics.Process.GetCurrentProcess();
            var policy = operation == "enable"
                ? BuildGlobalPolicy() with { SessionId = GlobalAllSessions ? null : currentProcess.SessionId }
                : null;
            if (operation == "enable")
            {
                GlobalStatus = _localization.GetString("Global_Preparing");
                GlobalTelemetrySummary = string.Empty;
                StatusText = GlobalStatus;
                StatusKind = "Working";
            }
            var response = await _globalController.ExecuteAsync(new(operation, policy));
            if (response.Error == 0)
            {
                _globalStatusUpdatedAt = DateTimeOffset.Now;
                if (policy is not null)
                {
                    _appliedGlobalDraft = SerializeGlobalDraft(policy);
                }
            }
            ApplyGlobalStatus(response.Status);
            NotifyGlobalDraft();
            if (response.Error == 0)
            {
                StatusKind = "Success";
                StatusText = GlobalStatus;
            }
            else
            {
                StatusKind = "Error";
                var baseError = _localization.Format("Global_Error", response.Error);
                if (!string.IsNullOrWhiteSpace(response.ErrorDetail))
                {
                    StatusText = $"{baseError} — {response.ErrorDetail}";
                    _diagnosticsLog.Log(DiagnosticSeverity.Error, $"{baseError} ({response.ErrorDetail})");
                }
                else
                {
                    StatusText = baseError;
                    _diagnosticsLog.Log(DiagnosticSeverity.Error, baseError);
                }
            }
            if (!string.IsNullOrEmpty(GlobalTelemetrySummary))
            {
                _diagnosticsLog.Log(DiagnosticSeverity.Info, GlobalTelemetrySummary);
            }
            foreach (var state in response.Status.Processes)
            {
                _diagnosticsLog.Log(state.Error == 0 ? DiagnosticSeverity.Info : DiagnosticSeverity.Error,
                    _localization.Format("Global_ProcessMode", state.ProcessId, state.Path, _localization.GetString(state.StatusKey), _localization.GetString(state.CaptureModeKey), state.Error));
            }
            return response.Error == 0;
        }
        catch (Exception exception) when (exception is System.IO.IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _lastGlobalStatus = null;
            GlobalTelemetrySummary = string.Empty;
            StatusKind = "Error";
            GlobalStatus = exception is System.ComponentModel.Win32Exception { NativeErrorCode: 1223 }
                ? _localization.GetString("Global_Cancelled")
                : _localization.Format("Global_Unavailable", exception.Message);
            StatusText = GlobalStatus;
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private GlobalSpoofPolicy BuildGlobalPolicy()
    {
        var profile = BuildCurrentProfile();
        profile.TargetScope = TargetScope.MachineWide;
        profile.TargetPath = string.Empty;
        profile.Arguments = string.Empty;
        profile.WorkingDirectory = string.Empty;
        profile.WaitForExit = false;
        return new(profile, GlobalAllSessions ? null : 0, GlobalIncludeExisting, Exclusions.Items.ToArray(),
            IfeoTargets.Count == 0 ? null : IfeoTargets.Items.ToArray(),
            GlobalAppRules.Select(item => item.Rule).ToArray(), GlobalOnlyMatchingRules, GlobalPersistAcrossRestarts);
    }

    private static string SerializeGlobalDraft(GlobalSpoofPolicy policy) =>
        JsonSerializer.Serialize(new { Policy = policy with { SessionId = null }, AllSessions = policy.SessionId is null });

    private void NotifyGlobalDraft()
    {
        OnPropertyChanged(nameof(HasPendingGlobalChanges));
        OnPropertyChanged(nameof(ShowSeparateGlobalStop));
        OnPropertyChanged(nameof(IsGlobalStopPrimary));
        OnPropertyChanged(nameof(LaunchButtonLabel));
        OnPropertyChanged(nameof(GlobalAdvancedTitle));
        OnPropertyChanged(nameof(GlobalStatusUpdated));
    }

    private void ApplyGlobalStatus(GlobalSpoofStatus status)
    {
        _lastGlobalStatus = status;
        IsGlobalModeEnabled = status.Enabled;
        GlobalStatus = _localization.Format(
            "Global_Status",
            _localization.GetString(status.Enabled ? "Global_Enabled" : "Global_Disabled"),
            status.Processes.Count(state => state.Active),
            status.Processes.Count(state => state.Error != 0 && !state.Unsupported),
            status.Processes.Count(state => state.Unsupported));
        GlobalTelemetrySummary = status.Telemetry is { } telemetry
            ? FormatGlobalTelemetry(telemetry)
            : string.Empty;
        RebuildVisibleGlobalProcesses();
    }

    private void RebuildVisibleGlobalProcesses()
    {
        GlobalProcesses.Clear();
        foreach (var state in _lastGlobalStatus?.Processes ?? [])
        {
            if (_hideUnsupportedGlobalProcesses && state.Unsupported)
            {
                continue;
            }

            GlobalProcesses.Add(new GlobalProcessItemViewModel(state, _localization));
        }

        OnPropertyChanged(nameof(HasGlobalProcesses));
        OnPropertyChanged(nameof(HasAnyGlobalProcesses));
        OnPropertyChanged(nameof(ShowGlobalProcessesEmpty));
        OnPropertyChanged(nameof(ShowGlobalProcessesFilteredEmpty));
        OnPropertyChanged(nameof(UnsupportedGlobalProcessCount));
        OnPropertyChanged(nameof(HideUnsupportedGlobalProcessesLabel));
    }

    private void ExecuteAddGlobalAppRule()
    {
        var target = GlobalRuleTargetInput.Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        if (AddOrUpdateGlobalAppRule(target, GlobalRuleProfile ?? _editingGlobalRuleProfile, _editingGlobalRuleTarget))
        {
            ResetGlobalRuleEditor();
        }
    }

    private void ResetGlobalRuleEditor()
    {
        GlobalRuleTargetInput = string.Empty;
        GlobalRuleProfile = null;
        _editingGlobalRuleTarget = null;
        _editingGlobalRuleProfile = null;
        OnPropertyChanged(nameof(GlobalRuleProfileHint));
        OnPropertyChanged(nameof(GlobalRuleActionLabel));
    }

    private bool AddOrUpdateGlobalAppRule(string rawTarget, SpoofProfile? selectedProfile = null, string? editingTarget = null)
    {
        var target = rawTarget.Trim().Trim('"');
        var fileName = Path.GetFileName(target);
        if (target.Length <= 4 ||
            target.Length >= 260 ||
            target.IndexOfAny(['*', '?']) >= 0 ||
            !string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Length <= 4 ||
            fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            StatusText = _localization.GetString("List_InvalidName");
            StatusKind = "Error";
            return false;
        }
        var profile = selectedProfile?.Clone() ?? BuildCurrentProfile();
        var validation = _validator.Validate(profile, false);
        if (!validation.IsValid)
        {
            LogValidationErrors(validation);
            StatusKind = "Error";
            StatusText = _localization.GetString(validation.Errors[0].MessageKey);
            return false;
        }
        var existingIndex = -1;
        for (var i = 0; i < GlobalAppRules.Count; i++)
        {
            var current = GlobalAppRules[i].Target;
            if (editingTarget is not null && !string.Equals(editingTarget, current, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(target, current, StringComparison.OrdinalIgnoreCase))
            {
                StatusText = _localization.GetString("List_Duplicate");
                StatusKind = "Error";
                return false;
            }
            if (string.Equals(current, editingTarget ?? target, StringComparison.OrdinalIgnoreCase))
            {
                existingIndex = i;
            }
        }

        var ruleItem = new GlobalAppRuleItemViewModel(new GlobalAppRule(target, profile));
        if (existingIndex >= 0)
        {
            GlobalAppRules[existingIndex] = ruleItem;
        }
        else if (GlobalAppRules.Count < 16)
        {
            GlobalAppRules.Add(ruleItem);
        }
        else
        {
            StatusText = _localization.GetString("Global_RuleLimit");
            StatusKind = "Error";
            return false;
        }

        OnPropertyChanged(nameof(HasGlobalAppRules));
        return true;
    }

    private void ExecuteRemoveGlobalAppRule(GlobalAppRuleItemViewModel? item)
    {
        if (item is not null && GlobalAppRules.Remove(item))
        {
            if (string.Equals(_editingGlobalRuleTarget, item.Target, StringComparison.OrdinalIgnoreCase))
            {
                ResetGlobalRuleEditor();
            }
            OnPropertyChanged(nameof(HasGlobalAppRules));
        }
    }

    private void ExecuteExcludeGlobalProcess(GlobalProcessItemViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.FullPath))
        {
            return;
        }

        Exclusions.AddMany([item.FullPath]);

        _diagnosticsLog.Log(DiagnosticSeverity.Info, $"{_localization.GetString("Global_Action_Exclude")}: {item.FullPath}");
    }

    private void ExecuteAddGlobalProcessIfeo(GlobalProcessItemViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.ProcessName))
        {
            return;
        }

        IfeoTargets.AddMany([item.ProcessName]);

        _diagnosticsLog.Log(DiagnosticSeverity.Info, $"{_localization.GetString("Global_Action_Ifeo")}: {item.ProcessName}");
    }

    private void ExecuteAddGlobalProcessRule(GlobalProcessItemViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.ProcessName))
        {
            return;
        }

        if (AddOrUpdateGlobalAppRule(item.ProcessName))
        {
            _diagnosticsLog.Log(DiagnosticSeverity.Info, $"{_localization.GetString("Global_Action_Rule")}: {item.ProcessName} -> {ActiveVersionSummary}");
        }
    }

    private void ExecuteApplyGlobalProcessCompatLayer(GlobalProcessItemViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.FullPath) || _appCompatLayerService is null)
        {
            return;
        }

        if (!WindowsCompatLayerMapper.TryResolveLayerToken(BuildCurrentProfile(), out var token))
        {
            var unsupportedMessage = _localization.GetString("Global_CompatLayerUnsupportedProfile");
            StatusKind = "Warning";
            StatusText = unsupportedMessage;
            _diagnosticsLog.Log(DiagnosticSeverity.Warning, unsupportedMessage);
            return;
        }

        try
        {
            _appCompatLayerService.SetLayer(item.FullPath, token);
            var message = _localization.Format("Global_CompatLayerApplied", token, item.ProcessName);
            StatusKind = "Success";
            StatusText = message;
            _diagnosticsLog.Log(DiagnosticSeverity.Info, message);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            var errorMsg = _localization.Format("Global_CompatLayerError", ex.Message);
            StatusKind = "Error";
            StatusText = errorMsg;
            _diagnosticsLog.Log(DiagnosticSeverity.Error, errorMsg);
        }
    }

    private void ExecuteInstallContextMenu()
    {
        if (_shellContextMenu is null)
        {
            return;
        }

        try
        {
            var executablePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "VersionSpoof.exe");
            _shellContextMenu.Install(executablePath, _localization);
            IsContextMenuInstalled = _shellContextMenu.IsInstalled();
            var message = _localization.GetString("ContextMenu_StatusInstalled");
            StatusKind = "Success";
            StatusText = message;
            _diagnosticsLog.Log(DiagnosticSeverity.Success, message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            var message = _localization.Format("ContextMenu_Error", ex.Message);
            StatusKind = "Error";
            StatusText = message;
            _diagnosticsLog.Log(DiagnosticSeverity.Error, message);
        }
    }

    private void ExecuteUninstallContextMenu()
    {
        if (_shellContextMenu is null)
        {
            return;
        }

        try
        {
            _shellContextMenu.Uninstall();
            IsContextMenuInstalled = _shellContextMenu.IsInstalled();
            var message = _localization.GetString("ContextMenu_StatusRemoved");
            StatusKind = "Success";
            StatusText = message;
            _diagnosticsLog.Log(DiagnosticSeverity.Info, message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            var message = _localization.Format("ContextMenu_Error", ex.Message);
            StatusKind = "Error";
            StatusText = message;
            _diagnosticsLog.Log(DiagnosticSeverity.Error, message);
        }
    }

    private void SyncCleanupSelectionState()
    {
        if (_suppressCleanupSelectAllSync)
        {
            return;
        }

        var allSelected =
            _cleanupRemoveService &&
            _cleanupRemoveContextMenu &&
            _cleanupRemoveIfeo &&
            _cleanupRemovePersistedPolicy &&
            _cleanupRemoveServiceFiles &&
            _cleanupRemoveSavedProfiles;

        if (_cleanupSelectAll != allSelected)
        {
            _suppressCleanupSelectAllSync = true;
            _cleanupSelectAll = allSelected;
            OnPropertyChanged(nameof(CleanupSelectAll));
            _suppressCleanupSelectAllSync = false;
        }

        OnPropertyChanged(nameof(CanExecuteCleanup));
        ExecuteSystemCleanupCommand.RaiseCanExecuteChanged();
    }

    private async Task ExecuteSystemCleanupAsync()
    {
        if (_systemCleanup is null || !CanExecuteCleanup)
        {
            return;
        }

        var options = new SystemCleanupOptions(
            RemoveService: CleanupRemoveService,
            RemoveContextMenu: CleanupRemoveContextMenu,
            RemoveIfeoEntries: CleanupRemoveIfeo,
            RemovePersistedPolicy: CleanupRemovePersistedPolicy,
            RemoveServiceFiles: CleanupRemoveServiceFiles,
            RemoveSavedProfiles: CleanupRemoveSavedProfiles);

        IsBusy = true;
        StatusKind = "Working";
        CleanupStatusText = _localization.GetString("Cleanup_Working");
        StatusText = CleanupStatusText;
        _diagnosticsLog.Log(DiagnosticSeverity.Info, CleanupStatusText);

        var cancelled = false;
        try
        {
            var result = await _systemCleanup.ExecuteAsync(options);

            foreach (var stepKey in result.CompletedStepKeys)
            {
                _diagnosticsLog.Log(DiagnosticSeverity.Success, _localization.GetString(stepKey));
            }

            foreach (var stepKey in result.FailedStepKeys)
            {
                _diagnosticsLog.Log(DiagnosticSeverity.Error, _localization.GetString(stepKey));
            }

            if (options.RemoveService)
            {
                IsGlobalModeEnabled = false;
                _lastGlobalStatus = null;
                GlobalStatus = string.Empty;
                GlobalTelemetrySummary = string.Empty;
                RebuildVisibleGlobalProcesses();
            }

            if (result.Success)
            {
                StatusKind = "Success";
                CleanupStatusText = _localization.Format("Cleanup_ResultSuccess", result.CompletedStepKeys.Count);
            }
            else
            {
                StatusKind = "Error";
                CleanupStatusText = _localization.Format(
                    "Cleanup_ResultPartial",
                    result.CompletedStepKeys.Count,
                    result.FailedStepKeys.Count,
                    result.ErrorMessage ?? string.Empty);
                if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                {
                    _diagnosticsLog.Log(DiagnosticSeverity.Error, _localization.Format("Cleanup_Error", result.ErrorMessage));
                }
            }

            StatusText = CleanupStatusText;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            cancelled = true;
            StatusKind = "Warning";
            CleanupStatusText = _localization.GetString("Cleanup_Cancelled");
            StatusText = CleanupStatusText;
            _diagnosticsLog.Log(DiagnosticSeverity.Warning, CleanupStatusText);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            StatusKind = "Error";
            CleanupStatusText = _localization.Format("Cleanup_Error", ex.Message);
            StatusText = CleanupStatusText;
            _diagnosticsLog.Log(DiagnosticSeverity.Error, CleanupStatusText);
        }
        finally
        {
            if (_shellContextMenu is not null)
            {
                IsContextMenuInstalled = _shellContextMenu.IsInstalled();
            }

            if (!cancelled && options.RemoveSavedProfiles)
            {
                var previousName = SelectedSavedProfile?.Name;
                SavedProfiles.Clear();
                foreach (var savedProfile in _profileRepository.LoadProfiles())
                {
                    SavedProfiles.Add(savedProfile);
                }

                _selectedSavedProfile = previousName is null
                    ? null
                    : SavedProfiles.FirstOrDefault(p => string.Equals(p.Name, previousName, StringComparison.OrdinalIgnoreCase));
                OnPropertyChanged(nameof(SelectedSavedProfile));
                DeleteProfileCommand.RaiseCanExecuteChanged();
            }

            IsBusy = false;
        }
    }

    private string FormatGlobalTelemetry(GlobalEngineTelemetry telemetry)
    {
        return _localization.Format(
            "Global_EngineTelemetry",
            _localization.GetString(telemetry.SharedPolicyActive ? "Global_Enabled" : "Global_Disabled"),
            _localization.GetString(telemetry.EtwMonitorActive ? "Global_Enabled" : "Global_Disabled"),
            _localization.GetString(telemetry.WarmWorker64Ready ? "Global_Enabled" : "Global_Disabled"),
            _localization.GetString(telemetry.WarmWorker32Ready ? "Global_Enabled" : "Global_Disabled"),
            telemetry.ActiveLauncherHooks,
            telemetry.RegisteredIfeoTargets);
    }

    private async Task ExecuteGlobalApplicationAsync()
    {
        var target = _dialogService.BrowseExecutable(_localization.GetString("Dialog_ExeFilter"));
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }
        var profile = BuildCurrentProfile();
        profile.TargetScope = TargetScope.SpecificApplication;
        profile.TargetPath = target;
        profile.WaitForExit = false;
        var validation = _validator.Validate(profile, true);
        if (!validation.IsValid)
        {
            LogValidationErrors(validation);
            StatusKind = "Error";
            StatusText = _localization.GetString(validation.Errors[0].MessageKey);
            return;
        }
        if (GlobalExcludedPaths.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(target, StringComparer.OrdinalIgnoreCase))
        {
            StatusKind = "Error";
            StatusText = _localization.GetString("Global_ExcludedLaunch");
            return;
        }
        if (!await ExecuteGlobalAsync("enable"))
        {
            return;
        }
        IsBusy = true;
        try
        {
            var result = await Task.Run(() => _launcher.Launch(profile));
            StatusKind = result.Success ? "Success" : "Error";
            StatusText = result.Success
                ? _localization.Format("Status_LaunchSuccess", result.ProcessId, result.TargetArchitecture)
                : result.ErrorMessage;
            _diagnosticsLog.Log(result.Success ? DiagnosticSeverity.Success : DiagnosticSeverity.Error, StatusText);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExecuteLaunchAsync()
    {
        if (IsGlobalScope)
        {
            await ExecuteGlobalAsync(IsGlobalStopPrimary ? "disable" : "enable");
            return;
        }
        var profile = BuildCurrentProfile();
        var requireTargetPath = !profile.StartsCommandSession();
        var validation = _validator.Validate(profile, requireTargetPath);
        if (!validation.IsValid)
        {
            LogValidationErrors(validation);
            StatusKind = "Error";
            StatusText = _localization.GetString(validation.Errors[0].MessageKey);
            return;
        }

        PersistSettings();
        IsBusy = true;
        StatusKind = "Working";
        StatusText = _localization.GetString("Status_Launching");
        var targetLabel = requireTargetPath
            ? profile.TargetPath
            : _localization.GetString("Label_SessionScope");
        _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.Format(
            "Log_LaunchStarted",
            targetLabel,
            profile.Major,
            profile.Minor,
            profile.Build,
            profile.Revision));

        try
        {
            var result = await Task.Run(() => _launcher.Launch(profile));
            if (result.Success)
            {
                _diagnosticsLog.Log(DiagnosticSeverity.Success, _localization.Format("Log_LaunchSucceeded", result.ProcessId, result.TargetArchitecture));
                StatusKind = "Success";
                if (profile.WaitForExit)
                {
                    _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.Format("Log_LaunchExitCode", result.ProcessExitCode));
                    StatusText = _localization.Format("Status_LaunchExited", result.ProcessId, result.ProcessExitCode);
                }
                else
                {
                    StatusText = _localization.Format("Status_LaunchSuccess", result.ProcessId, result.TargetArchitecture);
                }
            }
            else
            {
                _diagnosticsLog.Log(DiagnosticSeverity.Error, _localization.Format("Log_LaunchFailed", result.ErrorMessage));
                StatusKind = "Error";
                StatusText = result.ErrorMessage;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExecuteVerifyAsync()
    {
        var profile = BuildCurrentProfile();
        var validation = _validator.Validate(profile, requireTargetPath: false);
        if (!validation.IsValid)
        {
            LogValidationErrors(validation);
            StatusKind = "Error";
            StatusText = _localization.GetString(validation.Errors[0].MessageKey);
            return;
        }

        IsBusy = true;
        IsVerifying = true;
        VerificationChecks.Clear();
        OnPropertyChanged(nameof(HasVerificationChecks));
        StatusKind = "Working";
        StatusText = _localization.GetString("Status_Verifying");
        _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.GetString("Log_VerifyStarted"));

        try
        {
            var report = await _verificationService.RunLiveProbeAsync(profile);
            if (!string.IsNullOrWhiteSpace(report.ErrorMessage))
            {
                _diagnosticsLog.Log(DiagnosticSeverity.Error, _localization.Format("Log_VerifyError", report.ErrorMessage));
                StatusKind = "Error";
                StatusText = report.ErrorMessage;
                return;
            }

            if (!string.IsNullOrWhiteSpace(report.BaselineError))
            {
                _diagnosticsLog.Log(DiagnosticSeverity.Warning, report.BaselineError);
            }

            foreach (var item in report.Checks)
            {
                var checkVm = new ProbeCheckItemViewModel(item, _localization);
                VerificationChecks.Add(checkVm);
                var severity = item.Skipped || item.Unavailable
                    ? DiagnosticSeverity.CheckSkip
                    : item.Passed
                        ? DiagnosticSeverity.CheckPass
                        : DiagnosticSeverity.CheckFail;
                _diagnosticsLog.Log(severity, _localization.Format("Log_VerifyLine", checkVm.StatusBadge, item.LayerName, item.ExpectedValue, checkVm.ActualValue));
            }
            OnPropertyChanged(nameof(HasVerificationChecks));

            _diagnosticsLog.Log(
                report.Success ? DiagnosticSeverity.Success : DiagnosticSeverity.Error,
                _localization.Format("Log_VerifySummary", report.PassedCount, report.FailedCount, report.SkippedCount));

            StatusKind = report.IsInconclusive ? "Warning" : report.Success ? "Success" : "Error";
            var result = _localization.GetString(report.IsInconclusive
                ? "Verify_Unavailable"
                : report.Success ? "Status_VerifyResultPass" : "Status_VerifyResultFail");
            StatusText = $"{result} {_localization.Format("Status_VerifyCounts", report.PassedCount,
                report.FailedCount, report.SkippedCount, report.UnavailableCount)}";
        }
        finally
        {
            IsVerifying = false;
            IsBusy = false;
        }
    }

    private void ExecuteSaveProfile()
    {
        var name = ProfileNameInput.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            var msg = _localization.GetString("Validation_ProfileNameRequired");
            _diagnosticsLog.Log(DiagnosticSeverity.Warning, msg);
            StatusKind = "Error";
            StatusText = msg;
            return;
        }

        var profile = BuildCurrentProfile();
        profile.Name = name;
        try
        {
            _profileRepository.SaveProfile(profile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var errMsg = _localization.Format("Status_ProfileSaveFailed", ex.Message);
            _diagnosticsLog.Log(DiagnosticSeverity.Error, errMsg);
            StatusKind = "Error";
            StatusText = errMsg;
            return;
        }

        var existing = SavedProfiles.FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            var index = SavedProfiles.IndexOf(existing);
            SavedProfiles[index] = profile;
        }
        else
        {
            SavedProfiles.Add(profile);
        }

        _selectedSavedProfile = profile;
        OnPropertyChanged(nameof(SelectedSavedProfile));
        DeleteProfileCommand.RaiseCanExecuteChanged();
        PersistSettings();

        var savedMsg = _localization.Format("Log_ProfileSaved", name);
        _diagnosticsLog.Log(DiagnosticSeverity.Success, savedMsg);
        StatusKind = "Success";
        StatusText = savedMsg;
    }

    private void ExecuteDeleteProfile()
    {
        if (SelectedSavedProfile is null)
        {
            return;
        }

        var name = SelectedSavedProfile.Name;
        if (_profileRepository.DeleteProfile(name))
        {
            SavedProfiles.Remove(SelectedSavedProfile);
            SelectedSavedProfile = null;
            ProfileNameInput = string.Empty;
            PersistSettings();
            var deletedMsg = _localization.Format("Log_ProfileDeleted", name);
            _diagnosticsLog.Log(DiagnosticSeverity.Info, deletedMsg);
            StatusKind = "Success";
            StatusText = deletedMsg;
        }
    }

    private void ExecuteExportProfile()
    {
        var profile = BuildCurrentProfile();
        var defaultFileName = string.IsNullOrWhiteSpace(profile.Name)
            ? $"{profile.PresetId}_profile.json"
            : $"{profile.Name}.json";

        var filePath = _dialogService.SaveFile(
            _localization.GetString("Dialog_ExportTitle"),
            _localization.GetString("Dialog_JsonFilter"),
            defaultFileName);

        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        try
        {
            _profileRepository.ExportProfile(profile, filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var errMsg = _localization.Format("Status_ProfileExportFailed", ex.Message);
            _diagnosticsLog.Log(DiagnosticSeverity.Error, errMsg);
            StatusKind = "Error";
            StatusText = errMsg;
            return;
        }
        _diagnosticsLog.Log(DiagnosticSeverity.Success, _localization.Format("Log_ProfileExported", filePath));
        StatusKind = "Success";
        StatusText = _localization.Format("Status_ProfileExported", Path.GetFileName(filePath));
    }

    private void ExecuteImportProfile()
    {
        var filePath = _dialogService.OpenFile(
            _localization.GetString("Dialog_ImportTitle"),
            _localization.GetString("Dialog_JsonFilter"));

        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        var imported = _profileRepository.ImportProfile(filePath);
        if (imported is null)
        {
            var errMsg = _localization.Format("Log_ProfileImportFailed", filePath);
            _diagnosticsLog.Log(DiagnosticSeverity.Error, errMsg);
            StatusKind = "Error";
            StatusText = errMsg;
            return;
        }

        LoadProfileToUi(imported);
        if (!string.IsNullOrWhiteSpace(imported.Name))
        {
            ProfileNameInput = imported.Name;
        }

        var label = string.IsNullOrWhiteSpace(imported.Name) ? Path.GetFileNameWithoutExtension(filePath) : imported.Name;
        _diagnosticsLog.Log(DiagnosticSeverity.Success, _localization.Format("Log_ProfileImported", label));
        StatusKind = "Success";
        StatusText = _localization.Format("Status_ProfileImported", label);
    }

    private void ExecuteBrowseTarget()
    {
        var selected = _dialogService.BrowseExecutable(_localization.GetString("Dialog_ExeFilter"));
        if (!string.IsNullOrWhiteSpace(selected))
        {
            SetTargetFromDrop(selected);
        }
    }

    private void ExecuteBrowseWorkingDirectory()
    {
        var selected = _dialogService.BrowseFolder();
        if (!string.IsNullOrWhiteSpace(selected))
        {
            WorkingDirectory = selected;
        }
    }

    private void ExecuteCopyCli()
    {
        _clipboardService.SetText(CliPreview);
        _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.GetString("Log_CliCopied"));
        StatusKind = "Success";
        StatusText = _localization.GetString("Status_CliCopied");
    }

    private void ExecuteToggleTheme()
    {
        var next = _themeService.CurrentTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        _themeService.ApplyTheme(next);
        PersistSettings();
        _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.Format("Log_ThemeChanged", ThemeLabel));
    }

    private void ExecuteSelectLanguage(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return;
        }

        if (_localization.SetLanguage(languageCode))
        {
            PersistSettings();
        }
    }

    private void ExecuteEnableAllLayers()
    {
        SpoofPeb = true;
        SpoofSystemFiles = true;
        SpoofRegistry = true;
        SpoofBranding = true;
        PropagateToChildren = true;
    }

    private void ExecuteEnableMinimalLayers()
    {
        SpoofPeb = true;
        SpoofSystemFiles = false;
        SpoofRegistry = false;
        SpoofBranding = false;
        PropagateToChildren = false;
    }

    private void ExecuteResetPreset()
    {
        if (SelectedPreset is not null)
        {
            ApplyPresetToFields(SelectedPreset.Preset);
            OnPropertyChanged(nameof(ActiveVersionSummary));
            UpdateCliPreview();
            _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.Format("Log_PresetApplied", SelectedPreset.DisplayName));
        }
    }

    private void ExecuteToggleDetailedEdit()
    {
        IsDetailedEditOpen = !IsDetailedEditOpen;
    }

    private void ExecuteSelectDetailedTab(string? tabIndex)
    {
        if (int.TryParse(tabIndex, NumberStyles.None, CultureInfo.InvariantCulture, out var index) &&
            index is >= 0 and <= 2)
        {
            ActiveDetailedTab = index;
        }
    }

    private void HandleUnexpectedCommandError(Exception ex)
    {
        _diagnosticsLog.Log(DiagnosticSeverity.Error, ex.Message);
        StatusKind = "Error";
        StatusText = ex.Message;
    }

    private void ExecuteClearLog()
    {
        _diagnosticsLog.Clear();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        foreach (var lang in Languages)
        {
            lang.IsSelected = string.Equals(lang.Code, _localization.CurrentLanguage, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var preset in Presets)
        {
            preset.Refresh();
        }

        foreach (var family in DeviceFamilies)
        {
            family.Refresh();
        }

        foreach (var check in VerificationChecks)
        {
            check.Refresh();
        }

        OnPropertyChanged(nameof(CurrentLanguage));
        OnPropertyChanged(nameof(SelectedPresetDescription));
        OnPropertyChanged(nameof(TargetArchLabel));
        OnPropertyChanged(nameof(HostOsVersion));
        OnPropertyChanged(nameof(ThemeLabel));
        OnPropertyChanged(nameof(ScopeHintText));
        NotifyGlobalDraft();
        OnPropertyChanged(nameof(GlobalRuleProfileHint));
        OnPropertyChanged(nameof(GlobalRuleActionLabel));
        OnPropertyChanged(nameof(HideUnsupportedGlobalProcessesLabel));
        OnPropertyChanged(nameof(ActiveCompatLayerToken));
        OnPropertyChanged(nameof(HasActiveCompatLayerToken));
        OnPropertyChanged(nameof(ApplyCompatLayerActionLabel));
        OnPropertyChanged(nameof(TargetLaunchHint));
        OnPropertyChanged(nameof(DetailedEditButtonLabel));
        OnPropertyChanged(nameof(ContextMenuStatusText));
        if (_lastGlobalStatus is not null)
        {
            ApplyGlobalStatus(_lastGlobalStatus);
        }
        else
        {
            foreach (var process in GlobalProcesses)
            {
                process.Refresh();
            }
            GlobalStatus = string.Empty;
            GlobalTelemetrySummary = string.Empty;
        }
        UpdateCliPreview();
    }

    private void OnThemeChanged(object? sender, AppTheme theme)
    {
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeLabel));
    }

    private void OnLogEntryAdded(object? sender, DiagnosticLogEntry entry)
    {
        while (LogEntries.Count >= DiagnosticsLogService.MaxEntries)
        {
            LogEntries.RemoveAt(0);
        }

        LogEntries.Add(new DiagnosticLogEntryViewModel(entry));
        OnPropertyChanged(nameof(DiagnosticsLog));
    }

    private void OnLogCleared(object? sender, EventArgs e)
    {
        LogEntries.Clear();
        OnPropertyChanged(nameof(DiagnosticsLog));
    }

    private void LogValidationErrors(ValidationResult validation)
    {
        foreach (var err in validation.Errors)
        {
            _diagnosticsLog.Log(DiagnosticSeverity.Error, _localization.Format(
                "Log_ValidationFailed",
                _localization.GetString(err.FieldKey),
                _localization.GetString(err.MessageKey)));
        }
    }

    public bool SelectPresetById(string presetId)
    {
        var match = Presets.FirstOrDefault(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            return false;
        }

        SelectedPreset = match;
        return true;
    }

    private void PersistSettings()
    {
        _settingsRepository.SaveSettings(new AppSettings
        {
            LanguageCode = _localization.CurrentLanguage,
            LastProfileName = SelectedSavedProfile?.Name ?? string.Empty,
            LastTargetPath = TargetPath.Trim(),
            Theme = _themeService.CurrentTheme,
            MinimizeToTray = MinimizeToTray,
            CloseBehavior = CloseBehavior,
            AlwaysShowTrayIcon = AlwaysShowTrayIcon,
            HideUnsupportedGlobalProcesses = HideUnsupportedGlobalProcesses
        });
    }
}
