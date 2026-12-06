namespace VersionSpoof.Core.Models;

public sealed record ProbeCheckItem(
    string LayerName,
    string ExpectedValue,
    string ActualValue,
    bool Passed,
    bool Skipped = false)
{
    public string? BaselineValue { get; init; }
    public bool Unavailable { get; init; }
    public bool WasAlreadyMatching => !Skipped && !Unavailable && Passed && BaselineValue is not null &&
        string.Equals(BaselineValue.Trim(), ExpectedValue.Trim(), StringComparison.OrdinalIgnoreCase);
}

public sealed class ProbeReport
{
    public bool Success { get; init; }
    public string ErrorMessage { get; init; } = string.Empty;
    public string BaselineError { get; init; } = string.Empty;
    public string RawOutput { get; init; } = string.Empty;
    public IReadOnlyList<ProbeCheckItem> Checks { get; init; } = [];

    public int PassedCount => Checks.Count(c => c.Passed && !c.Skipped && !c.Unavailable);
    public int FailedCount => Checks.Count(c => !c.Passed && !c.Skipped && !c.Unavailable);
    public int SkippedCount => Checks.Count(c => c.Skipped);
    public int UnavailableCount => Checks.Count(c => !c.Skipped && c.Unavailable);
    public bool IsInconclusive => string.IsNullOrWhiteSpace(ErrorMessage) &&
        FailedCount == 0 && (PassedCount == 0 || UnavailableCount > 0);
}
