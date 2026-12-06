namespace VersionSpoof.Core.Interfaces;

public interface ILocalizationService
{
    string CurrentLanguage { get; }
    IReadOnlyList<string> AvailableLanguages { get; }
    event EventHandler? LanguageChanged;
    string GetString(string key);
    string Format(string key, params object[] args);
    bool SetLanguage(string languageCode);
}
