using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using Xunit;

namespace VersionSpoof.Tests.Core;

public sealed class WindowsCompatLayerMapperTests
{
    [Theory]
    [InlineData(6u, 3u, 0u, "WIN8RTM")]
    [InlineData(6u, 2u, 0u, "WIN8RTM")]
    [InlineData(6u, 1u, 1u, "WIN7RTM")]
    [InlineData(6u, 0u, 2u, "VISTASP2")]
    [InlineData(6u, 0u, 1u, "VISTASP1")]
    [InlineData(6u, 0u, 0u, "VISTARTM")]
    [InlineData(5u, 1u, 3u, "WINXPSP3")]
    [InlineData(5u, 1u, 2u, "WINXPSP2")]
    [InlineData(5u, 0u, 0u, "WIN2000")]
    public void TryResolveLayerTokenMapsSupportedVersions(uint major, uint minor, uint servicePack, string expected)
    {
        var profile = new SpoofProfile
        {
            Major = major,
            Minor = minor,
            ServicePack = servicePack
        };

        var resolved = WindowsCompatLayerMapper.TryResolveLayerToken(profile, out var token);

        Assert.True(resolved);
        Assert.Equal(expected, token);
    }

    [Theory]
    [InlineData(10u, 0u, 19045u)]
    [InlineData(10u, 0u, 26200u)]
    public void TryResolveLayerTokenReturnsFalseForWindows10And11(uint major, uint minor, uint build)
    {
        var profile = new SpoofProfile
        {
            Major = major,
            Minor = minor,
            Build = build
        };

        var resolved = WindowsCompatLayerMapper.TryResolveLayerToken(profile, out var token);

        Assert.False(resolved);
        Assert.Null(token);
    }

    [Fact]
    public void BuildLayerValuePreservesFlagsAndReplacesOldOsToken()
    {
        Assert.Equal("~ WIN7RTM", WindowsCompatLayerMapper.BuildLayerValue(null, "WIN7RTM"));
        Assert.Equal("~ HIGHDPIAWARE WIN8RTM", WindowsCompatLayerMapper.BuildLayerValue("~ WIN7RTM HIGHDPIAWARE", " WIN8RTM "));
        Assert.Equal("~ HIGHDPIAWARE RUNASADMIN WINXPSP3", WindowsCompatLayerMapper.BuildLayerValue("~ win2000 HIGHDPIAWARE RUNASADMIN", "WINXPSP3"));
    }

    [Fact]
    public void RemoveOsLayerTokensKeepsOtherFlagsOrReturnsNull()
    {
        Assert.Equal("~ HIGHDPIAWARE", WindowsCompatLayerMapper.RemoveOsLayerTokens("~ WIN7RTM HIGHDPIAWARE"));
        Assert.Null(WindowsCompatLayerMapper.RemoveOsLayerTokens("~ WIN7RTM"));
        Assert.Null(WindowsCompatLayerMapper.RemoveOsLayerTokens("~"));
        Assert.Null(WindowsCompatLayerMapper.RemoveOsLayerTokens("   "));
        Assert.Null(WindowsCompatLayerMapper.RemoveOsLayerTokens(null));
    }
}
