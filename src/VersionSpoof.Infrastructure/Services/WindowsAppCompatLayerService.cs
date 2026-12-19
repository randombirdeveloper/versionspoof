using Microsoft.Win32;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Services;

namespace VersionSpoof.Infrastructure.Services;

public sealed class WindowsAppCompatLayerService(string? registrySubKey = null) : IAppCompatLayerService
{
    private const string DefaultSubKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    private readonly string _registrySubKey = string.IsNullOrWhiteSpace(registrySubKey)
        ? DefaultSubKey
        : registrySubKey.Trim().TrimStart('\\');

    public string? GetLayer(string executablePath)
    {
        var normalized = NormalizeExecutablePath(executablePath);
        using var key = Registry.CurrentUser.OpenSubKey(_registrySubKey, writable: false);
        return key?.GetValue(normalized) as string;
    }

    public void SetLayer(string executablePath, string layerToken)
    {
        var normalized = NormalizeExecutablePath(executablePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(layerToken);

        using var key = Registry.CurrentUser.CreateSubKey(_registrySubKey, writable: true)
            ?? throw new IOException(_registrySubKey);
        var existing = key.GetValue(normalized) as string;
        var updated = WindowsCompatLayerMapper.BuildLayerValue(existing, layerToken);
        key.SetValue(normalized, updated, RegistryValueKind.String);
    }

    public void ClearLayer(string executablePath)
    {
        var normalized = NormalizeExecutablePath(executablePath);
        using var key = Registry.CurrentUser.OpenSubKey(_registrySubKey, writable: true);
        if (key is null)
        {
            return;
        }

        var existing = key.GetValue(normalized) as string;
        var updated = WindowsCompatLayerMapper.RemoveOsLayerTokens(existing);
        if (updated is null)
        {
            key.DeleteValue(normalized, throwOnMissingValue: false);
        }
        else
        {
            key.SetValue(normalized, updated, RegistryValueKind.String);
        }
    }

    private static string NormalizeExecutablePath(string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        var trimmed = executablePath.Trim();
        if (!Path.IsPathFullyQualified(trimmed))
        {
            throw new ArgumentException("Executable path must be fully qualified.", nameof(executablePath));
        }

        if (!string.Equals(Path.GetExtension(trimmed), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Executable path must point to a .exe file.", nameof(executablePath));
        }

        return Path.GetFullPath(trimmed);
    }
}
