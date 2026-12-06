namespace VersionSpoof.Core.Models;

public sealed class ProbePayload
{
    public int OsMajor { get; set; }
    public int OsMinor { get; set; }
    public int OsBuild { get; set; }
    public int OsRevision { get; set; }
    public string? NtosFileVersion { get; set; }
    public int NtosMajor { get; set; }
    public int NtosMinor { get; set; }
    public int NtosBuild { get; set; }
    public int NtosPrivate { get; set; }
    public string? RegCurrentBuild { get; set; }
    public string? RegUbr { get; set; }
    public string? RegDisplayVersion { get; set; }
    public string? RegProductName { get; set; }
    public string? RegReleaseId { get; set; }
    public string? RegEditionId { get; set; }
    public int DeviceFamily { get; set; } = -1;
    public string? WmiVersion { get; set; }
    public string? WmiCaption { get; set; }
    public string? ChildCmdVer { get; set; }
}
