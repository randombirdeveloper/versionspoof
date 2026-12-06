using VersionSpoof.App.Mvvm;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.App.ViewModels;

public sealed class PresetOptionViewModel(OsPreset preset, ILocalizationService localization) : ObservableObject
{
    public OsPreset Preset { get; } = preset;
    public string Id => Preset.Id;
    public string DisplayName => localization.GetString(Preset.NameKey);
    public string Description => localization.GetString(Preset.DescriptionKey);

    public void Refresh()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Description));
    }
}
