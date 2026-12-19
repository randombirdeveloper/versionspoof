using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using VersionSpoof.Infrastructure.Services;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class JsonLocalizationServiceTests
{
    [Fact]
    public void AllFiveLocalesLoadAndMaintainExactKeyParity()
    {
        var localesDir = TestPaths.LocalesDirectory;
        var files = Directory.GetFiles(localesDir, "*.json");
        Assert.True(files.Length >= 5);

        var catalogs = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var code = Path.GetFileNameWithoutExtension(file);
            var json = File.ReadAllText(file);
            var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            Assert.NotNull(map);
            Assert.NotEmpty(map);
            catalogs[code] = map;
        }

        var baseline = catalogs["en"].Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        foreach (var (code, dict) in catalogs)
        {
            var currentKeys = dict.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            var missing = baseline.Except(currentKeys, StringComparer.Ordinal).ToList();
            var extra = currentKeys.Except(baseline, StringComparer.Ordinal).ToList();

            Assert.True(missing.Count == 0, $"Locale '{code}' is missing keys: {string.Join(", ", missing)}");
            Assert.True(extra.Count == 0, $"Locale '{code}' has extra keys: {string.Join(", ", extra)}");

            foreach (var (key, value) in dict)
            {
                Assert.False(string.IsNullOrWhiteSpace(value), $"Locale '{code}' has blank value for key '{key}'.");
            }
        }
    }

    [Fact]
    public void LocalesContainNativeUtf8Diacritics()
    {
        var tr = TestPaths.CreateLocalization("tr");
        var de = TestPaths.CreateLocalization("de");
        var fr = TestPaths.CreateLocalization("fr");
        var es = TestPaths.CreateLocalization("es");

        Assert.Contains("ü", tr.GetString("App_Subtitle"), StringComparison.Ordinal);
        Assert.Contains("ş", tr.GetString("Button_Launch"), StringComparison.Ordinal);
        Assert.Contains("ö", de.GetString("Header_DeleteProfile"), StringComparison.Ordinal);
        Assert.Contains("é", fr.GetString("Button_Verify"), StringComparison.Ordinal);
        Assert.Contains("ó", es.GetString("App_Subtitle"), StringComparison.Ordinal);
    }

    [Fact]
    public void SetLanguageRaisesEventAndUpdatesDisplayName()
    {
        var service = TestPaths.CreateLocalization("en");
        var raised = false;
        service.LanguageChanged += (_, _) => raised = true;

        Assert.Equal(["tr", "en", "de", "fr", "es"], service.AvailableLanguages);
        Assert.Equal("Türkçe", service.GetLanguageDisplayName("tr"));
        Assert.Equal("Français", service.GetLanguageDisplayName("fr"));
        Assert.True(service.SetLanguage("tr"));
        Assert.True(raised);
        Assert.Equal("tr", service.CurrentLanguage);
        Assert.Equal("Başlat", service.GetString("Button_Launch"));
        Assert.False(service.SetLanguage("xx"));
    }

    [Fact]
    public void AllXamlLocalizationKeysExistInCatalog()
    {
        var enPath = Path.Combine(TestPaths.LocalesDirectory, "en.json");
        var enMap = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(enPath));
        Assert.NotNull(enMap);

        var appDir = Path.Combine(TestPaths.RepositoryRoot, "src", "VersionSpoof.App");
        var xamlFiles = Directory.GetFiles(appDir, "*.xaml", SearchOption.AllDirectories);
        var missing = new List<string>();

        foreach (var file in xamlFiles)
        {
            var content = File.ReadAllText(file);
            foreach (Match match in Regex.Matches(content, @"Loc\[([^\]]+)\]"))
            {
                var key = match.Groups[1].Value;
                if (!enMap.ContainsKey(key))
                {
                    missing.Add($"{Path.GetFileName(file)}: {key}");
                }
            }
        }

        Assert.True(missing.Count == 0, $"Missing XAML localization keys: {string.Join(", ", missing)}");
    }
}
