using Microsoft.Win32;
using VersionSpoof.Infrastructure.Services;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class WindowsAppCompatLayerServiceTests
{
    [Fact]
    public void GetSetAndClearLayerRoundTripsAndPreservesNonOsFlags()
    {
        var subKey = $@"Software\VersionSpoof_UnitTest_{Guid.NewGuid():N}";
        var service = new WindowsAppCompatLayerService(subKey);
        const string exePath = @"C:\Apps\Legacy\MyApp.exe";

        try
        {
            Assert.Null(service.GetLayer(exePath));

            service.SetLayer(exePath, "WIN7RTM");
            Assert.Equal("~ WIN7RTM", service.GetLayer(exePath));

            using (var key = Registry.CurrentUser.CreateSubKey(subKey, writable: true))
            {
                key.SetValue(exePath, "~ WIN7RTM HIGHDPIAWARE", RegistryValueKind.String);
            }

            service.SetLayer(exePath, "WIN8RTM");
            Assert.Equal("~ HIGHDPIAWARE WIN8RTM", service.GetLayer(exePath));

            service.ClearLayer(exePath);
            Assert.Equal("~ HIGHDPIAWARE", service.GetLayer(exePath));

            service.SetLayer(exePath, "WINXPSP3");
            Assert.Equal("~ HIGHDPIAWARE WINXPSP3", service.GetLayer(exePath));

            service.ClearLayer(exePath);
            Assert.Equal("~ HIGHDPIAWARE", service.GetLayer(exePath));

            using (var key = Registry.CurrentUser.CreateSubKey(subKey, writable: true))
            {
                key.SetValue(exePath, "~ WIN7RTM", RegistryValueKind.String);
            }

            service.ClearLayer(exePath);
            Assert.Null(service.GetLayer(exePath));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
        }
    }

    [Theory]
    [InlineData("relative.exe")]
    [InlineData(@"sub\app.exe")]
    [InlineData(@"C:\Apps\library.dll")]
    [InlineData(@"C:\Apps\readme.txt")]
    public void RejectsRelativeAndNonExecutablePaths(string invalidPath)
    {
        var subKey = $@"Software\VersionSpoof_UnitTest_{Guid.NewGuid():N}";
        var service = new WindowsAppCompatLayerService(subKey);

        try
        {
            Assert.Throws<ArgumentException>(() => service.GetLayer(invalidPath));
            Assert.Throws<ArgumentException>(() => service.SetLayer(invalidPath, "WIN7RTM"));
            Assert.Throws<ArgumentException>(() => service.ClearLayer(invalidPath));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
        }
    }
}
