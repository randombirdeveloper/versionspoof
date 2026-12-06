using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface ISettingsRepository
{
    AppSettings LoadSettings();
    void SaveSettings(AppSettings settings);
}
