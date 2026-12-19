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
    public bool IsSignatureBlocked => state.Error == 577;
    public bool IsDynamicCodeBlocked => state.Error == 1655;
    public string StatusKind => state.Unsupported ? "Warning" : state.Error != 0 ? "Error" : state.Active ? "Active" : "Inactive";
    public string StatusText => localization.GetString(state.StatusKey);
    public string StatusDetailText => state.Error switch
    {
        577 => localization.GetString("Global_SignatureBlockedHint"),
        1655 => localization.GetString("Global_DynamicCodeBlockedHint"),
        _ => string.Empty
    };
    public bool HasStatusDetail => !string.IsNullOrEmpty(StatusDetailText);
    public string CaptureModeText => localization.GetString(state.CaptureModeKey);

    public void Refresh()
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusDetailText));
        OnPropertyChanged(nameof(HasStatusDetail));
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
