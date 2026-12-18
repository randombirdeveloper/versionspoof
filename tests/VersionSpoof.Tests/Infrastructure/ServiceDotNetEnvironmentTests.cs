using System.ComponentModel;
using System.IO;
using VersionSpoof.App.Services;
using VersionSpoof.Infrastructure.Services;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class ServiceDotNetEnvironmentTests
{
    [Fact]
    public void ResolveDotNetRootExtractsUserLocalHostRootFromRuntimeDirectory()
    {
        var userRoot = @"C:\Users\Syrox\AppData\Local\Microsoft\dotnet";
        var runtimeDir = $@"{userRoot}\shared\Microsoft.NETCore.App\10.0.15\";

        var resolved = ServiceDotNetEnvironment.ResolveDotNetRoot(
            runtimeDir,
            dotNetRootX64: null,
            dotNetRoot: null,
            requiredMajorVersion: 10,
            path => EnumerateFakeDirectories(path, userRoot, "10.0.15"));

        Assert.Equal(userRoot, resolved);
    }

    [Fact]
    public void ResolveDotNetRootRejectsIncompatibleMajorVersionAndUsesFallbackRoot()
    {
        var legacyRoot = @"C:\Program Files\dotnet";
        var modernRoot = @"C:\Users\Syrox\AppData\Local\Microsoft\dotnet";
        var selfContainedRuntimeDir = @"C:\Temp\BundleExtract\app\";

        var resolved = ServiceDotNetEnvironment.ResolveDotNetRoot(
            selfContainedRuntimeDir,
            dotNetRootX64: legacyRoot,
            dotNetRoot: modernRoot,
            requiredMajorVersion: 10,
            path =>
            {
                if (path.StartsWith(legacyRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return EnumerateFakeDirectories(path, legacyRoot, "3.1.32");
                }
                if (path.StartsWith(modernRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return EnumerateFakeDirectories(path, modernRoot, "10.0.15");
                }
                return [];
            });

        Assert.Equal(modernRoot, resolved);
    }

    [Fact]
    public void ResolveDotNetRootReturnsNullWhenNoCompatibleRuntimeExists()
    {
        var legacyRoot = @"C:\Program Files\dotnet";

        var resolved = ServiceDotNetEnvironment.ResolveDotNetRoot(
            @"C:\App\Bundle\",
            dotNetRootX64: null,
            dotNetRoot: legacyRoot,
            requiredMajorVersion: 10,
            path => EnumerateFakeDirectories(path, legacyRoot, "3.1.32"));

        Assert.Null(resolved);
    }

    [Fact]
    public void BuildServiceEnvironmentReplacesDotNetRootEntriesAndPreservesOthers()
    {
        var existing = new[]
        {
            "CUSTOM_VAR=alpha",
            @"DOTNET_ROOT=C:\Old\dotnet",
            @"dotnet_root_x64=C:\Old\dotnet",
            "ANOTHER_VAR=beta"
        };

        var updated = ServiceDotNetEnvironment.BuildServiceEnvironment(
            existing,
            @"C:\Users\Syrox\AppData\Local\Microsoft\dotnet\");

        Assert.Equal(
            [
                "CUSTOM_VAR=alpha",
                "ANOTHER_VAR=beta",
                @"DOTNET_ROOT=C:\Users\Syrox\AppData\Local\Microsoft\dotnet",
                @"DOTNET_ROOT_X64=C:\Users\Syrox\AppData\Local\Microsoft\dotnet"
            ],
            updated);
    }

    [Fact]
    public void BuildServiceEnvironmentRemovesDotNetRootEntriesWhenRootIsNull()
    {
        var existing = new[]
        {
            @"DOTNET_ROOT=C:\Users\Syrox\AppData\Local\Microsoft\dotnet",
            @"DOTNET_ROOT_X64=C:\Users\Syrox\AppData\Local\Microsoft\dotnet",
            "KEEP_ME=1"
        };

        var updated = ServiceDotNetEnvironment.BuildServiceEnvironment(existing, null);

        Assert.Equal(["KEEP_ME=1"], updated);
    }

    [Fact]
    public void ExtractErrorCodeUnwrapsNestedWin32ExceptionFromServiceController()
    {
        var direct = ElevatedGlobalController.ExtractErrorCode(new Win32Exception(1053));
        var wrapped = ElevatedGlobalController.ExtractErrorCode(new InvalidOperationException("Cannot start", new Win32Exception(1058)));
        var fallback = ElevatedGlobalController.ExtractErrorCode(new IOException("broken"));

        Assert.Equal(1053, direct);
        Assert.Equal(1058, wrapped);
        Assert.Equal(1067, fallback);
    }

    [Fact]
    public void ExtractErrorCodeAndDetailPreserveSpecificExceptions()
    {
        Assert.Equal(2, ElevatedGlobalController.ExtractErrorCode(new FileNotFoundException("VersionSpoof.Service.exe")));
        Assert.Equal(3, ElevatedGlobalController.ExtractErrorCode(new DirectoryNotFoundException("Missing folder")));
        Assert.Equal(5, ElevatedGlobalController.ExtractErrorCode(new UnauthorizedAccessException("Access denied")));
        Assert.Equal(1460, ElevatedGlobalController.ExtractErrorCode(new TimeoutException("Pipe timed out")));
        Assert.Equal(1067, ElevatedGlobalController.ExtractErrorCode(new IOException("broken")));

        var wrapped = new InvalidOperationException("outer", new Win32Exception(1058, "inner detail"));
        Assert.Equal("inner detail", ElevatedGlobalController.ExtractErrorDetail(wrapped));
        Assert.Equal("plain detail", ElevatedGlobalController.ExtractErrorDetail(new IOException("plain detail")));
    }

    private static IEnumerable<string> EnumerateFakeDirectories(string path, string root, string version)
    {
        if (string.Equals(path, Path.Combine(root, "host", "fxr"), StringComparison.OrdinalIgnoreCase))
        {
            return [Path.Combine(path, version)];
        }

        if (string.Equals(path, Path.Combine(root, "shared", "Microsoft.NETCore.App"), StringComparison.OrdinalIgnoreCase))
        {
            return [Path.Combine(path, version)];
        }

        return [];
    }
}
