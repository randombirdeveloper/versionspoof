using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface ICliParser
{
    CliOptions Parse(string[] args);
    SpoofProfile BuildProfile(CliOptions options, IPresetCatalog presetCatalog);
}
