namespace VersionSpoof.Core.Models;

public sealed record OsPreset(
    string Id,
    string NameKey,
    string DescriptionKey,
    uint Major,
    uint Minor,
    uint Build,
    uint Revision,
    uint ServicePack,
    uint DeviceFamily,
    string DisplayVersion,
    string ReleaseId,
    string ProductName,
    string EditionId);
