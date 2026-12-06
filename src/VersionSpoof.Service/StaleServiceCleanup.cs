namespace VersionSpoof.Service;

public static class StaleServiceCleanup
{
    public static int CleanUnlockedSiblings(string? currentBaseDirectory = null)
    {
        var candidate = currentBaseDirectory ?? AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return 0;
        }

        var current = NormalizePath(candidate);
        var parent = Path.GetDirectoryName(current);
        if (string.IsNullOrWhiteSpace(parent))
        {
            return 0;
        }

        var expectedRoot = NormalizePath(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "VersionSpoof",
            "Service"));

        if (!string.Equals(NormalizePath(parent), expectedRoot, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return CleanUnlockedSiblingsInRoot(expectedRoot, current);
    }

    public static int CleanUnlockedSiblingsInRoot(string serviceRoot, string activeDirectory)
    {
        if (string.IsNullOrWhiteSpace(serviceRoot) || string.IsNullOrWhiteSpace(activeDirectory))
        {
            return 0;
        }

        var normalizedRoot = NormalizePath(serviceRoot);
        var normalizedActive = NormalizePath(activeDirectory);
        if (!Directory.Exists(normalizedRoot))
        {
            return 0;
        }

        var deleted = 0;
        try
        {
            var rootInfo = new DirectoryInfo(normalizedRoot);
            if ((rootInfo.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return 0;
            }

            foreach (var child in rootInfo.EnumerateDirectories())
            {
                var childPath = NormalizePath(child.FullName);
                if (string.Equals(childPath, normalizedActive, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                try
                {
                    Directory.Delete(childPath, recursive: true);
                    deleted++;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return deleted;
    }

    private static string NormalizePath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
