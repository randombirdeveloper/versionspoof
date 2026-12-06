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
            NtosFileVersion = "10.0.26200.2894 (WinBuild.160101.0800)",
            NtosMajor = 10,
            NtosMinor = 0,
            NtosBuild = 26200,
            NtosPrivate = 2894,
            RegCurrentBuild = "26200",
            RegUbr = "2894",
            RegDisplayVersion = "25H2",
            RegProductName = "Windows 11 Pro",
            DeviceFamily = 3
        };

        var checks = _evaluator.Evaluate(profile, payload);

        Assert.Equal(7, checks.Count);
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
        Assert.Equal(6, checks.Count(c => c.Skipped));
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

        Assert.Equal(6, checks.Count(c => !c.Passed && !c.Skipped));
        Assert.Equal(1, checks.Count(c => c.Passed && !c.Skipped));
    }
}
