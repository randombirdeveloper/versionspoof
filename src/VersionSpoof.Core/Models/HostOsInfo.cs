using System.Globalization;

namespace VersionSpoof.Core.Models;

public sealed record HostOsInfo(
    uint Major,
    uint Minor,
    uint Build,
    uint Revision,
    bool IsAvailable)
{
    public string VersionString => IsAvailable
        ? string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Build}.{Revision}")
        : string.Empty;

    public string FormatVersion(string unavailableFallback) => IsAvailable
        ? VersionString
        : unavailableFallback;
}
