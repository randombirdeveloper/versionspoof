using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface ICliCommandFormatter
{
    string FormatCommand(SpoofProfile profile, string executableName = "VersionSpoof.exe");
}
