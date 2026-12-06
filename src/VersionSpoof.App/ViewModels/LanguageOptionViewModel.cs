using VersionSpoof.App.Mvvm;

namespace VersionSpoof.App.ViewModels;

public sealed class LanguageOptionViewModel(string code, string displayName, bool isSelected) : ObservableObject
{
    private bool _isSelected = isSelected;

    public string Code { get; } = code;
    public string FlagImageSource { get; } = $"/VersionSpoof;component/Assets/Flags/{code}.png";
    public string DisplayName { get; } = displayName;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
