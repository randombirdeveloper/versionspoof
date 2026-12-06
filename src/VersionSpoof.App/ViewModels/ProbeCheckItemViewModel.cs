using VersionSpoof.App.Mvvm;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.ViewModels;

public sealed class ProbeCheckItemViewModel(ProbeCheckItem item, ILocalizationService localization) : ObservableObject
{
    public string LayerName => item.LayerName;
    public string ExpectedValue => item.ExpectedValue;
    public string BaselineValue => item.BaselineValue ?? localization.GetString("Verify_Unavailable");
    public string ActualValue => item.Unavailable ? localization.GetString("Verify_Unavailable") : item.ActualValue;
    public bool Passed => item.Passed;
    public bool Skipped => item.Skipped;

    public string StatusKind => item.Skipped ? "Skip" : item.Unavailable ? "Unavailable" : item.Passed ? "Pass" : "Fail";

    public string StatusBadge => localization.GetString(StatusKind switch
    {
        "Skip" => "Verify_Skip",
        "Unavailable" => "Verify_Unavailable",
        "Pass" => item.WasAlreadyMatching ? "Verify_AlreadyMatched" : "Verify_Matched",
        _ => "Verify_Mismatch"
    });

    public void Refresh()
    {
        OnPropertyChanged(nameof(StatusBadge));
        OnPropertyChanged(nameof(BaselineValue));
        OnPropertyChanged(nameof(ActualValue));
    }
}
