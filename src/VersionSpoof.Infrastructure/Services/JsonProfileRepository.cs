using System.Text.Json;
using System.Text.Json.Serialization;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Infrastructure.Services;

public sealed class JsonProfileRepository : IProfileRepository, ISettingsRepository
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _filePath;
    private readonly Lock _syncLock = new();

    public JsonProfileRepository(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(AppContext.BaseDirectory, "profiles.json");
    }

    public IReadOnlyList<SpoofProfile> LoadProfiles()
    {
        lock (_syncLock)
        {
            var store = ReadStore();
            return store.Profiles.Select(p => p.Clone()).ToList();
        }
    }

    public SpoofProfile? GetProfile(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var normalizedName = name.Trim();
        lock (_syncLock)
        {
            var store = ReadStore();
            var match = store.Profiles.FirstOrDefault(p =>
                string.Equals(p.Name?.Trim(), normalizedName, StringComparison.OrdinalIgnoreCase));
            return match?.Clone();
        }
    }

    public void SaveProfile(SpoofProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            return;
        }

        var normalizedName = profile.Name.Trim();
        lock (_syncLock)
        {
            var store = ReadStore(throwOnError: true);
            var existingIndex = store.Profiles.FindIndex(p =>
                string.Equals(p.Name?.Trim(), normalizedName, StringComparison.OrdinalIgnoreCase));

            var copy = profile.Clone();
            copy.Name = normalizedName;
            if (existingIndex >= 0)
            {
                store.Profiles[existingIndex] = copy;
            }
            else
            {
                store.Profiles.Add(copy);
            }

            WriteStore(store);
        }
    }

    public bool DeleteProfile(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var normalizedName = name.Trim();
        lock (_syncLock)
        {
            var store = ReadStore(throwOnError: true);
            var removed = store.Profiles.RemoveAll(p =>
                string.Equals(p.Name?.Trim(), normalizedName, StringComparison.OrdinalIgnoreCase));
            if (removed > 0)
            {
                WriteStore(store);
                return true;
            }
            return false;
        }
    }

    public void ExportProfile(SpoofProfile profile, string filePath)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(profile.Clone(), SerializerOptions);
        File.WriteAllText(filePath, json);
    }

    public SpoofProfile? ImportProfile(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            var json = File.ReadAllText(filePath);
            var imported = JsonSerializer.Deserialize<SpoofProfile>(json, SerializerOptions);
            return imported?.Clone();
        }
        catch
        {
            return null;
        }
    }

    public AppSettings LoadSettings()
    {
        lock (_syncLock)
        {
            var store = ReadStore(throwOnError: false);
            return new AppSettings
            {
                LanguageCode = store.Settings.LanguageCode,
                LastProfileName = store.Settings.LastProfileName,
                LastTargetPath = store.Settings.LastTargetPath,
                Theme = store.Settings.Theme,
                MinimizeToTray = store.Settings.MinimizeToTray,
                CloseBehavior = store.Settings.CloseBehavior,
                AlwaysShowTrayIcon = store.Settings.AlwaysShowTrayIcon,
                HideUnsupportedGlobalProcesses = store.Settings.HideUnsupportedGlobalProcesses
            };
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        lock (_syncLock)
        {
            var store = ReadStore(throwOnError: true);
            store.Settings = new AppSettings
            {
                LanguageCode = settings.LanguageCode,
                LastProfileName = settings.LastProfileName,
                LastTargetPath = settings.LastTargetPath,
                Theme = settings.Theme,
                MinimizeToTray = settings.MinimizeToTray,
                CloseBehavior = settings.CloseBehavior,
                AlwaysShowTrayIcon = settings.AlwaysShowTrayIcon,
                HideUnsupportedGlobalProcesses = settings.HideUnsupportedGlobalProcesses
            };
            WriteStore(store);
        }
    }

    private ProfileStore ReadStore(bool throwOnError = false)
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new ProfileStore();
            }

            var json = File.ReadAllText(_filePath);
            var parsed = JsonSerializer.Deserialize<ProfileStore>(json, SerializerOptions);
            var store = parsed ?? new ProfileStore();
            store.Settings ??= new AppSettings();
            store.Profiles = (store.Profiles ?? []).Where(p => p is not null).ToList();
            return store;
        }
        catch when (!throwOnError)
        {
            return new ProfileStore();
        }
    }

    private void WriteStore(ProfileStore store)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(store, SerializerOptions);
        var tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
            }
            throw;
        }
    }

    private sealed class ProfileStore
    {
        public AppSettings Settings { get; set; } = new();
        public List<SpoofProfile> Profiles { get; set; } = [];
    }
}
