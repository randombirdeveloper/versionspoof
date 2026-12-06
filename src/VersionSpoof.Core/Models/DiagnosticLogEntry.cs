namespace VersionSpoof.Core.Models;

public enum DiagnosticSeverity
{
    Info,
    Success,
    Warning,
    Error,
    CheckPass,
    CheckFail,
    CheckSkip
}

public sealed record DiagnosticLogEntry(
    DateTimeOffset Timestamp,
    DiagnosticSeverity Severity,
    string Message);
