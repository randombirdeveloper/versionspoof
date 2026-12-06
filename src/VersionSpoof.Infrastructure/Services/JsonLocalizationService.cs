using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using VersionSpoof.Core.Interfaces;

namespace VersionSpoof.Infrastructure.Services;

public sealed class JsonLocalizationService : ILocalizationService, INotifyPropertyChanged
{
    private readonly Dictionary<string, Dictionary<string, string>> _catalogs = new(StringComparer.OrdinalIgnoreCase);
    private string _currentLanguage = "en";

    public JsonLocalizationService(string? localesDirectory = null, string? preferredLanguage = null)
    {
        if (localesDirectory is null)
        {
            LoadEmbeddedCatalogs();
            LoadCatalogs(Path.Combine(AppContext.BaseDirectory, "Locales"));
        }
        else
        {
            LoadCatalogs(localesDirectory);
        }

        var defaultLanguage = DetermineInitialLanguage(preferredLanguage);
        if (_catalogs.ContainsKey(defaultLanguage))
        {
            _currentLanguage = defaultLanguage;
        }
        else if (_catalogs.Count > 0)
        {
            _currentLanguage = _catalogs.Keys.First();
        }
    }

    public event EventHandler? LanguageChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public string CurrentLanguage => _currentLanguage;

    public IReadOnlyList<string> AvailableLanguages => _catalogs.Keys
        .OrderBy(k => k switch
        {
            "tr" => 0,
            "en" => 1,
            "de" => 2,
            "fr" => 3,
            "es" => 4,
            _ => 5
        })
        .ThenBy(k => k, StringComparer.OrdinalIgnoreCase)
        .ToList();

    public string this[string key] => GetString(key);

    public string GetString(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return string.Empty;
        }

        if (_catalogs.TryGetValue(_currentLanguage, out var currentDict) &&
            currentDict.TryGetValue(key, out var value))
        {
            return value;
        }

        if (_catalogs.TryGetValue("en", out var fallbackDict) &&
            fallbackDict.TryGetValue(key, out var fallbackValue))
        {
            return fallbackValue;
        }

        return key;
    }

    public string Format(string key, params object[] args)
    {
        var template = GetString(key);
        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    public string GetLanguageDisplayName(string languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return string.Empty;
        }

        var normalized = languageCode.Trim().ToLowerInvariant();
        if (_catalogs.TryGetValue(normalized, out var dict) &&
            dict.TryGetValue("Language_Name", out var displayName) &&
            !string.IsNullOrWhiteSpace(displayName))
        {
            return displayName;
        }

        return normalized.ToUpperInvariant();
    }

    public bool SetLanguage(string languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return false;
        }

        var normalized = languageCode.Trim().ToLowerInvariant();
        if (!_catalogs.ContainsKey(normalized))
        {
            return false;
        }

        if (string.Equals(_currentLanguage, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        _currentLanguage = normalized;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void LoadEmbeddedCatalogs()
    {
        const string prefix = "VersionSpoof.Locales.";
        const string suffix = ".json";
        var assembly = typeof(JsonLocalizationService).Assembly;
        foreach (var resourceName in assembly.GetManifestResourceNames())
        {
            if (!resourceName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !resourceName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var code = resourceName[prefix.Length..^suffix.Length].Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(code))
            {
                continue;
            }

            try
            {
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream is null)
                {
                    continue;
                }

                var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                if (entries is not null)
                {
                    _catalogs[code] = new Dictionary<string, string>(entries, StringComparer.OrdinalIgnoreCase);
                }
            }
            catch
            {
            }
        }
    }

    private void LoadCatalogs(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
        {
            var code = Path.GetFileNameWithoutExtension(file).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(code))
            {
                continue;
            }

            try
            {
                var json = File.ReadAllText(file);
                var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (entries is not null)
                {
                    _catalogs[code] = new Dictionary<string, string>(entries, StringComparer.OrdinalIgnoreCase);
                }
            }
            catch
            {
            }
        }
    }

    private string DetermineInitialLanguage(string? preferredLanguage)
    {
        if (!string.IsNullOrWhiteSpace(preferredLanguage))
        {
            var normalized = preferredLanguage.Trim().ToLowerInvariant();
            if (_catalogs.ContainsKey(normalized))
            {
                return normalized;
            }
        }

        var twoLetter = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        if (_catalogs.ContainsKey(twoLetter))
        {
            return twoLetter;
        }

        return _catalogs.ContainsKey("en") ? "en" : _catalogs.Keys.FirstOrDefault() ?? "en";
    }
}
