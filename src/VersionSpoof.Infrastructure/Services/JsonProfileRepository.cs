using System.Text.Json;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Infrastructure.Services;

public sealed class JsonProfileRepository : IProfileRepository
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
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

    public void SaveProfile(SpoofProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            return;
        }

        lock (_syncLock)
        {
            var store = ReadStore();
            var existingIndex = store.Profiles.FindIndex(p =>
                string.Equals(p.Name, profile.Name, StringComparison.OrdinalIgnoreCase));

            var copy = profile.Clone();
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

        lock (_syncLock)
        {
            var store = ReadStore();
            var removed = store.Profiles.RemoveAll(p =>
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (removed > 0)
            {
                WriteStore(store);
                return true;
            }
            return false;
        }
    }

    public AppSettings LoadSettings()
    {
        lock (_syncLock)
        {
            var store = ReadStore();
            return new AppSettings
            {
                LanguageCode = store.Settings.LanguageCode,
                LastProfileName = store.Settings.LastProfileName,
                LastTargetPath = store.Settings.LastTargetPath
            };
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        lock (_syncLock)
        {
            var store = ReadStore();
            store.Settings = new AppSettings
            {
                LanguageCode = settings.LanguageCode,
                LastProfileName = settings.LastProfileName,
                LastTargetPath = settings.LastTargetPath
            };
            WriteStore(store);
        }
    }

    private ProfileStore ReadStore()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new ProfileStore();
            }

            var json = File.ReadAllText(_filePath);
            var parsed = JsonSerializer.Deserialize<ProfileStore>(json, SerializerOptions);
            return parsed ?? new ProfileStore();
        }
        catch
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
        File.WriteAllText(_filePath, json);
    }

    private sealed class ProfileStore
    {
        public AppSettings Settings { get; set; } = new();
        public List<SpoofProfile> Profiles { get; set; } = [];
    }
}
