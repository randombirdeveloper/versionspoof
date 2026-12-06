namespace VersionSpoof.Core.Models;

public sealed record HostOsInfo(
    uint Major,
    uint Minor,
    uint Build,
    uint Revision,
    bool IsAvailable)
{
    public string VersionString => IsAvailable
        ? $"{Major}.{Minor}.{Build}.{Revision}"
        : "Unknown";
}
