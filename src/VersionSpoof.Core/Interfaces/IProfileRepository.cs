using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface IProfileRepository
{
    IReadOnlyList<SpoofProfile> LoadProfiles();
    SpoofProfile? GetProfile(string name);
    void SaveProfile(SpoofProfile profile);
    bool DeleteProfile(string name);
    void ExportProfile(SpoofProfile profile, string filePath);
    SpoofProfile? ImportProfile(string filePath);
}
