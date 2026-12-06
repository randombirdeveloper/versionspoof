using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface IGlobalSpoofController
{
    Task<GlobalSpoofResponse> ExecuteAsync(GlobalSpoofRequest request, CancellationToken cancellationToken = default);
}
