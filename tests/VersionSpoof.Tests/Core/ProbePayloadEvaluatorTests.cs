using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.Core;

public sealed class ProbePayloadEvaluatorTests
{
    private readonly ProbePayloadEvaluator _evaluator = new(TestPaths.CreateLocalization("en"));

    [Fact]
    public void EvaluatePassesAllChecksWhenPayloadMatchesProfile()
    {
        var profile = new SpoofProfile
        {
            Major = 10,
            Minor = 0,
            Build = 26200,
            Revision = 2894,
            DisplayVersion = "25H2",
            ProductName = "Windows 11 Pro",
            DeviceFamily = 3,
            Flags = SpoofLayerFlags.All
        };

        var payload = new ProbePayload
        {
            OsMajor = 10,
            OsMinor = 0,
            OsBuild = 26200,
            OsRevision = 2894,
            NtosFileVersion = "10.0.26200.2894 (WinBuild.160101.0800)",
            NtosMajor = 10,
            NtosMinor = 0,
            NtosBuild = 26200,
            NtosPrivate = 2894,
            RegCurrentBuild = "26200",
            RegUbr = "2894",
            RegDisplayVersion = "25H2",
            RegProductName = "Windows 11 Pro",
            RegReleaseId = "2009",
            RegEditionId = "Professional",
            DeviceFamily = 3
        };

        var checks = _evaluator.Evaluate(profile, payload);

        Assert.Equal(10, checks.Count);
        Assert.All(checks, c =>
        {
            Assert.True(c.Passed);
            Assert.False(c.Skipped);
        });
    }

    [Fact]
    public void EvaluateMarksDisabledLayersAsSkipped()
    {
        var profile = new SpoofProfile
        {
            Major = 10,
            Minor = 0,
            Build = 26200,
            Revision = 2894,
            DisplayVersion = "25H2",
            ProductName = "Windows 11 Pro",
            DeviceFamily = 3,
            Flags = SpoofLayerFlags.SpoofPeb
        };

        var payload = new ProbePayload
        {
            OsMajor = 10,
            OsMinor = 0,
            OsBuild = 26200,
            DeviceFamily = -1
        };

        var checks = _evaluator.Evaluate(profile, payload);

        Assert.Single(checks, c => !c.Skipped && c.Passed);
        Assert.Equal(9, checks.Count(c => c.Skipped));
        Assert.Contains(checks, c => c.ActualValue == "N/A");
    }

    [Fact]
    public void EvaluateDetectsMismatchedValues()
    {
        var profile = new SpoofProfile
        {
            Major = 10,
            Minor = 0,
            Build = 26200,
            Revision = 2894,
            DisplayVersion = "25H2",
            ProductName = "Windows 11 Pro",
            DeviceFamily = 3,
            Flags = SpoofLayerFlags.All
        };

        var payload = new ProbePayload
        {
            OsMajor = 10,
            OsMinor = 0,
            OsBuild = 19045,
            NtosMajor = 10,
            NtosMinor = 0,
            NtosBuild = 19045,
            NtosPrivate = 5011,
            RegCurrentBuild = "19045",
            RegUbr = "5011",
            RegDisplayVersion = "22H2",
            RegProductName = "Windows 10 Pro",
            DeviceFamily = 3
        };

        var checks = _evaluator.Evaluate(profile, payload);

        Assert.Equal(6, checks.Count(c => !c.Passed && !c.Skipped && !c.Unavailable));
        Assert.Equal(2, checks.Count(c => !c.Skipped && c.Unavailable));
        Assert.Equal(1, checks.Count(c => c.Passed && !c.Skipped));
    }

    [Theory]
    [InlineData("10.0.26200.2894 (WinBuild.160101.0800)", true)]
    [InlineData("10.0.26200.28940 (WinBuild.160101.0800)", false)]
    public void FileVersionRequiresAnExactFourPartMatch(string value, bool matches)
    {
        var profile = new SpoofProfile { Flags = SpoofLayerFlags.SpoofSystemFiles };
        var checks = _evaluator.Evaluate(profile, new ProbePayload { NtosFileVersion = value });

        var fileCheck = Assert.Single(checks, check => !check.Skipped);
        Assert.Equal(matches, fileCheck.Passed);
        Assert.False(fileCheck.Unavailable);
    }

    [Theory]
    [InlineData("2009", true)]
    [InlineData("1909", false)]
    public void BaselineMustMatchAnAvailablePassingCheckToCountAsAlreadyMatched(string baseline, bool matches)
    {
        var check = new ProbeCheckItem("ReleaseId", "2009", "2009", true) { BaselineValue = baseline };

        Assert.Equal(matches, check.WasAlreadyMatching);
        Assert.False((check with { Unavailable = true }).WasAlreadyMatching);
    }

