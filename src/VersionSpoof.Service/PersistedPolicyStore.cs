using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Service;

public sealed class PersistedPolicyStore(
    string? policyFilePath = null,
    ILogger<PersistedPolicyStore>? logger = null)
{
    private const string ServiceName = "VersionSpoof";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly Lock _sync = new();
    private readonly string _policyFilePath = string.IsNullOrWhiteSpace(policyFilePath)
        ? DefaultPolicyFilePath
        : Path.GetFullPath(policyFilePath);

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        ServiceName);

    public static string DefaultPolicyFilePath => Path.Combine(DefaultDirectory, "global-policy.json");

    public string PolicyFilePath => _policyFilePath;

    internal bool IsDefaultLocation => string.Equals(
        Path.GetFullPath(_policyFilePath),
        Path.GetFullPath(DefaultPolicyFilePath),
        StringComparison.OrdinalIgnoreCase);

    public void Save(GlobalSpoofPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        lock (_sync)
        {
            var directory = Path.GetDirectoryName(_policyFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
                if (IsProgramDataDirectory(directory))
                {
                    TryHardenDirectory(directory);
                }
            }

            var json = JsonSerializer.Serialize(policy, SerializerOptions);
            var tempPath = $"{_policyFilePath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(tempPath, json, Utf8NoBom);
                if (IsProgramDataFile(_policyFilePath))
                {
                    TryHardenFile(tempPath);
                }

                File.Move(tempPath, _policyFilePath, overwrite: true);
            }
            catch
            {
                TryDeleteFileQuietly(tempPath);
                throw;
            }
        }
    }

    public GlobalSpoofPolicy? TryLoad()
    {
        lock (_sync)
        {
            if (!File.Exists(_policyFilePath))
            {
                return null;
            }

            try
            {
                var json = File.ReadAllText(_policyFilePath, Encoding.UTF8);
                return JsonSerializer.Deserialize<GlobalSpoofPolicy>(json, SerializerOptions);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or ArgumentException)
            {
                if (logger?.IsEnabled(LogLevel.Debug) == true)
                {
                    logger.LogDebug(exception, "Failed to load persisted policy from {Path}", _policyFilePath);
                }

                return null;
            }
        }
    }

    public void Delete()
    {
        lock (_sync)
        {
            if (!File.Exists(_policyFilePath))
            {
                return;
            }

            try
            {
                File.Delete(_policyFilePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (logger?.IsEnabled(LogLevel.Debug) == true)
                {
                    logger.LogDebug(exception, "Failed to delete persisted policy at {Path}", _policyFilePath);
                }
            }
        }
    }

    public static void TryConfigureServiceStartup(bool automatic)
    {
        try
        {
            if (!IsElevatedOrSystem())
            {
                return;
            }

            var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("config");
            startInfo.ArgumentList.Add(ServiceName);
            startInfo.ArgumentList.Add("start=");
            startInfo.ArgumentList.Add(automatic ? "auto" : "demand");

            using var process = Process.Start(startInfo);
            _ = process?.WaitForExit(5000);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
        }
    }

    private void TryHardenDirectory(string path)
    {
        if (!IsElevatedOrSystem())
        {
            return;
        }

        try
        {
            var directory = new DirectoryInfo(path);
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return;
            }

            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
            {
                security.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(sid, null),
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow));
            }

            directory.SetAccessControl(security);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PrivilegeNotHeldException)
        {
            if (logger?.IsEnabled(LogLevel.Debug) == true)
            {
                logger.LogDebug(exception, "Failed to apply hardened ACL to directory {Path}", path);
            }
        }
    }

    private void TryHardenFile(string path)
    {
        if (!IsElevatedOrSystem())
        {
            return;
        }

        try
        {
            var file = new FileInfo(path);
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return;
            }

            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
            {
                security.AddAccessRule(new FileSystemAccessRule(
                    new SecurityIdentifier(sid, null),
                    FileSystemRights.FullControl,
                    AccessControlType.Allow));
            }

            file.SetAccessControl(security);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PrivilegeNotHeldException)
        {
            if (logger?.IsEnabled(LogLevel.Debug) == true)
            {
                logger.LogDebug(exception, "Failed to apply hardened ACL to file {Path}", path);
            }
        }
    }

    private static bool IsProgramDataDirectory(string directory)
    {
        var normalizedDir = NormalizePath(directory);
        var normalizedDefault = NormalizePath(DefaultDirectory);
        return string.Equals(normalizedDir, normalizedDefault, StringComparison.OrdinalIgnoreCase) ||
            normalizedDir.StartsWith(normalizedDefault + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsProgramDataFile(string filePath)
    {
        var directory = Path.GetDirectoryName(filePath);
        return !string.IsNullOrWhiteSpace(directory) && IsProgramDataDirectory(directory);
    }

    private static bool IsElevatedOrSystem()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.IsSystem || new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception exception) when (exception is Win32Exception or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static string NormalizePath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static void TryDeleteFileQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
