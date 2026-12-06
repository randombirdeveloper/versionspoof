using System.Security.Cryptography;

namespace VersionSpoof.Infrastructure.Services;

public static class ServicePayloadComparer
{
    public static bool Matches(string source, string installed, FileInfo[] files)
    {
        foreach (var file in files)
        {
            var target = new FileInfo(Path.Combine(installed, Path.GetRelativePath(source, file.FullName)));
            if (!target.Exists || target.Length != file.Length || (target.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return false;
            }
            using var original = file.OpenRead();
            using var copy = target.OpenRead();
            if (!SHA256.HashData(original).AsSpan().SequenceEqual(SHA256.HashData(copy)))
            {
                return false;
            }
        }
        return true;
    }

}
