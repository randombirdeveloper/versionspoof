using System.Globalization;
using System.Text;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.Services;

public sealed class DiagnosticsLogService(TimeProvider? timeProvider = null) : IDiagnosticsLogService
{
    private const int MaxEntries = 500;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly List<DiagnosticLogEntry> _entries = [];

    public IReadOnlyList<DiagnosticLogEntry> Entries => _entries;

    public event EventHandler<DiagnosticLogEntry>? EntryAdded;
    public event EventHandler? Cleared;

    public void Log(DiagnosticSeverity severity, string message)
    {
        var entry = new DiagnosticLogEntry(_timeProvider.GetLocalNow(), severity, message);
        if (_entries.Count >= MaxEntries)
        {
            _entries.RemoveAt(0);
        }

        _entries.Add(entry);
        EntryAdded?.Invoke(this, entry);
    }

    public void Clear()
    {
        _entries.Clear();
        Cleared?.Invoke(this, EventArgs.Empty);
    }

    public string FormatPlainText()
    {
        var sb = new StringBuilder();
        foreach (var entry in _entries)
        {
            sb.Append('[')
              .Append(entry.Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture))
              .Append("] ")
              .AppendLine(entry.Message);
        }

        return sb.ToString();
    }
}
