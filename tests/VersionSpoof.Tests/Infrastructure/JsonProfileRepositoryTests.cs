using System.IO;
using VersionSpoof.Core.Models;
using VersionSpoof.Infrastructure.Services;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class JsonProfileRepositoryTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _storePath;

    public JsonProfileRepositoryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"vs_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _storePath = Path.Combine(_tempDir, "profiles.json");
    }

    [Fact]
    public void SaveLoadUpdateAndDeleteProfilePersistsCleanly()
    {
        var repo = new JsonProfileRepository(_storePath);
        var profile = new SpoofProfile
        {
            Name = "GameProfile",
            PresetId = "win11_25h2",
            Build = 26200,
            TargetPath = @"C:\game.exe"
        };

        repo.SaveProfile(profile);
        var loaded = repo.GetProfile("gameprofile");
        Assert.NotNull(loaded);
        Assert.Equal(26200u, loaded.Build);

        profile.Build = 26300;
        repo.SaveProfile(profile);
        Assert.Single(repo.LoadProfiles());
        Assert.Equal(26300u, repo.GetProfile("GameProfile")?.Build);

        Assert.True(repo.DeleteProfile("GAMEPROFILE"));
        Assert.Empty(repo.LoadProfiles());
        Assert.False(repo.DeleteProfile("GAMEPROFILE"));
    }

    [Fact]
    public void ExportAndImportProfileRoundTripsData()
    {
        var repo = new JsonProfileRepository(_storePath);
        var exportPath = Path.Combine(_tempDir, "shared.json");
        var original = new SpoofProfile
        {
            Name = "Exported",
            PresetId = "winserver_2025",
            Major = 10,
            Minor = 0,
            Build = 26100,
            DeviceFamily = 4,
            ProductName = "Windows Server 2025 Standard",
            Flags = SpoofLayerFlags.SpoofPeb | SpoofLayerFlags.SpoofRegistry
        };

        repo.ExportProfile(original, exportPath);
        var imported = repo.ImportProfile(exportPath);

        Assert.NotNull(imported);
        Assert.Equal("Exported", imported.Name);
        Assert.Equal(4u, imported.DeviceFamily);
        Assert.Equal(original.Flags, imported.Flags);
    }

    [Fact]
    public void SaveAndLoadSettingsPersistsThemeAndLanguage()
    {
        var repo = new JsonProfileRepository(_storePath);
        repo.SaveSettings(new AppSettings
        {
            LanguageCode = "fr",
            LastProfileName = "Work",
            LastTargetPath = @"C:\app.exe",
            Theme = AppTheme.Light,
            MinimizeToTray = true
        });

        var loaded = repo.LoadSettings();

        Assert.Equal("fr", loaded.LanguageCode);
        Assert.Equal("Work", loaded.LastProfileName);
        Assert.Equal(@"C:\app.exe", loaded.LastTargetPath);
        Assert.Equal(AppTheme.Light, loaded.Theme);
        Assert.True(loaded.MinimizeToTray);
    }

    [Fact]
    public void CorruptedStoreReturnsEmptyDefaultsSafely()
    {
        File.WriteAllText(_storePath, "{ invalid json");
        var repo = new JsonProfileRepository(_storePath);

        Assert.Empty(repo.LoadProfiles());
        Assert.Equal(AppTheme.Dark, repo.LoadSettings().Theme);
    }

    [Fact]
    public void CorruptedStoreIsNotOverwrittenOnSave()
    {
        const string corruptPayload = "{ invalid json";
        File.WriteAllText(_storePath, corruptPayload);
        var repo = new JsonProfileRepository(_storePath);

        Assert.ThrowsAny<Exception>(() => repo.SaveProfile(new SpoofProfile { Name = "NewProfile" }));
        Assert.ThrowsAny<Exception>(() => repo.SaveSettings(new AppSettings { LanguageCode = "en" }));
        Assert.Equal(corruptPayload, File.ReadAllText(_storePath));
    }

    [Fact]
    public void NullStoreSectionsLoadSafelyWithoutThrowing()
    {
        File.WriteAllText(_storePath, "{\"Settings\": null, \"Profiles\": null}");
        var repo = new JsonProfileRepository(_storePath);

        Assert.Empty(repo.LoadProfiles());
        var settings = repo.LoadSettings();
        Assert.Equal(AppTheme.Dark, settings.Theme);
    }

    [Fact]
    public void NullProfileEntryIsSkippedOnLoad()
    {
        File.WriteAllText(_storePath, "{\"Settings\": {}, \"Profiles\": [null]}");
        var repo = new JsonProfileRepository(_storePath);

        Assert.Empty(repo.LoadProfiles());
    }

    [Fact]
    public void SaveGetAndDeleteTrimProfileNamesConsistently()
    {
        var repo = new JsonProfileRepository(_storePath);
        repo.SaveProfile(new SpoofProfile
        {
            Name = "  TrimmedProfile  ",
            Build = 26200
        });

        var loaded = Assert.Single(repo.LoadProfiles());
        Assert.Equal("TrimmedProfile", loaded.Name);
        Assert.NotNull(repo.GetProfile("  trimmedprofile "));
        Assert.True(repo.DeleteProfile(" TRIMMEDPROFILE  "));
        Assert.Empty(repo.LoadProfiles());
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
        }
    }
}
