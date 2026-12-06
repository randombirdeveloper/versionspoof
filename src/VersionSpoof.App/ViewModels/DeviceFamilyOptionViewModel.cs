using VersionSpoof.App.Mvvm;
using VersionSpoof.Core.Interfaces;

namespace VersionSpoof.App.ViewModels;

public sealed class DeviceFamilyOptionViewModel(uint value, string labelKey, ILocalizationService localization) : ObservableObject
{
    public uint Value { get; } = value;
    public string DisplayName => localization.GetString(labelKey);

    public void Refresh()
    {
        OnPropertyChanged(nameof(DisplayName));
    }
}
