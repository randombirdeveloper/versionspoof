using VersionSpoof.Core.Models;

namespace VersionSpoof.Core.Interfaces;

public interface IShellContextMenuService
{
    bool IsInstalled();
    void Install(string executablePath, ILocalizationService localization);
    void Uninstall();
}

public interface ISystemCleanupService
{
    Task<SystemCleanupResult> ExecuteAsync(SystemCleanupOptions options, CancellationToken cancellationToken = default);
}

public interface IGlobalStatusReader
{
    bool TryReadLiveEnabled(out bool enabled);
}
