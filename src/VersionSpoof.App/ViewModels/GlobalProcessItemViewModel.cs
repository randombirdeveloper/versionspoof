using System.IO;
using VersionSpoof.App.Mvvm;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.ViewModels;

public sealed class GlobalProcessItemViewModel(GlobalProcessState state, ILocalizationService localization) : ObservableObject
{
    public int ProcessId => state.ProcessId;
    public string FullPath => state.Path;
    public string ProcessName { get; } = ResolveProcessName(state.Path);
    public int Error => state.Error;
    public bool Active => state.Active;
    public bool Unsupported => state.Unsupported;
    public string StatusKind => state.Unsupported ? "Warning" : state.Error != 0 ? "Error" : state.Active ? "Active" : "Inactive";
    public string StatusText => localization.GetString(state.StatusKey);
    public string CaptureModeText => localization.GetString(state.CaptureModeKey);

    public void Refresh()
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(CaptureModeText));
    }

    private static string ResolveProcessName(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var fileName = Path.GetFileName(path);
        return string.IsNullOrWhiteSpace(fileName) ? path : fileName;
    }
}
