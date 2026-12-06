using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface IVerificationService
{
    Task<ProbeReport> RunLiveProbeAsync(SpoofProfile profile, CancellationToken cancellationToken = default);
}
