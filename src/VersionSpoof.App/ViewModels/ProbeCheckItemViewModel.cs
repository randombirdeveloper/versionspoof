using VersionSpoof.App.Mvvm;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.ViewModels;

public sealed class ProbeCheckItemViewModel(ProbeCheckItem item, ILocalizationService localization) : ObservableObject
{
    public string LayerName => item.LayerName;
    public string ExpectedValue => item.ExpectedValue;
    public string ActualValue => item.ActualValue;
    public bool Passed => item.Passed;
    public bool Skipped => item.Skipped;

    public string StatusKind => item.Skipped ? "Skip" : item.Passed ? "Pass" : "Fail";

    public string StatusBadge => item.Skipped
        ? localization.GetString("Verify_Skip")
        : item.Passed
            ? localization.GetString("Verify_Pass")
            : localization.GetString("Verify_Fail");

    public void Refresh()
    {
        OnPropertyChanged(nameof(StatusBadge));
    }
}
