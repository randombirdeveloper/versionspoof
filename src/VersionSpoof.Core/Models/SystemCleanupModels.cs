namespace VersionSpoof.Core.Models;

public sealed record SystemCleanupOptions(
    bool RemoveService,
    bool RemoveContextMenu,
    bool RemoveIfeoEntries,
    bool RemovePersistedPolicy,
    bool RemoveServiceFiles,
    bool RemoveSavedProfiles)
{
    public bool HasAnySelection =>
        RemoveService ||
        RemoveContextMenu ||
        RemoveIfeoEntries ||
        RemovePersistedPolicy ||
        RemoveServiceFiles ||
        RemoveSavedProfiles;

    public bool RequiresElevation =>
        RemoveService ||
        RemoveIfeoEntries ||
        RemovePersistedPolicy ||
        RemoveServiceFiles;
}

public sealed record SystemCleanupResult(
    bool Success,
    IReadOnlyList<string> CompletedStepKeys,
    IReadOnlyList<string> FailedStepKeys,
    string? ErrorMessage = null);
