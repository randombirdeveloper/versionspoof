using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using Xunit;

namespace VersionSpoof.Tests.Core;

public sealed class BuiltInPresetCatalogTests
{
    private readonly BuiltInPresetCatalog _catalog = new();

    [Fact]
    public void GetAllContainsExpected2026Presets()
    {
        var ids = _catalog.GetAll().Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains("custom", ids);
        Assert.Contains("win11_25h2", ids);
        Assert.Contains("win11_24h2", ids);
        Assert.Contains("winserver_2025", ids);
        Assert.Contains("win10_22h2", ids);
        Assert.Contains("win7_sp1", ids);
    }

    [Theory]
    [InlineData("WIN11_25H2", 26200u, "25H2")]
    [InlineData(" winserver_2025 ", 26100u, "24H2")]
    [InlineData("win7_sp1", 7601u, "")]
    [InlineData("win11_26h2", 26300u, "26H2")]
    [InlineData("win11_26h1", 28000u, "26H1")]
    [InlineData("win11_ltsc2024", 26100u, "24H2")]
    [InlineData("win11_21h2", 22000u, "21H2")]
    [InlineData("win10_21h2", 19044u, "21H2")]
    [InlineData("win10_21h1", 19043u, "21H1")]
    [InlineData("win10_20h2", 19042u, "20H2")]
    [InlineData("win10_2004", 19041u, "")]
    [InlineData("win10_1909", 18363u, "")]
    [InlineData("win10_ltsc2019", 17763u, "")]
    [InlineData("winserver_2022", 20348u, "21H2")]
    [InlineData("winserver_2019", 17763u, "")]
    [InlineData("winserver_2016", 14393u, "")]
    public void GetByIdResolvesCaseInsensitiveAndTrimmed(string id, uint expectedBuild, string expectedDisplayVersion)
    {
        var preset = _catalog.GetById(id);

        Assert.NotNull(preset);
        Assert.Equal(expectedBuild, preset.Build);
        Assert.Equal(expectedDisplayVersion, preset.DisplayVersion);
    }

    [Fact]
    public void GetByIdReturnsNullForUnknownOrBlank()
    {
        Assert.Null(_catalog.GetById(""));
        Assert.Null(_catalog.GetById("   "));
        Assert.Null(_catalog.GetById("nonexistent_os"));
    }

    [Fact]
    public void ApplyPresetCopiesFieldsForBuiltInPreset()
    {
        var profile = new SpoofProfile();
        var serverPreset = _catalog.GetById("winserver_2025");
        Assert.NotNull(serverPreset);

        _catalog.ApplyPreset(profile, serverPreset);

        Assert.Equal("winserver_2025", profile.PresetId);
        Assert.Equal(10u, profile.Major);
        Assert.Equal(26100u, profile.Build);
        Assert.Equal(4u, profile.DeviceFamily);
        Assert.Equal("Windows Server 2025 Standard", profile.ProductName);
        Assert.Equal("ServerStandard", profile.EditionId);
    }

    [Fact]
    public void ApplyPresetPreservesExistingValuesForCustomPreset()
    {
        var profile = new SpoofProfile
        {
            Major = 6,
            Minor = 1,
            Build = 7601,
            ProductName = "Custom Build"
        };
        var customPreset = _catalog.GetById("custom");
        Assert.NotNull(customPreset);

        _catalog.ApplyPreset(profile, customPreset);

        Assert.Equal("custom", profile.PresetId);
        Assert.Equal(6u, profile.Major);
        Assert.Equal(7601u, profile.Build);
        Assert.Equal("Custom Build", profile.ProductName);
    }
}
