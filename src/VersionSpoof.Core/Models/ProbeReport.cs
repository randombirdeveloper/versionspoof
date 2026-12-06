namespace VersionSpoof.Core.Models;

public sealed record ProbeCheckItem(
    string LayerName,
    string ExpectedValue,
    string ActualValue,
    bool Passed,
    bool Skipped = false);

public sealed class ProbeReport
{
    public bool Success { get; init; }
    public string ErrorMessage { get; init; } = string.Empty;
    public string RawOutput { get; init; } = string.Empty;
    public IReadOnlyList<ProbeCheckItem> Checks { get; init; } = Array.Empty<ProbeCheckItem>();

    public int PassedCount => Checks.Count(c => c.Passed && !c.Skipped);
    public int FailedCount => Checks.Count(c => !c.Passed && !c.Skipped);
    public int SkippedCount => Checks.Count(c => c.Skipped);
}