    [Fact]
    public void EvaluateIncludesOptionalWmiAndChildCmdChecksWhenPresent()
    {
        var localization = TestPaths.CreateLocalization("en");
        var evaluator = new ProbePayloadEvaluator(localization);
        var wmiVersionName = localization.GetString("Verify_Layer_WmiVersion");
        var wmiCaptionName = localization.GetString("Verify_Layer_WmiCaption");
        var childCmdVerName = localization.GetString("Verify_Layer_ChildCmdVer");

        var profile = new SpoofProfile
        {
            Major = 10,
            Minor = 0,
            Build = 26200,
            Revision = 2894,
            DisplayVersion = "25H2",
            ProductName = "Windows 11 Pro",
            DeviceFamily = 3,
            Flags = SpoofLayerFlags.All
        };

        var matchingPayload = new ProbePayload
        {
            OsMajor = 10,
            OsMinor = 0,
            OsBuild = 26200,
            OsRevision = 2894,
            WmiVersion = "10.0.26200",
            WmiCaption = "Microsoft Windows 11 Pro",
            ChildCmdVer = "Microsoft Windows [Version 10.0.26200.2894]"
        };

        var matchingChecks = evaluator.Evaluate(profile, matchingPayload);
        var wmiVersionPass = Assert.Single(matchingChecks, c => c.LayerName == wmiVersionName);
        var wmiCaptionPass = Assert.Single(matchingChecks, c => c.LayerName == wmiCaptionName);
        var childCmdPass = Assert.Single(matchingChecks, c => c.LayerName == childCmdVerName);

        Assert.True(wmiVersionPass.Passed);
        Assert.False(wmiVersionPass.Skipped);
        Assert.Equal("10.0.26200", wmiVersionPass.ExpectedValue);

        Assert.True(wmiCaptionPass.Passed);
        Assert.False(wmiCaptionPass.Skipped);
        Assert.Equal("Microsoft Windows 11 Pro", wmiCaptionPass.ExpectedValue);

        Assert.True(childCmdPass.Passed);
        Assert.False(childCmdPass.Skipped);

        var prefixedProfile = profile.Clone();
        prefixedProfile.ProductName = "Microsoft Windows 11 Pro";
        var prefixedChecks = evaluator.Evaluate(prefixedProfile, matchingPayload);
        var prefixedCaption = Assert.Single(prefixedChecks, c => c.LayerName == wmiCaptionName);
        Assert.True(prefixedCaption.Passed);
        Assert.Equal("Microsoft Windows 11 Pro", prefixedCaption.ExpectedValue);

        var mismatchedPayload = new ProbePayload
        {
            OsMajor = 10,
            OsMinor = 0,
            OsBuild = 26200,
            WmiVersion = "10.0.19045",
            WmiCaption = "Microsoft Windows 10 Pro",
            ChildCmdVer = "Microsoft Windows [Version 10.0.19045.5011]"
        };

        var mismatchedChecks = evaluator.Evaluate(profile, mismatchedPayload);
        var wmiVersionFail = Assert.Single(mismatchedChecks, c => c.LayerName == wmiVersionName);
        var wmiCaptionFail = Assert.Single(mismatchedChecks, c => c.LayerName == wmiCaptionName);
        var childCmdFail = Assert.Single(mismatchedChecks, c => c.LayerName == childCmdVerName);

        Assert.False(wmiVersionFail.Passed);
        Assert.False(wmiVersionFail.Skipped);
        Assert.False(wmiVersionFail.Unavailable);

        Assert.False(wmiCaptionFail.Passed);
        Assert.False(wmiCaptionFail.Skipped);
        Assert.False(wmiCaptionFail.Unavailable);

        Assert.False(childCmdFail.Passed);
        Assert.False(childCmdFail.Skipped);
        Assert.False(childCmdFail.Unavailable);
    }

    [Fact]
    public void DeviceFamilyAboveIntMaxDoesNotMatchNegativePayloadValue()
    {
        var localization = TestPaths.CreateLocalization("en");
        var evaluator = new ProbePayloadEvaluator(localization);
        var deviceFamilyName = localization.GetString("Verify_Layer_DeviceFamily");
        var profile = new SpoofProfile
        {
            DeviceFamily = (uint)int.MaxValue + 1u,
            Flags = SpoofLayerFlags.SpoofBranding
        };
        var payload = new ProbePayload
        {
            DeviceFamily = int.MinValue
        };

        var checks = evaluator.Evaluate(profile, payload);
        var check = Assert.Single(checks, c => c.LayerName == deviceFamilyName);

        Assert.False(check.Passed);
        Assert.False(check.Skipped);
        Assert.True(check.Unavailable);
    }
}
