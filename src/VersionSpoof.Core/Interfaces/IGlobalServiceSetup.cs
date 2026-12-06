namespace VersionSpoof.Core.Interfaces;

public interface IGlobalServiceSetup
{
    Task EnsureRunningAsync(CancellationToken cancellationToken = default);
}
