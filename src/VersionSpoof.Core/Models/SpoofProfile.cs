using System.Globalization;

namespace VersionSpoof.Core.Models;

public sealed class SpoofProfile
{
    public string Name { get; set; } = string.Empty;
    public string PresetId { get; set; } = "win11_25h2";
    public uint Major { get; set; } = 10;
    public uint Minor { get; set; }
    public uint Build { get; set; } = 26200;
    public uint Revision { get; set; } = 2894;
    public uint ServicePack { get; set; }
    public uint DeviceFamily { get; set; } = 3;
    public string DisplayVersion { get; set; } = "25H2";
    public string ReleaseId { get; set; } = "2009";
    public string ProductName { get; set; } = "Windows 11 Pro";
    public string EditionId { get; set; } = "Professional";
    public string ExtraSystemFiles { get; set; } = string.Empty;
    public SpoofLayerFlags Flags { get; set; } = SpoofLayerFlags.All;
    public TargetScope TargetScope { get; set; } = TargetScope.AllApplications;
    public string TargetPath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public bool WaitForExit { get; set; }

    public string VersionString => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Build}.{Revision}");

    public bool StartsCommandSession() =>
        TargetScope == TargetScope.AllApplications && string.IsNullOrWhiteSpace(TargetPath);

    public SpoofProfile Clone() => new()
    {
        Name = Name,
        PresetId = PresetId,
        Major = Major,
        Minor = Minor,
        Build = Build,
        Revision = Revision,
        ServicePack = ServicePack,
        DeviceFamily = DeviceFamily,
        DisplayVersion = DisplayVersion,
        ReleaseId = ReleaseId,
        ProductName = ProductName,
        EditionId = EditionId,
        ExtraSystemFiles = ExtraSystemFiles,
        Flags = Flags,
        TargetScope = TargetScope,
        TargetPath = TargetPath,
        Arguments = Arguments,
        WorkingDirectory = WorkingDirectory,
        WaitForExit = WaitForExit
    };
}
