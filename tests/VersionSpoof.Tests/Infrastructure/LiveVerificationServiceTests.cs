using System.IO;
using System.Text.Json;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using VersionSpoof.Infrastructure.Services;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class LiveVerificationServiceTests
{
    [Fact]
    public async Task ProbeCombinesNormalAndProfileReadings()
    {
        var service = CreateService(new ProbePayload { OsMajor = 10, OsBuild = 26200 });
        var profile = new SpoofProfile { Flags = SpoofLayerFlags.SpoofPeb };

        var report = await service.RunLiveProbeAsync(profile);

        Assert.True(report.Success, report.ErrorMessage);
        Assert.Empty(report.BaselineError);
        var osCheck = Assert.Single(report.Checks, check => !check.Skipped);
        Assert.False(string.IsNullOrWhiteSpace(osCheck.BaselineValue));
        Assert.Equal("10.0.26200", osCheck.ActualValue);
        Assert.Equal(1, report.PassedCount);
    }

    [Theory]
    [InlineData(SpoofLayerFlags.None, 0)]
    [InlineData(SpoofLayerFlags.SpoofPeb, 1)]
    public async Task ProbeWithNoObservedChecksIsInconclusive(SpoofLayerFlags flags, int unavailable)
    {
        var service = CreateService(new ProbePayload());

        var report = await service.RunLiveProbeAsync(new SpoofProfile { Flags = flags });

        Assert.False(report.Success);
        Assert.True(report.IsInconclusive, report.ErrorMessage);
        Assert.Equal(0, report.PassedCount);
        Assert.Equal(0, report.FailedCount);
        Assert.Equal(unavailable, report.UnavailableCount);
    }

    private static LiveVerificationService CreateService(ProbePayload payload)
    {
        var localization = TestPaths.CreateLocalization();
        return new LiveVerificationService(new TestProbeLauncher(payload), localization, new ProbePayloadEvaluator(localization));
    }

    private sealed class TestProbeLauncher(ProbePayload payload) : ISpoofLauncher
    {
        public HostOsInfo GetHostOsVersion() => new(10, 0, 19045, 5011, true);
        public int DetectPeArchitecture(string exePath) => 64;

        public LaunchResult Launch(SpoofProfile profile)
        {
            var scriptPath = profile.Arguments.Split('"')[1];
            File.WriteAllText(Path.ChangeExtension(scriptPath, ".json"), JsonSerializer.Serialize(payload));
            return new LaunchResult { Success = true };
        }
    }
}
