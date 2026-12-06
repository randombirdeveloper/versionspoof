using System.Runtime.InteropServices;

namespace VersionSpoof.Infrastructure.Services;

public static class ServiceDotNetEnvironment
{
    private const string DotNetRootVariable = "DOTNET_ROOT";
    private const string DotNetRootX64Variable = "DOTNET_ROOT_X64";

    public static string? ResolveDotNetRoot() =>
        ResolveDotNetRoot(
            RuntimeEnvironment.GetRuntimeDirectory(),
            Environment.GetEnvironmentVariable(DotNetRootX64Variable),
            Environment.GetEnvironmentVariable(DotNetRootVariable),
            Environment.Version.Major,
            DefaultEnumerateDirectories);

    public static string? ResolveDotNetRoot(
        string? runtimeDirectory,
        string? dotNetRootX64,
        string? dotNetRoot,
        int requiredMajorVersion,
        Func<string, IEnumerable<string>>? enumerateDirectories = null)
    {
        var listDirectories = enumerateDirectories ?? DefaultEnumerateDirectories;
        var fromRuntime = TryExtractDotNetRootFromRuntimeDirectory(runtimeDirectory);
        if (IsValidDotNetRoot(fromRuntime, requiredMajorVersion, listDirectories))
        {
            return NormalizeDirectory(fromRuntime!);
        }

        foreach (var candidate in new[] { dotNetRootX64, dotNetRoot })
        {
            if (IsValidDotNetRoot(candidate, requiredMajorVersion, listDirectories))
            {
                return NormalizeDirectory(candidate!);
            }
        }

        return null;
    }

    public static string[] BuildServiceEnvironment(string[]? existingEnvironment, string? dotNetRoot)
    {
        var entries = new List<string>();
        if (existingEnvironment is not null)
        {
            foreach (var entry in existingEnvironment)
            {
                if (string.IsNullOrWhiteSpace(entry))
                {
                    continue;
                }
                if (entry.StartsWith($"{DotNetRootVariable}=", StringComparison.OrdinalIgnoreCase) ||
                    entry.StartsWith($"{DotNetRootX64Variable}=", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                entries.Add(entry);
            }
        }

        if (!string.IsNullOrWhiteSpace(dotNetRoot))
        {
            var normalized = NormalizeDirectory(dotNetRoot);
            entries.Add($"{DotNetRootVariable}={normalized}");
            entries.Add($"{DotNetRootX64Variable}={normalized}");
        }

        return [.. entries];
    }

    private static string? TryExtractDotNetRootFromRuntimeDirectory(string? runtimeDirectory)
    {
        if (string.IsNullOrWhiteSpace(runtimeDirectory))
        {
            return null;
        }

        var versionDir = NormalizeDirectory(runtimeDirectory);
        var frameworkDir = Path.GetDirectoryName(versionDir);
        var sharedDir = frameworkDir is null ? null : Path.GetDirectoryName(frameworkDir);
        var rootDir = sharedDir is null ? null : Path.GetDirectoryName(sharedDir);

        if (frameworkDir is null || sharedDir is null || rootDir is null)
        {
            return null;
        }

        if (!string.Equals(Path.GetFileName(frameworkDir), "Microsoft.NETCore.App", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetFileName(sharedDir), "shared", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return rootDir;
    }

    private static bool IsValidDotNetRoot(
        string? candidate,
        int requiredMajorVersion,
        Func<string, IEnumerable<string>> enumerateDirectories)
    {
        if (string.IsNullOrWhiteSpace(candidate) || !Path.IsPathFullyQualified(candidate))
        {
            return false;
        }

        var normalized = NormalizeDirectory(candidate);
        var prefix = $"{requiredMajorVersion}.";
        var hasFxr = enumerateDirectories(Path.Combine(normalized, "host", "fxr"))
            .Any(dir => Path.GetFileName(NormalizeDirectory(dir)).StartsWith(prefix, StringComparison.Ordinal));
        if (!hasFxr)
        {
            return false;
        }

        return enumerateDirectories(Path.Combine(normalized, "shared", "Microsoft.NETCore.App"))
            .Any(dir => Path.GetFileName(NormalizeDirectory(dir)).StartsWith(prefix, StringComparison.Ordinal));
    }

    private static string NormalizeDirectory(string path) =>
        path.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static IEnumerable<string> DefaultEnumerateDirectories(string path) =>
        Directory.Exists(path) ? Directory.EnumerateDirectories(path) : [];
}
