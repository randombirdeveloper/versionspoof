using VersionSpoof.Core.Interfaces;

namespace VersionSpoof.Infrastructure.Services;

public sealed class PhysicalFileSystem : IFileSystem
{
    public bool FileExists(string path) => File.Exists(path);
    public bool DirectoryExists(string path) => Directory.Exists(path);
}
