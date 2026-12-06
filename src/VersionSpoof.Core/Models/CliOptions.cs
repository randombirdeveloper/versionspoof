namespace VersionSpoof.Core.Models;

public sealed class CliOptions
{
    public bool HasCliIntent { get; set; }
    public bool ShowHelp { get; set; }
    public bool RunVerificationTest { get; set; }
    public string? GlobalOperation { get; set; }
    public bool GlobalAllSessions { get; set; }
    public bool GlobalIncludeExisting { get; set; }
    public List<string> GlobalExcludedPaths { get; } = [];
    public List<string> GlobalIfeoTargets { get; } = [];
    public List<string> GlobalAppRuleSpecs { get; } = [];
    public bool GlobalOnlyMatchingRules { get; set; }
    public bool GlobalPersist { get; set; }
    public bool StartSession { get; set; }
    public bool ListPresets { get; set; }
    public bool ListProfiles { get; set; }
    public string? ProfileName { get; set; }
    public string? Language { get; set; }
    public string? PresetId { get; set; }
    public uint? Major { get; set; }
    public uint? Minor { get; set; }
    public uint? Build { get; set; }
    public uint? Revision { get; set; }
    public uint? ServicePack { get; set; }
    public uint? DeviceFamily { get; set; }
    public string? DisplayVersion { get; set; }
    public string? ReleaseId { get; set; }
    public string? ProductName { get; set; }
    public string? EditionId { get; set; }
    public string? ExtraSystemFiles { get; set; }
    public bool NoPeb { get; set; }
    public bool NoFiles { get; set; }
    public bool NoRegistry { get; set; }
    public bool NoBranding { get; set; }
    public bool NoChildren { get; set; }
    public bool WaitForExit { get; set; }
    public string? WorkingDirectory { get; set; }
    public string? TargetPath { get; set; }
    public string Arguments { get; set; } = string.Empty;
    public bool HasErrors { get; set; }
    public string ErrorKey { get; set; } = string.Empty;
    public string ErrorToken { get; set; } = string.Empty;
}
