using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Infrastructure.Services;

public sealed class InstallingGlobalSpoofController(IGlobalSpoofController client, IGlobalServiceSetup setup) : IGlobalSpoofController
{
    public async Task<GlobalSpoofResponse> ExecuteAsync(GlobalSpoofRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Operation == "enable")
        {
            await setup.EnsureRunningAsync(cancellationToken).ConfigureAwait(false);
        }
        return await client.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
