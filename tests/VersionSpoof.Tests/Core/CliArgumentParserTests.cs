using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using Xunit;

namespace VersionSpoof.Tests.Core;

public sealed class CliArgumentParserTests
{
    private readonly CliArgumentParser _parser = new();
    private readonly BuiltInPresetCatalog _catalog = new();

    [Fact]
    public void ParseEmptyArgsHasNoCliIntent()
    {
        var options = _parser.Parse([]);

        Assert.False(options.HasCliIntent);
        Assert.False(options.HasErrors);
    }

    [Fact]
    public void ParseAllOptionsAndTargetAfterSeparator()
    {
        var options = _parser.Parse([
            "--preset", "win10_22h2",
            "--profile", "MyProfile",
            "--lang", "tr",
            "--major", "10",
            "--minor", "0",
            "--build", "19045",
            "--revision", "5100",
            "--sp", "1",
            "--device-family", "4",
            "--display-version", "22H2",
            "--release-id", "2009",
            "--product-name", "Windows 10 Pro",
            "--edition-id", "Professional",
            "--extra-files", "winver.exe,dxdiag.exe",
            "--workdir", @"C:\Work",
            "--no-peb",
            "--no-files",
            "--no-registry",
            "--no-branding",
            "--no-children",
            "--wait",
            "--",
            @"C:\Apps\demo.exe",
            "--arg",
            "hello world"
        ]);

        Assert.False(options.HasErrors);
        Assert.True(options.HasCliIntent);
        Assert.Equal("win10_22h2", options.PresetId);
        Assert.Equal("MyProfile", options.ProfileName);
        Assert.Equal("tr", options.Language);
        Assert.Equal(19045u, options.Build);
        Assert.Equal(5100u, options.Revision);
        Assert.Equal(1u, options.ServicePack);
        Assert.Equal(4u, options.DeviceFamily);
        Assert.Equal(@"C:\Apps\demo.exe", options.TargetPath);
        Assert.Equal("--arg \"hello world\"", options.Arguments);
        Assert.True(options.NoPeb);
        Assert.True(options.NoFiles);
        Assert.True(options.NoRegistry);
        Assert.True(options.NoBranding);
        Assert.True(options.NoChildren);
        Assert.True(options.WaitForExit);
    }

    [Theory]
    [InlineData(new[] { "--preset" }, "Cli_Error_MissingValue", "--preset")]
    [InlineData(new[] { "--major", "abc" }, "Cli_Error_InvalidUInt", "--major")]
    [InlineData(new[] { "--unknown-flag" }, "Cli_Error_UnknownOption", "--unknown-flag")]
    public void ParseReturnsLocalizedErrorKeyOnInvalidInput(string[] args, string expectedKey, string expectedToken)
    {
        var options = _parser.Parse(args);

        Assert.True(options.HasErrors);
        Assert.Equal(expectedKey, options.ErrorKey);
        Assert.Equal(expectedToken, options.ErrorToken);
    }

    [Fact]
    public void BuildProfileAppliesDefaultWin1125H2AndOverrides()
    {
        var options = _parser.Parse(["--build", "26300", "--no-branding", "--wait", "--", @"C:\app.exe"]);
        var profile = _parser.BuildProfile(options, _catalog);

        Assert.Equal("win11_25h2", profile.PresetId);
        Assert.Equal(10u, profile.Major);
        Assert.Equal(26300u, profile.Build);
        Assert.False(profile.Flags.HasFlag(SpoofLayerFlags.SpoofBranding));
        Assert.True(profile.Flags.HasFlag(SpoofLayerFlags.SpoofPeb));
        Assert.True(profile.WaitForExit);
        Assert.Equal(@"C:\app.exe", profile.TargetPath);
    }

    [Fact]
    public void ApplyOverridesKeepsSavedProfileFieldsWhenNotOverridden()
    {
        var saved = new SpoofProfile
        {
            Name = "LegacyApp",
            PresetId = "win7_sp1",
            Major = 6,
            Minor = 1,
            Build = 7601,
            Revision = 24545,
            TargetPath = @"C:\legacy.exe",
            Flags = SpoofLayerFlags.All
        };

        var options = _parser.Parse(["--revision", "99999", "--no-children"]);
        var merged = CliArgumentParser.ApplyOverrides(saved, options, _catalog, applyDefaultPreset: false);

        Assert.Equal(6u, merged.Major);
        Assert.Equal(7601u, merged.Build);
        Assert.Equal(99999u, merged.Revision);
        Assert.Equal(@"C:\legacy.exe", merged.TargetPath);
        Assert.False(merged.Flags.HasFlag(SpoofLayerFlags.PropagateToChildren));
    }
}
