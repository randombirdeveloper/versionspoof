using VersionSpoof.App.Services;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;
using Xunit;

namespace VersionSpoof.Tests.App;

public sealed class ElevatedCleanupControllerTests
{
    [Fact]
    public async Task ExecuteAsyncReturnsSuccessWithoutCallingInnerWhenNoOptionsSelected()
    {
        var inner = new RecordingCleanupService();
        var controller = new ElevatedCleanupController(inner);
        var options = new SystemCleanupOptions(
            RemoveService: false,
            RemoveContextMenu: false,
            RemoveIfeoEntries: false,
            RemovePersistedPolicy: false,
            RemoveServiceFiles: false,
            RemoveSavedProfiles: false);

        var result = await controller.ExecuteAsync(options);

        Assert.True(result.Success);
        Assert.Empty(result.CompletedStepKeys);
        Assert.Empty(result.FailedStepKeys);
        Assert.Equal(0, inner.CallCount);
    }

    private sealed class RecordingCleanupService : ISystemCleanupService
    {
        public int CallCount { get; private set; }

        public Task<SystemCleanupResult> ExecuteAsync(SystemCleanupOptions options, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(new SystemCleanupResult(true, [], []));
        }
    }
}
