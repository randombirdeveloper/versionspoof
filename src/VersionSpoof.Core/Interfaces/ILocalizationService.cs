namespace VersionSpoof.Core.Interfaces;

public interface ILocalizationService
{
    string CurrentLanguage { get; }
    IReadOnlyList<string> AvailableLanguages { get; }
    event EventHandler? LanguageChanged;
    string GetString(string key);
    string Format(string key, params object[] args);
    string GetLanguageDisplayName(string languageCode);
    bool SetLanguage(string languageCode);
}
