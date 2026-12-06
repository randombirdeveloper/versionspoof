using VersionSpoof.Core.Models;

namespace VersionSpoof.App.Services;

public interface IDiagnosticsLogService
{
    IReadOnlyList<DiagnosticLogEntry> Entries { get; }
    event EventHandler<DiagnosticLogEntry>? EntryAdded;
    event EventHandler? Cleared;
    void Log(DiagnosticSeverity severity, string message);
    void Clear();
    string FormatPlainText();
}
