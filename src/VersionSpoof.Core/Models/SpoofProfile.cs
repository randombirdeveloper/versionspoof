namespace VersionSpoof.Core.Models;

public sealed class SpoofProfile
{
    public string Name { get; set; } = string.Empty;
    public string PresetId { get; set; } = "win11_24h2";
    public uint Major { get; set; } = 10;
    public uint Minor { get; set; } = 0;
    public uint Build { get; set; } = 26100;
    public uint Revision { get; set; } = 2033;
    public uint ServicePack { get; set; } = 0;
    public uint DeviceFamily { get; set; } = 3;
    public string DisplayVersion { get; set; } = "24H2";
    public string ReleaseId { get; set; } = "2009";
    public string ProductName { get; set; } = "Windows 11 Pro";
    public string EditionId { get; set; } = "Professional";
    public string ExtraSystemFiles { get; set; } = string.Empty;
    public SpoofLayerFlags Flags { get; set; } = SpoofLayerFlags.All;
    public string TargetPath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public bool WaitForExit { get; set; }

    public SpoofProfile Clone()
    {
        return new SpoofProfile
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
            TargetPath = TargetPath,
            Arguments = Arguments,
            WorkingDirectory = WorkingDirectory,
            WaitForExit = WaitForExit
        };
    }
}
