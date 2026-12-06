using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface IPresetCatalog
{
    IReadOnlyList<OsPreset> GetAll();
    OsPreset? GetById(string id);
    void ApplyPreset(SpoofProfile profile, OsPreset preset);
}
