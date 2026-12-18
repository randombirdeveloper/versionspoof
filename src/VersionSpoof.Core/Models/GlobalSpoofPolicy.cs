namespace VersionSpoof.Core.Models;

public enum GlobalCaptureMode
{
    Unknown = 0,
    PreStart = 1,
    LauncherOnly = 2,
    EtwFallback = 3,
    ExistingScan = 4,
    IfeoPreStart = 5
}

public sealed record GlobalAppRule(string Target, SpoofProfile Profile);

public sealed record GlobalSpoofPolicy(
    SpoofProfile Profile,
    int? SessionId,
    bool IncludeExisting,
    string[] ExcludedPaths,
    string[]? IfeoTargets = null,
    GlobalAppRule[]? AppRules = null,
    bool OnlyMatchingRules = false,
    bool PersistAcrossRestarts = false);

public sealed record GlobalProcessState(
    int ProcessId,
    long Created,
    string Path,
    int Error,
    bool Active,
    GlobalCaptureMode CaptureMode = GlobalCaptureMode.Unknown)
{
    public bool Unsupported => Error is 577 or 1655 or 193;
    public string StatusKey => Error switch
    {
        577 => "Global_SignatureBlocked",
        1655 => "Global_DynamicCodeBlocked",
        193 => "Global_ArchitectureBlocked",
        126 => "Global_ModuleFailed",
        13 => "Global_VerificationFailed",
        _ => Error != 0
            ? "Global_OperationFailed"
            : Active
                ? CaptureMode == GlobalCaptureMode.LauncherOnly ? "Global_LauncherHooked" : "Global_Configured"
                : "Global_Inactive"
    };

    public string CaptureModeKey => CaptureMode switch
    {
        GlobalCaptureMode.PreStart => "Global_Capture_PreStart",
        GlobalCaptureMode.LauncherOnly => "Global_Capture_Launcher",
        GlobalCaptureMode.EtwFallback => "Global_Capture_Etw",
        GlobalCaptureMode.ExistingScan => "Global_Capture_Existing",
        GlobalCaptureMode.IfeoPreStart => "Global_Capture_Ifeo",
        _ => "Global_Capture_Unknown"
    };
}

public sealed record GlobalEngineTelemetry(
    bool SharedPolicyActive,
    bool EtwMonitorActive,
    bool WarmWorker64Ready,
    bool WarmWorker32Ready,
    int ActiveLauncherHooks,
    int RegisteredIfeoTargets,
    int ActiveAppRules = 0,
    bool PersistedAcrossRestarts = false);

public sealed record GlobalSpoofStatus(
    bool Enabled,
    IReadOnlyList<GlobalProcessState> Processes,
    GlobalEngineTelemetry? Telemetry = null);

public sealed record GlobalSpoofRequest(string Operation, GlobalSpoofPolicy? Policy = null);

public sealed record GlobalSpoofResponse(GlobalSpoofStatus Status, int Error = 0, string? ErrorDetail = null);
