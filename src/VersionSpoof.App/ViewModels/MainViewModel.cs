using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using VersionSpoof.App.Mvvm;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.ViewModels;

public sealed class PresetOptionViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;

    public PresetOptionViewModel(OsPreset preset, ILocalizationService localization)
    {
        Preset = preset;
        _localization = localization;
    }

    public OsPreset Preset { get; }
    public string Id => Preset.Id;
    public string DisplayName => _localization.GetString(Preset.NameKey);
    public string Description => _localization.GetString(Preset.DescriptionKey);

    public void Refresh()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Description));
    }
}

public sealed class DeviceFamilyOptionViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private readonly string _labelKey;

    public DeviceFamilyOptionViewModel(uint value, string labelKey, ILocalizationService localization)
    {
        Value = value;
        _labelKey = labelKey;
        _localization = localization;
    }

    public uint Value { get; }
    public string DisplayName => _localization.GetString(_labelKey);

    public void Refresh()
    {
        OnPropertyChanged(nameof(DisplayName));
    }
}

public sealed class MainViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private readonly IPresetCatalog _presetCatalog;
    private readonly IProfileRepository _profileRepository;
    private readonly IProfileValidator _validator;
    private readonly ISpoofLauncher _launcher;
    private readonly IVerificationService _verificationService;
    private readonly StringBuilder _logBuilder = new();

    private bool _suppressPresetSync;
    private bool _isBusy;
    private string _statusText = string.Empty;
    private string _statusKind = "Ready";
    private string _diagnosticsLog = string.Empty;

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
    private string _buildText = "26100";
    private string _revisionText = "2033";
    private string _servicePackText = "0";
    private string _displayVersion = "24H2";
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
        IProfileValidator validator,
        ISpoofLauncher launcher,
        IVerificationService verificationService)
    {
        _localization = localization;
        _presetCatalog = presetCatalog;
        _profileRepository = profileRepository;
        _validator = validator;
        _launcher = launcher;
        _verificationService = verificationService;

        Loc = new LocalizationProxy(_localization);
        _localization.LanguageChanged += OnLanguageChanged;

        _hostOsInfo = _launcher.GetHostOsVersion();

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

        LaunchCommand = new AsyncRelayCommand(ExecuteLaunchAsync, () => !IsBusy);
        VerifyCommand = new AsyncRelayCommand(ExecuteVerifyAsync, () => !IsBusy);
        ClearLogCommand = new RelayCommand(ExecuteClearLog);
        SaveProfileCommand = new RelayCommand(ExecuteSaveProfile);
        DeleteProfileCommand = new RelayCommand(ExecuteDeleteProfile, () => SelectedSavedProfile is not null);
        SelectLanguageCommand = new RelayCommand<string>(ExecuteSelectLanguage);

        _selectedDeviceFamily = DeviceFamilies[0];
        var defaultPreset = Presets.FirstOrDefault(p => p.Id == "win11_24h2") ?? Presets.FirstOrDefault();
        if (defaultPreset is not null)
        {
            _suppressPresetSync = true;
            _selectedPreset = defaultPreset;
            ApplyPresetToFields(defaultPreset.Preset);
            _suppressPresetSync = false;
        }

        var settings = _profileRepository.LoadSettings();
        if (!string.IsNullOrWhiteSpace(settings.LastProfileName))
        {
            var lastProfile = SavedProfiles.FirstOrDefault(p =>
                string.Equals(p.Name, settings.LastProfileName, StringComparison.OrdinalIgnoreCase));
            if (lastProfile is not null)
            {
                SelectedSavedProfile = lastProfile;
            }
        }
        else if (!string.IsNullOrWhiteSpace(settings.LastTargetPath) && File.Exists(settings.LastTargetPath))
        {
            TargetPath = settings.LastTargetPath;
        }

        StatusText = _localization.GetString("Status_Ready");
        AppendLog(_localization.Format("Log_AppInitialized", _hostOsInfo.VersionString));
    }

    public LocalizationProxy Loc { get; }

    public ObservableCollection<PresetOptionViewModel> Presets { get; }
    public ObservableCollection<DeviceFamilyOptionViewModel> DeviceFamilies { get; }
    public ObservableCollection<SpoofProfile> SavedProfiles { get; }

    public AsyncRelayCommand LaunchCommand { get; }
    public AsyncRelayCommand VerifyCommand { get; }
    public RelayCommand ClearLogCommand { get; }
    public RelayCommand SaveProfileCommand { get; }
    public RelayCommand DeleteProfileCommand { get; }
    public RelayCommand<string> SelectLanguageCommand { get; }

    public string HostOsVersion => _hostOsInfo.VersionString;
    public string CurrentLanguage => _localization.CurrentLanguage;
    public bool IsTurkish => string.Equals(_localization.CurrentLanguage, "tr", StringComparison.OrdinalIgnoreCase);
    public bool IsEnglish => string.Equals(_localization.CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);
    public bool IsGerman => string.Equals(_localization.CurrentLanguage, "de", StringComparison.OrdinalIgnoreCase);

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

    public string DiagnosticsLog
    {
        get => _diagnosticsLog;
        private set => SetProperty(ref _diagnosticsLog, value);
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
                    AppendLog(_localization.Format("Log_ProfileLoaded", value.Name));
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
                ApplyPresetToFields(value.Preset);
                OnPropertyChanged(nameof(SelectedPresetDescription));
                AppendLog(_localization.Format("Log_PresetApplied", value.DisplayName));
            }
            else
            {
                OnPropertyChanged(nameof(SelectedPresetDescription));
            }
        }
    }

    public string SelectedPresetDescription => SelectedPreset?.Description ?? string.Empty;

    public DeviceFamilyOptionViewModel? SelectedDeviceFamily
    {
        get => _selectedDeviceFamily;
        set => SetProperty(ref _selectedDeviceFamily, value);
    }

    public string TargetPath
    {
        get => _targetPath;
        set
        {
            if (SetProperty(ref _targetPath, value))
            {
                UpdateTargetArchitecture();
            }
        }
    }

    public string Arguments
    {
        get => _arguments;
        set => SetProperty(ref _arguments, value);
    }

    public string WorkingDirectory
    {
        get => _workingDirectory;
        set => SetProperty(ref _workingDirectory, value);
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
        set => SetProperty(ref _majorText, value);
    }

    public string MinorText
    {
        get => _minorText;
        set => SetProperty(ref _minorText, value);
    }

    public string BuildText
    {
        get => _buildText;
        set => SetProperty(ref _buildText, value);
    }

    public string RevisionText
    {
        get => _revisionText;
        set => SetProperty(ref _revisionText, value);
    }

    public string ServicePackText
    {
        get => _servicePackText;
        set => SetProperty(ref _servicePackText, value);
    }

    public string DisplayVersion
    {
        get => _displayVersion;
        set => SetProperty(ref _displayVersion, value);
    }

    public string ReleaseId
    {
        get => _releaseId;
        set => SetProperty(ref _releaseId, value);
    }

    public string ProductName
    {
        get => _productName;
        set => SetProperty(ref _productName, value);
    }

    public string EditionId
    {
        get => _editionId;
        set => SetProperty(ref _editionId, value);
    }

    public string ExtraSystemFiles
    {
        get => _extraSystemFiles;
        set => SetProperty(ref _extraSystemFiles, value);
    }

    public bool SpoofPeb
    {
        get => _spoofPeb;
        set => SetProperty(ref _spoofPeb, value);
    }

    public bool SpoofSystemFiles
    {
        get => _spoofSystemFiles;
        set => SetProperty(ref _spoofSystemFiles, value);
    }

    public bool SpoofRegistry
    {
        get => _spoofRegistry;
        set => SetProperty(ref _spoofRegistry, value);
    }

    public bool SpoofBranding
    {
        get => _spoofBranding;
        set => SetProperty(ref _spoofBranding, value);
    }

    public bool PropagateToChildren
    {
        get => _propagateToChildren;
        set => SetProperty(ref _propagateToChildren, value);
    }

    public bool WaitForExit
    {
        get => _waitForExit;
        set => SetProperty(ref _waitForExit, value);
    }

    public void SetTargetFromDrop(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        TargetPath = filePath;
        if (string.IsNullOrWhiteSpace(WorkingDirectory))
        {
            WorkingDirectory = Path.GetDirectoryName(filePath) ?? string.Empty;
        }

        AppendLog(_localization.Format("Log_TargetDropped", filePath));
    }

    private void UpdateTargetArchitecture()
    {
        TargetArchCode = _launcher.DetectPeArchitecture(TargetPath);
    }

    private SpoofProfile BuildCurrentProfile()
    {
        _ = uint.TryParse(MajorText.Trim(), out var major);
        _ = uint.TryParse(MinorText.Trim(), out var minor);
        _ = uint.TryParse(BuildText.Trim(), out var build);
        _ = uint.TryParse(RevisionText.Trim(), out var revision);
        _ = uint.TryParse(ServicePackText.Trim(), out var servicePack);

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
            TargetPath = TargetPath.Trim(),
            Arguments = Arguments,
            WorkingDirectory = WorkingDirectory.Trim(),
            WaitForExit = WaitForExit
        };
    }

    private void LoadProfileToUi(SpoofProfile profile)
    {
        _suppressPresetSync = true;
        var matchedPreset = Presets.FirstOrDefault(p =>
            string.Equals(p.Id, profile.PresetId, StringComparison.OrdinalIgnoreCase)) ?? Presets.FirstOrDefault();
        SelectedPreset = matchedPreset;
        _suppressPresetSync = false;

        MajorText = profile.Major.ToString();
        MinorText = profile.Minor.ToString();
        BuildText = profile.Build.ToString();
        RevisionText = profile.Revision.ToString();
        ServicePackText = profile.ServicePack.ToString();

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

        TargetPath = profile.TargetPath;
        Arguments = profile.Arguments;
        WorkingDirectory = profile.WorkingDirectory;
        WaitForExit = profile.WaitForExit;
    }

    private void ApplyPresetToFields(OsPreset preset)
    {
        if (string.Equals(preset.Id, "custom", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        MajorText = preset.Major.ToString();
        MinorText = preset.Minor.ToString();
        BuildText = preset.Build.ToString();
        RevisionText = preset.Revision.ToString();
        ServicePackText = preset.ServicePack.ToString();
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
        var validation = _validator.Validate(profile, requireTargetPath: true);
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
        AppendLog(_localization.Format(
            "Log_LaunchStarted",
            profile.TargetPath,
            profile.Major,
            profile.Minor,
            profile.Build,
            profile.Revision));

        try
        {
            var result = await Task.Run(() => _launcher.Launch(profile));
            if (result.Success)
            {
                AppendLog(_localization.Format("Log_LaunchSucceeded", result.ProcessId, result.TargetArchitecture));
                StatusKind = "Success";
                if (profile.WaitForExit)
                {
                    AppendLog(_localization.Format("Log_LaunchExitCode", result.ProcessExitCode));
                    StatusText = _localization.Format("Status_LaunchExited", result.ProcessId, result.ProcessExitCode);
                }
                else
                {
                    StatusText = _localization.Format("Status_LaunchSuccess", result.ProcessId, result.TargetArchitecture);
                }
            }
            else
            {
                AppendLog(_localization.Format("Log_LaunchFailed", result.ErrorMessage));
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
        AppendLog(_localization.GetString("Log_VerifyStarted"));

        try
        {
            var report = await _verificationService.RunLiveProbeAsync(profile);
            if (!string.IsNullOrWhiteSpace(report.ErrorMessage))
            {
                AppendLog(_localization.Format("Log_VerifyError", report.ErrorMessage));
                StatusKind = "Error";
                StatusText = report.ErrorMessage;
                return;
            }

            foreach (var item in report.Checks)
            {
                var badge = item.Skipped
                    ? _localization.GetString("Verify_Skip")
                    : item.Passed
                        ? _localization.GetString("Verify_Pass")
                        : _localization.GetString("Verify_Fail");
                AppendLog(_localization.Format("Log_VerifyLine", badge, item.LayerName, item.ExpectedValue, item.ActualValue));
            }

            AppendLog(_localization.Format("Log_VerifySummary", report.PassedCount, report.FailedCount, report.SkippedCount));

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
            AppendLog(msg);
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

        AppendLog(_localization.Format("Log_ProfileSaved", name));
        StatusKind = "Success";
        StatusText = _localization.Format("Log_ProfileSaved", name);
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
            AppendLog(_localization.Format("Log_ProfileDeleted", name));
            StatusKind = "Ready";
            StatusText = _localization.Format("Log_ProfileDeleted", name);
        }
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

    private void ExecuteClearLog()
    {
        _logBuilder.Clear();
        DiagnosticsLog = string.Empty;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        foreach (var preset in Presets)
        {
            preset.Refresh();
        }

        foreach (var family in DeviceFamilies)
        {
            family.Refresh();
        }

        OnPropertyChanged(nameof(CurrentLanguage));
        OnPropertyChanged(nameof(IsTurkish));
        OnPropertyChanged(nameof(IsEnglish));
        OnPropertyChanged(nameof(IsGerman));
        OnPropertyChanged(nameof(SelectedPresetDescription));
        OnPropertyChanged(nameof(TargetArchLabel));

        if (!IsBusy && StatusKind == "Ready")
        {
            StatusText = _localization.GetString("Status_Ready");
        }
    }

    private void LogValidationErrors(ValidationResult validation)
    {
        foreach (var err in validation.Errors)
        {
            AppendLog(_localization.Format(
                "Log_ValidationFailed",
                _localization.GetString(err.FieldKey),
                _localization.GetString(err.MessageKey)));
        }
    }

    private void PersistSettings()
    {
        _profileRepository.SaveSettings(new AppSettings
        {
            LanguageCode = _localization.CurrentLanguage,
            LastProfileName = SelectedSavedProfile?.Name ?? string.Empty,
            LastTargetPath = TargetPath.Trim()
        });
    }

    private void AppendLog(string message)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss");
        _logBuilder.Append('[').Append(timestamp).Append("] ").AppendLine(message);
        DiagnosticsLog = _logBuilder.ToString();
    }
}
