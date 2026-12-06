using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using VersionSpoof.App.Mvvm;
using VersionSpoof.App.Services;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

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

    private bool _suppressPresetSync;
    private bool _isBusy;
    private bool _isDetailedEditOpen;
    private int _activeDetailedTab;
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
        IDiagnosticsLogService diagnosticsLog)
    {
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

        LaunchCommand = new AsyncRelayCommand(ExecuteLaunchAsync, () => !IsBusy, HandleUnexpectedCommandError);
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

        if (!string.IsNullOrWhiteSpace(settings.LastProfileName))
        {
            var lastProfile = SavedProfiles.FirstOrDefault(p =>
                string.Equals(p.Name, settings.LastProfileName, StringComparison.OrdinalIgnoreCase));
            if (lastProfile is not null)
            {
                SelectedSavedProfile = lastProfile;
            }
        }

        UpdateCliPreview();
        StatusText = _localization.GetString("Status_Ready");
        _diagnosticsLog.Log(DiagnosticSeverity.Info, _localization.Format("Log_AppInitialized", HostOsVersion));
    }

    public LocalizationProxy Loc { get; }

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
    public string CurrentLanguage => _localization.CurrentLanguage;
    public bool IsDarkTheme => _themeService.CurrentTheme == AppTheme.Dark;
    public string ThemeLabel => _localization.GetString(IsDarkTheme ? "Theme_Dark" : "Theme_Light");
    public bool HasVerificationChecks => VerificationChecks.Count > 0;
    public string DiagnosticsLog => _diagnosticsLog.FormatPlainText();

    public TargetScope TargetScope
    {
        get => _targetScope;
        set
        {
            if (SetProperty(ref _targetScope, value))
            {
                OnPropertyChanged(nameof(IsAllApplicationsScope));
                OnPropertyChanged(nameof(IsSpecificApplicationScope));
                OnPropertyChanged(nameof(ScopeHintText));
                UpdateCliPreview();
            }
        }
    }

    public bool IsAllApplicationsScope => _targetScope == TargetScope.AllApplications;
    public bool IsSpecificApplicationScope => _targetScope == TargetScope.SpecificApplication;

    public string ScopeHintText => _localization.GetString(
        IsAllApplicationsScope ? "Scope_AllHint" : "Scope_SpecificHint");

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
        _ => _localization.GetString("Arch_Unknown")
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
                UpdateCliPreview();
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
        if (PropagateToChildren)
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
        TargetArchCode = _launcher.DetectPeArchitecture(TargetPath);
    }

    private void UpdateCliPreview()
    {
        if (_cliCommandFormatter is null)
        {
            return;
        }

        CliPreview = _cliCommandFormatter.FormatCommand(BuildCurrentProfile());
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

    private async Task ExecuteLaunchAsync()
    {
        var profile = BuildCurrentProfile();
        var requireTargetPath = profile.TargetScope == TargetScope.SpecificApplication;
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
            : _localization.GetString("Scope_AllApplications");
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

            VerificationChecks.Clear();
            foreach (var item in report.Checks)
            {
                var checkVm = new ProbeCheckItemViewModel(item, _localization);
                VerificationChecks.Add(checkVm);
                var severity = item.Skipped
                    ? DiagnosticSeverity.CheckSkip
                    : item.Passed
                        ? DiagnosticSeverity.CheckPass
                        : DiagnosticSeverity.CheckFail;
                _diagnosticsLog.Log(severity, _localization.Format("Log_VerifyLine", checkVm.StatusBadge, item.LayerName, item.ExpectedValue, item.ActualValue));
            }
            OnPropertyChanged(nameof(HasVerificationChecks));

            _diagnosticsLog.Log(
                report.Success ? DiagnosticSeverity.Success : DiagnosticSeverity.Error,
                _localization.Format("Log_VerifySummary", report.PassedCount, report.FailedCount, report.SkippedCount));

            if (report.Success)
            {
                StatusKind = "Success";
                StatusText = _localization.Format("Status_VerifyPassed", report.PassedCount, report.PassedCount + report.FailedCount);
            }
            else
            {
                StatusKind = "Error";
                StatusText = _localization.Format("Status_VerifyFailed", report.PassedCount, report.FailedCount);
            }
        }
        finally
        {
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
        _profileRepository.SaveProfile(profile);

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
            StatusKind = "Ready";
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

        _profileRepository.ExportProfile(profile, filePath);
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
        OnPropertyChanged(nameof(DetailedEditButtonLabel));

        if (!IsBusy && StatusKind == "Ready")
        {
            StatusText = _localization.GetString("Status_Ready");
        }
    }

    private void OnThemeChanged(object? sender, AppTheme theme)
    {
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeLabel));
    }

    private void OnLogEntryAdded(object? sender, DiagnosticLogEntry entry)
    {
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

    private void PersistSettings()
    {
        _settingsRepository.SaveSettings(new AppSettings
        {
            LanguageCode = _localization.CurrentLanguage,
            LastProfileName = SelectedSavedProfile?.Name ?? string.Empty,
            LastTargetPath = TargetPath.Trim(),
            Theme = _themeService.CurrentTheme
        });
    }
}
