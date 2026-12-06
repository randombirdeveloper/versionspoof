using System.Reflection;
using System.Security.Cryptography;

namespace VersionSpoof.Infrastructure.Services;

public static class EmbeddedRuntimeExtractor
{
    public const string ResourcePrefix = "VersionSpoof.Embedded.";

    private static readonly string[] NativeRuntimeFiles =
    [
        "VersionSpoofBridge64.dll",
        "VersionSpoofHook64.dll",
        "VersionSpoofHook32.dll",
        "VersionSpoofHelper64.exe",
        "VersionSpoofHelper32.exe"
    ];

    private static readonly string[] ServicePayloadFiles =
    [
        "VersionSpoof.Service.exe",
        "VersionSpoofBridge64.dll",
        "VersionSpoofHook64.dll",
        "VersionSpoofHook32.dll",
        "VersionSpoofHelper64.exe",
        "VersionSpoofHelper32.exe"
    ];

    private static readonly Lock ExtractLock = new();
    private static string? _cachedRuntimeDirectory;

    public static string ResolveRuntimeDirectory(Assembly? resourceAssembly = null, string? cacheRootOverride = null)
    {
        var baseDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        if (resourceAssembly is null && cacheRootOverride is null &&
            File.Exists(Path.Combine(baseDir, "VersionSpoofBridge64.dll")))
        {
            return baseDir;
        }

        lock (ExtractLock)
        {
            if (resourceAssembly is null && cacheRootOverride is null &&
                _cachedRuntimeDirectory is not null &&
                File.Exists(Path.Combine(_cachedRuntimeDirectory, "VersionSpoofBridge64.dll")))
            {
                return _cachedRuntimeDirectory;
            }

            var assembly = resourceAssembly ?? Assembly.GetEntryAssembly() ?? typeof(EmbeddedRuntimeExtractor).Assembly;
            if (!HasAllResources(assembly, NativeRuntimeFiles))
            {
                return baseDir;
            }

            var fingerprint = ComputeCombinedFingerprint(assembly, NativeRuntimeFiles);
            var cacheRoot = cacheRootOverride ??
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VersionSpoof", "Runtime");
            var targetDir = Path.Combine(cacheRoot, fingerprint);
            ExtractResources(assembly, NativeRuntimeFiles, targetDir);

            if (resourceAssembly is null && cacheRootOverride is null)
            {
                _cachedRuntimeDirectory = targetDir;
            }

            return targetDir;
        }
    }

    public static string? PrepareServicePayloadDirectory(
        out bool shouldCleanupDirectory,
        Assembly? resourceAssembly = null,
        string? stagingRootOverride = null)
    {
        shouldCleanupDirectory = false;
        var basePayload = Path.Combine(AppContext.BaseDirectory, "ServicePayload");
        if (resourceAssembly is null && stagingRootOverride is null &&
            File.Exists(Path.Combine(basePayload, "VersionSpoof.Service.exe")))
        {
            return basePayload;
        }

        var assembly = resourceAssembly ?? Assembly.GetEntryAssembly() ?? typeof(EmbeddedRuntimeExtractor).Assembly;
        if (!HasAllResources(assembly, ServicePayloadFiles))
        {
            return Directory.Exists(basePayload) ? basePayload : null;
        }

        var fingerprint = ComputeCombinedFingerprint(assembly, ServicePayloadFiles);
        var root = stagingRootOverride ??
            Path.Combine(Path.GetTempPath(), "VersionSpoofServiceStage");
        var stagingDir = Path.Combine(root, $"{fingerprint}_{Guid.NewGuid():N}");
        ExtractResources(assembly, ServicePayloadFiles, stagingDir);
        shouldCleanupDirectory = true;
        return stagingDir;
    }

    public static bool HasEmbeddedNativeRuntime(Assembly? resourceAssembly = null)
    {
        var assembly = resourceAssembly ?? Assembly.GetEntryAssembly() ?? typeof(EmbeddedRuntimeExtractor).Assembly;
        return HasAllResources(assembly, NativeRuntimeFiles);
    }

    private static bool HasAllResources(Assembly assembly, string[] fileNames)
    {
        var available = assembly.GetManifestResourceNames();
        foreach (var fileName in fileNames)
        {
            var expected = ResourcePrefix + fileName;
            if (!available.Contains(expected, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static string ComputeCombinedFingerprint(Assembly assembly, string[] fileNames)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        foreach (var fileName in fileNames)
        {
            using var stream = assembly.GetManifestResourceStream(ResourcePrefix + fileName)
                ?? throw new FileNotFoundException(fileName);
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                hasher.AppendData(buffer, 0, read);
            }
        }

        var hash = hasher.GetHashAndReset();
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    private static void ExtractResources(Assembly assembly, string[] fileNames, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        foreach (var fileName in fileNames)
        {
            var destination = Path.Combine(targetDir, fileName);
            using var source = assembly.GetManifestResourceStream(ResourcePrefix + fileName)
                ?? throw new FileNotFoundException(fileName);
            var expectedHash = ComputeStreamHash(source);
            if (File.Exists(destination) && FileMatchesHash(destination, expectedHash))
            {
                continue;
            }

            source.Position = 0;
            var tempFile = Path.Combine(targetDir, $"{fileName}.{Guid.NewGuid():N}.tmp");
            try
            {
                using (var output = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    source.CopyTo(output);
                }

                try
                {
                    File.Move(tempFile, destination, overwrite: true);
                }
                catch (IOException) when (File.Exists(destination) && FileMatchesHash(destination, expectedHash))
                {
                }
                catch (UnauthorizedAccessException) when (File.Exists(destination) && FileMatchesHash(destination, expectedHash))
                {
                }
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    try
                    {
                        File.Delete(tempFile);
                    }
                    catch
                    {
                    }
                }
            }
        }
    }

    private static byte[] ComputeStreamHash(Stream stream)
    {
        stream.Position = 0;
        return SHA256.HashData(stream);
    }

    private static bool FileMatchesHash(string filePath, byte[] expectedHash)
    {
        try
        {
            using var file = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var actual = SHA256.HashData(file);
            return actual.AsSpan().SequenceEqual(expectedHash);
        }
        catch
        {
            return false;
        }
    }
}
