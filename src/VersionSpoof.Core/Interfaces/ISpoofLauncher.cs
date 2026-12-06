using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface ISpoofLauncher
{
    int DetectPeArchitecture(string exePath);
    HostOsInfo GetHostOsVersion();
    LaunchResult Launch(SpoofProfile profile);
}
