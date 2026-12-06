using System.Globalization;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.ViewModels;

public sealed class DiagnosticLogEntryViewModel(DiagnosticLogEntry entry)
{
    public string TimestampText { get; } = entry.Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    public string SeverityKey { get; } = entry.Severity.ToString();
    public string Message { get; } = entry.Message;
}
