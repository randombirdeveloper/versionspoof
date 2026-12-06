using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface IProfileRepository
{
    IReadOnlyList<SpoofProfile> LoadProfiles();
    void SaveProfile(SpoofProfile profile);
    bool DeleteProfile(string name);
    AppSettings LoadSettings();
    void SaveSettings(AppSettings settings);
}
