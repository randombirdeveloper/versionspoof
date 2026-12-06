using System.IO;
using Microsoft.Win32;
using VersionSpoof.Core.Models;
using VersionSpoof.Infrastructure.Services;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class SystemIntegrationTests
{
    [Fact]
    public void ShellContextMenuServiceInstallsAndUninstallsUnderDisposableHkcuKey()
    {
        var testSubKey = $@"Software\VersionSpoof_UnitTest_{Guid.NewGuid():N}";
        var service = new ShellContextMenuService(testSubKey);
        var localization = TestPaths.CreateLocalization("en");
        var fakeExePath = @"C:\Tools\VersionSpoof\VersionSpoof.exe";

        try
        {
            Assert.False(service.IsInstalled());

            service.Install(fakeExePath, localization);
            Assert.True(service.IsInstalled());

            using (var rootKey = Registry.CurrentUser.OpenSubKey(testSubKey, writable: false))
            {
                Assert.NotNull(rootKey);
                Assert.Equal($"\"{fakeExePath}\",0", rootKey.GetValue("Icon") as string);
                Assert.Equal(string.Empty, rootKey.GetValue("SubCommands") as string);
            }

            using (var shellKey = Registry.CurrentUser.OpenSubKey($@"{testSubKey}\shell", writable: false))
            {
                Assert.NotNull(shellKey);
                Assert.Equal(16, shellKey.GetSubKeyNames().Length);
            }

            using (var commandKey = Registry.CurrentUser.OpenSubKey($@"{testSubKey}\shell\03_Win11_25H2\command", writable: false))
            {
                Assert.NotNull(commandKey);
                Assert.Equal($"\"{fakeExePath}\" --preset win11_25h2 -- \"%1\"", commandKey.GetValue(string.Empty) as string);
            }

            service.Uninstall();
            Assert.False(service.IsInstalled());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(testSubKey, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void SystemCleanupOptionsComputesSelectionAndElevationRequirements()
    {
        var none = new SystemCleanupOptions(false, false, false, false, false, false);
        Assert.False(none.HasAnySelection);
        Assert.False(none.RequiresElevation);

        var contextMenuOnly = new SystemCleanupOptions(false, true, false, false, false, false);
        Assert.True(contextMenuOnly.HasAnySelection);
        Assert.False(contextMenuOnly.RequiresElevation);

        var profilesOnly = new SystemCleanupOptions(false, false, false, false, false, true);
        Assert.True(profilesOnly.HasAnySelection);
        Assert.False(profilesOnly.RequiresElevation);

        var userOnly = new SystemCleanupOptions(false, true, false, false, false, true);
        Assert.True(userOnly.HasAnySelection);
        Assert.False(userOnly.RequiresElevation);

        var serviceOnly = new SystemCleanupOptions(true, false, false, false, false, false);
        Assert.True(serviceOnly.HasAnySelection);
        Assert.True(serviceOnly.RequiresElevation);

        var ifeoOnly = new SystemCleanupOptions(false, false, true, false, false, false);
        Assert.True(ifeoOnly.HasAnySelection);
        Assert.True(ifeoOnly.RequiresElevation);

        var persistedPolicyOnly = new SystemCleanupOptions(false, false, false, true, false, false);
        Assert.True(persistedPolicyOnly.HasAnySelection);
        Assert.True(persistedPolicyOnly.RequiresElevation);

        var serviceFilesOnly = new SystemCleanupOptions(false, false, false, false, true, false);
        Assert.True(serviceFilesOnly.HasAnySelection);
        Assert.True(serviceFilesOnly.RequiresElevation);
    }

    [Fact]
    public async Task SystemCleanupServiceSelectivelyRemovesUserAndDisposableArtifacts()
    {
        var testSubKey = $@"Software\VersionSpoof_UnitTest_{Guid.NewGuid():N}";
        var tempRoot = Path.Combine(Path.GetTempPath(), $"VersionSpoof_CleanupTest_{Guid.NewGuid():N}");
        var profilesPath = Path.Combine(tempRoot, "profiles.json");
        var policyPath = Path.Combine(tempRoot, "global-policy.json");
        var serviceRootPath = Path.Combine(tempRoot, "VersionSpoof", "Service");
        var versionFolder = Path.Combine(serviceRootPath, "v1");
        var serviceBinary = Path.Combine(versionFolder, "VersionSpoof.Service.exe");

        try
        {
            Directory.CreateDirectory(versionFolder);
            File.WriteAllText(profilesPath, "[]");
            File.WriteAllText(policyPath, "{}");
            File.WriteAllText(serviceBinary, "binary");

            var contextMenu = new ShellContextMenuService(testSubKey);
            contextMenu.Install(@"C:\Tools\VersionSpoof\VersionSpoof.exe", TestPaths.CreateLocalization("en"));
            Assert.True(contextMenu.IsInstalled());

            var cleanupService = new SystemCleanupService(
                contextMenu,
                globalController: null,
                profilesPath: profilesPath,
                persistedPolicyPath: policyPath,
                serviceRootPath: serviceRootPath);

            var userResult = await cleanupService.ExecuteAsync(new SystemCleanupOptions(
                RemoveService: false,
                RemoveContextMenu: true,
                RemoveIfeoEntries: false,
                RemovePersistedPolicy: false,
                RemoveServiceFiles: false,
                RemoveSavedProfiles: true));

            Assert.True(userResult.Success);
            Assert.Empty(userResult.FailedStepKeys);
            Assert.Equal(
                [SystemCleanupService.StepContextMenu, SystemCleanupService.StepSavedProfiles],
                userResult.CompletedStepKeys);
            Assert.False(contextMenu.IsInstalled());
            Assert.False(File.Exists(profilesPath));
            Assert.True(File.Exists(policyPath));
            Assert.True(File.Exists(serviceBinary));

            var artifactResult = await cleanupService.ExecuteAsync(new SystemCleanupOptions(
                RemoveService: false,
                RemoveContextMenu: false,
                RemoveIfeoEntries: false,
                RemovePersistedPolicy: true,
                RemoveServiceFiles: true,
                RemoveSavedProfiles: false));

            Assert.True(artifactResult.Success);
            Assert.Empty(artifactResult.FailedStepKeys);
            Assert.Equal(
                [SystemCleanupService.StepPersistedPolicy, SystemCleanupService.StepServiceFiles],
                artifactResult.CompletedStepKeys);
            Assert.False(File.Exists(policyPath));
            Assert.False(File.Exists(serviceBinary));
            Assert.False(Directory.Exists(serviceRootPath));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(testSubKey, throwOnMissingSubKey: false);
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void JsonLocalizationServiceLoadsEmbeddedCatalogsWhenDirectoryNotSpecified()
    {
        var service = new JsonLocalizationService(localesDirectory: null, preferredLanguage: "en");
        Assert.Equal("en", service.CurrentLanguage);
        Assert.Equal(5, service.AvailableLanguages.Count);
        Assert.Equal("VersionSpoof", service.GetString("App_Title"));
        Assert.True(service.SetLanguage("tr"));
        Assert.False(string.IsNullOrWhiteSpace(service.GetString("Section_SystemCleanup")));
    }
}
