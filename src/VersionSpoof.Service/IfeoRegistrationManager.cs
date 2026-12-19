using System.Buffers;
using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace VersionSpoof.Service;

public sealed class IfeoRegistrationManager(ILogger<IfeoRegistrationManager>? logger = null) : IDisposable
{
    private const string IfeoRootPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";
    private const string DebuggerValueName = "Debugger";
    private const string IfeoLaunchFlag = "--ifeo-launch";
    private const string HelperExecutableName = "VersionSpoofHelper64.exe";
    private const int MaxTargetNameLength = 128;

    private static readonly SearchValues<char> ForbiddenChars = SearchValues.Create("\\/:*?\"<>|\0");

    private static readonly HashSet<string> DeniedTargets = new(StringComparer.OrdinalIgnoreCase)
    {
        "csrss.exe",
        "lsass.exe",
        "smss.exe",
        "wininit.exe",
        "winlogon.exe",
        "services.exe",
        "svchost.exe",
        "explorer.exe",
        "dwm.exe",
        "conhost.exe",
        "taskhostw.exe",
        "sihost.exe",
        "fontdrvhost.exe",
        "audiodg.exe",
        "spoolsv.exe",
        "runtimebroker.exe",
        "searchindexer.exe",
        "dllhost.exe",
        "cmd.exe",
        "powershell.exe",
        "pwsh.exe",
        "versionspoof.exe",
        "versionspoof.service.exe",
        "versionspoofhelper64.exe",
        "versionspoofhelper32.exe"
    };

    private readonly Lock _sync = new();
    private readonly HashSet<string> _registered = new(StringComparer.OrdinalIgnoreCase);

    public int RegisteredCount
    {
        get
        {
            lock (_sync)
            {
                return _registered.Count;
            }
        }
    }

    public static bool IsValidTargetName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        if (name.Length > MaxTargetNameLength || name.Length <= 4 || name.Length != name.Trim().Length)
        {
            return false;
        }

        if (name.AsSpan().IndexOfAny(ForbiddenChars) >= 0)
        {
            return false;
        }

        if (name.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !DeniedTargets.Contains(name);
    }

    public void SyncTargets(IReadOnlyList<string> targetExeNames, string helper64Path)
    {
        lock (_sync)
        {
            var desired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in targetExeNames)
            {
                if (IsValidTargetName(name))
                {
                    desired.Add(name);
                }
            }

            var existingTargets = new HashSet<string>(_registered, StringComparer.OrdinalIgnoreCase);
            existingTargets.UnionWith(EnumerateOwnedTargetsLocked());
            foreach (var existing in existingTargets)
            {
                if (!desired.Contains(existing))
                {
                    RemoveTargetLocked(existing);
                    _registered.Remove(existing);
                }
            }

            if (desired.Count == 0 || string.IsNullOrWhiteSpace(helper64Path))
            {
                return;
            }

            var debuggerCommand = $"\"{helper64Path}\" {IfeoLaunchFlag}";
            foreach (var target in desired)
            {
                try
                {
                    using var subKey = Registry.LocalMachine.CreateSubKey($@"{IfeoRootPath}\{target}", writable: true);
                    if (subKey is null)
                    {
                        continue;
                    }

                    var currentValue = subKey.GetValue(DebuggerValueName) as string;
                    if (!string.IsNullOrWhiteSpace(currentValue) && !IsOwnedDebuggerValue(currentValue))
                    {
                        if (logger?.IsEnabled(LogLevel.Debug) == true)
                        {
                            logger.LogDebug("Skipping IFEO registration for {Target} because a third-party Debugger value exists", target);
                        }

                        continue;
                    }

                    subKey.SetValue(DebuggerValueName, debuggerCommand, RegistryValueKind.String);
                    _registered.Add(target);
                }
                catch (Exception exception) when (exception is UnauthorizedAccessException or SecurityException or IOException)
                {
                    if (logger?.IsEnabled(LogLevel.Debug) == true)
                    {
                        logger.LogDebug(exception, "Failed to register IFEO target {Target}", target);
                    }
                }
            }
        }
    }

    public void ClearAll()
    {
        lock (_sync)
        {
            var targets = new HashSet<string>(_registered, StringComparer.OrdinalIgnoreCase);
            targets.UnionWith(EnumerateOwnedTargetsLocked());
            foreach (var target in targets)
            {
                RemoveTargetLocked(target);
            }

            _registered.Clear();
        }
    }

    public void Dispose()
    {
        ClearAll();
    }

    private void RemoveTargetLocked(string target)
    {
        try
        {
            var canDeleteSubKey = false;
            using (var subKey = Registry.LocalMachine.OpenSubKey($@"{IfeoRootPath}\{target}", writable: true))
            {
                if (subKey is null)
                {
                    return;
                }

                var currentValue = subKey.GetValue(DebuggerValueName) as string;
                if (!IsOwnedDebuggerValue(currentValue))
                {
                    return;
                }

                subKey.DeleteValue(DebuggerValueName, throwOnMissingValue: false);
                canDeleteSubKey = subKey.ValueCount == 0 && subKey.SubKeyCount == 0;
            }

            if (canDeleteSubKey)
            {
                using var root = Registry.LocalMachine.OpenSubKey(IfeoRootPath, writable: true);
                root?.DeleteSubKey(target, throwOnMissingSubKey: false);
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or SecurityException or IOException)
        {
            if (logger?.IsEnabled(LogLevel.Debug) == true)
            {
                logger.LogDebug(exception, "Failed to remove IFEO target {Target}", target);
            }
        }
    }

    private List<string> EnumerateOwnedTargetsLocked()
    {
        var owned = new List<string>();
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(IfeoRootPath, writable: false);
            if (root is null)
            {
                return owned;
            }

            foreach (var subKeyName in root.GetSubKeyNames())
            {
                try
                {
                    using var subKey = root.OpenSubKey(subKeyName, writable: false);
                    var currentValue = subKey?.GetValue(DebuggerValueName) as string;
                    if (IsOwnedDebuggerValue(currentValue))
                    {
                        owned.Add(subKeyName);
                    }
                }
                catch (Exception exception) when (exception is UnauthorizedAccessException or SecurityException or IOException)
                {
                    if (logger?.IsEnabled(LogLevel.Debug) == true)
                    {
                        logger.LogDebug(exception, "Failed to inspect IFEO subkey {Target}", subKeyName);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or SecurityException or IOException)
        {
            if (logger?.IsEnabled(LogLevel.Debug) == true)
            {
                logger.LogDebug(exception, "Failed to enumerate IFEO root key");
            }
        }

        return owned;
    }

    private static bool IsOwnedDebuggerValue(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Contains(HelperExecutableName, StringComparison.OrdinalIgnoreCase) &&
        value.Contains(IfeoLaunchFlag, StringComparison.OrdinalIgnoreCase);
}
