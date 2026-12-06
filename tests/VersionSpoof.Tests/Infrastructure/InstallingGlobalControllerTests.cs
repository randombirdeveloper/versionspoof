using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;
using VersionSpoof.Infrastructure.Services;
using Xunit;

namespace VersionSpoof.Tests.Infrastructure;

public sealed class InstallingGlobalControllerTests
{
    [Fact]
    public async Task EnablePreparesServiceBeforeSendingPolicy()
    {
        var calls = new List<string>();
        var client = new RecordingClient(calls);
        var controller = new InstallingGlobalSpoofController(client, new RecordingSetup(calls));
        var request = new GlobalSpoofRequest("enable", new(new SpoofProfile(), 1, false, []));
        var result = await controller.ExecuteAsync(request);
        Assert.Equal(["setup", "enable"], calls);
        Assert.Same(request, client.LastRequest);
        Assert.True(result.Status.Enabled);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("disable")]
    public async Task ReadAndDisableDoNotInstallMissingService(string operation)
    {
        var calls = new List<string>();
        var controller = new InstallingGlobalSpoofController(new RecordingClient(calls), new RecordingSetup(calls));
        await controller.ExecuteAsync(new(operation));
        Assert.Equal([operation], calls);
    }

    [Fact]
    public async Task InstallationFailureDoesNotSendEnableRequest()
    {
        var calls = new List<string>();
        var controller = new InstallingGlobalSpoofController(new RecordingClient(calls), new RecordingSetup(calls, true));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.ExecuteAsync(new("enable")));
        Assert.Equal(["setup"], calls);
    }

    [Fact]
    public async Task CancellationIsForwardedToSetup()
    {
        var calls = new List<string>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var controller = new InstallingGlobalSpoofController(new RecordingClient(calls), new RecordingSetup(calls));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => controller.ExecuteAsync(new("enable"), cancellation.Token));
        Assert.Empty(calls);
    }

    private sealed class RecordingSetup(List<string> calls, bool fail = false) : IGlobalServiceSetup
    {
        public Task EnsureRunningAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            calls.Add("setup");
            if (fail)
            {
                throw new UnauthorizedAccessException();
            }
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingClient(List<string> calls) : IGlobalSpoofController
    {
        public GlobalSpoofRequest? LastRequest { get; private set; }

        public Task<GlobalSpoofResponse> ExecuteAsync(GlobalSpoofRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            calls.Add(request.Operation);
            return Task.FromResult(new GlobalSpoofResponse(new(request.Operation == "enable", [])));
        }
    }
}
