using VersionSpoof.App.Mvvm;
using VersionSpoof.Core.Interfaces;

namespace VersionSpoof.App.ViewModels;

public sealed class LocalizationProxy : ObservableObject
{
    private readonly ILocalizationService _localization;

    public LocalizationProxy(ILocalizationService localization)
    {
        _localization = localization;
        _localization.LanguageChanged += OnLanguageChanged;
    }

    public string this[string key] => _localization.GetString(key);

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged("Item[]");
    }
}
