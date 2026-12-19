using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using VersionSpoof.Core.Models;
using VersionSpoof.Infrastructure.Interop;

namespace VersionSpoof.Service;

public sealed unsafe partial class SharedPolicyPublisher(
    string? mappingName = null,
    ILogger<SharedPolicyPublisher>? logger = null) : IDisposable
{
    private const uint PageReadWrite = 0x04u;
    private const uint FileMapAllAccess = 0x000F001Fu;
    private const uint SddlRevision1 = 1u;
    private const uint DefaultLeaseMilliseconds = 30000u;
    private const string GlobalMappingSddl = "D:P(A;;0x000F001F;;;SY)(A;;0x000F001F;;;BA)(A;;0x00020005;;;AU)(A;;0x00020005;;;WD)(A;;0x00020005;;;AC)";

    internal static readonly string[] DefaultLauncherNames =
    [
        "explorer.exe",
        "WindowsTerminal.exe",
        "conhost.exe",
        "OpenConsole.exe"
    ];

    internal static readonly string[] ShellLauncherNames =
    [
        "cmd.exe",
        "powershell.exe",
        "pwsh.exe"
    ];

    internal static readonly string[] AllowedWindowsTools =
    [
        "cmd.exe",
        "powershell.exe",
        "pwsh.exe",
        "systeminfo.exe",
        "winver.exe",
        "wmic.exe",
        "reg.exe",
        "msinfo32.exe",
        "dxdiag.exe",
        "cscript.exe",
        "wscript.exe",
        "msiexec.exe"
    ];

    private readonly Lock _sync = new();
    private readonly string _mappingName = string.IsNullOrWhiteSpace(mappingName)
        ? GlobalProtocolConstants.PolicyMappingName
        : mappingName;
    private nint _mappingHandle;
    private NativeGlobalSharedPolicy* _view;
    private bool _enabled;
    private bool _disposed;

    public bool IsActive
    {
        get
        {
            lock (_sync)
            {
                return !_disposed && _view is not null && _enabled;
            }
        }
    }

    public void Publish(GlobalSpoofPolicy policy, string binDirectory)
    {
        lock (_sync)
        {
            if (_disposed || !EnsureMappedLocked())
            {
                return;
            }

            var flags = (uint)((policy.Profile.Flags & ~SpoofLayerFlags.MonitorChildrenOnly) | SpoofLayerFlags.PropagateToChildren);
            var hook64 = Path.Combine(binDirectory, "VersionSpoofHook64.dll");
            var hook32 = Path.Combine(binDirectory, "VersionSpoofHook32.dll");
            var helper64 = Path.Combine(binDirectory, "VersionSpoofHelper64.exe");
            var helper32 = Path.Combine(binDirectory, "VersionSpoofHelper32.exe");
            var nativeConfig = NativeSpoofConfig.FromProfile(policy.Profile, flags, hook64, hook32, helper64, helper32);

            Interlocked.Increment(ref _view->Sequence);
            Thread.MemoryBarrier();

            _view->Magic = GlobalProtocolConstants.PolicyMagic;
            _view->Version = GlobalProtocolConstants.PolicyVersion;
            _view->Size = (uint)sizeof(NativeGlobalSharedPolicy);
            _view->Enabled = 1u;
            _view->HeartbeatTickMs = (ulong)Environment.TickCount64;
            _view->LeaseMilliseconds = DefaultLeaseMilliseconds;
            _view->TargetSessionId = policy.SessionId ?? -1;
            _view->FlagsMask = flags | (policy.OnlyMatchingRules ? GlobalProtocolConstants.PolicyFlagOnlyMatchingRules : 0u);
            _view->Config = nativeConfig;

            var excludedCount = Math.Min(policy.ExcludedPaths.Length, GlobalProtocolConstants.MaxExcludedPaths);
            _view->ExcludedCount = (uint)excludedCount;
            for (var i = 0; i < GlobalProtocolConstants.MaxExcludedPaths; i++)
            {
                var slot = _view->ExcludedPaths + (i * GlobalProtocolConstants.ExcludedPathChars);
                if (i < excludedCount)
                {
                    NativeLaunchConfig.CopyString(slot, GlobalProtocolConstants.ExcludedPathChars, policy.ExcludedPaths[i].Replace('/', '\\'));
                }
                else
                {
                    slot[0] = '\0';
                }
            }

            var launcherCount = Math.Min(DefaultLauncherNames.Length, GlobalProtocolConstants.MaxLauncherNames);
            _view->LauncherCount = (uint)launcherCount;
            for (var i = 0; i < GlobalProtocolConstants.MaxLauncherNames; i++)
            {
                var slot = _view->LauncherNames + (i * GlobalProtocolConstants.LauncherNameChars);
                if (i < launcherCount)
                {
                    NativeLaunchConfig.CopyString(slot, GlobalProtocolConstants.LauncherNameChars, DefaultLauncherNames[i]);
                }
                else
                {
                    slot[0] = '\0';
                }
            }

            var appRules = policy.AppRules ?? [];
            var appRuleCount = Math.Min(appRules.Length, GlobalProtocolConstants.MaxAppRules);
            _view->AppRuleCount = (uint)appRuleCount;
            for (var i = 0; i < GlobalProtocolConstants.MaxAppRules; i++)
            {
                if (i < appRuleCount)
                {
                    var rule = appRules[i];
                    var ruleFlags = (uint)((rule.Profile.Flags & ~SpoofLayerFlags.MonitorChildrenOnly) | SpoofLayerFlags.PropagateToChildren);
                    var entry = new NativeGlobalAppRuleEntry
                    {
                        Config = NativeSpoofConfig.FromProfile(rule.Profile, ruleFlags, hook64, hook32, helper64, helper32)
                    };
                    NativeLaunchConfig.CopyString(entry.Target, GlobalProtocolConstants.AppRuleTargetChars, rule.Target.Replace('/', '\\'));
                    _view->AppRules[i] = entry;
                }
                else
                {
                    _view->AppRules[i] = default;
                }
            }

            Thread.MemoryBarrier();
            Interlocked.Increment(ref _view->Sequence);
            _enabled = true;
        }
    }

    public void UpdateHeartbeat()
    {
        lock (_sync)
        {
            if (_disposed || _view is null || !_enabled)
            {
                return;
            }

            Interlocked.Increment(ref _view->Sequence);
            Thread.MemoryBarrier();
            _view->HeartbeatTickMs = (ulong)Environment.TickCount64;
            Thread.MemoryBarrier();
            Interlocked.Increment(ref _view->Sequence);
        }
    }

    public void Disable()
    {
        lock (_sync)
        {
            DisableLocked();
        }
    }

    public bool TryReadSnapshot(out NativeGlobalSharedPolicy snapshot)
    {
        snapshot = default;
        lock (_sync)
        {
            if (_disposed || _view is null)
            {
                return false;
            }

            for (var attempt = 0; attempt < 4; attempt++)
            {
                var seqBefore = Interlocked.Read(ref _view->Sequence);
                if ((seqBefore & 1ul) != 0ul)
                {
                    Thread.SpinWait(1);
                    continue;
                }

                Thread.MemoryBarrier();
                var copy = *_view;
                Thread.MemoryBarrier();
                var seqAfter = Interlocked.Read(ref _view->Sequence);
                if (seqBefore == seqAfter)
                {
                    snapshot = copy;
                    return true;
                }
            }

            return false;
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            DisableLocked();
            _disposed = true;

            if (_view is not null)
            {
                _ = UnmapViewOfFile((nint)_view);
                _view = null;
            }

            if (_mappingHandle != 0)
            {
                _ = CloseHandle(_mappingHandle);
                _mappingHandle = 0;
            }
        }
    }

    private void DisableLocked()
    {
        _enabled = false;
        if (_view is null)
        {
            return;
        }

        Interlocked.Increment(ref _view->Sequence);
        Thread.MemoryBarrier();
        _view->Enabled = 0u;
        _view->HeartbeatTickMs = 0ul;
        _view->AppRuleCount = 0u;
        Thread.MemoryBarrier();
        Interlocked.Increment(ref _view->Sequence);
    }

    private bool EnsureMappedLocked()
    {
        if (_view is not null)
        {
            return true;
        }

        var isGlobal = _mappingName.StartsWith(@"Global\", StringComparison.OrdinalIgnoreCase);
        nint securityDescriptor = 0;
        nint handle;

        try
        {
            if (isGlobal && ConvertStringSecurityDescriptorToSecurityDescriptorW(
                GlobalMappingSddl,
                SddlRevision1,
                out securityDescriptor,
                out _))
            {
                var attributes = new SecurityAttributes
                {
                    Length = (uint)sizeof(SecurityAttributes),
                    SecurityDescriptor = securityDescriptor,
                    InheritHandle = 0
                };
                handle = CreateFileMappingW(
                    new nint(-1),
                    &attributes,
                    PageReadWrite,
                    0u,
                    (uint)sizeof(NativeGlobalSharedPolicy),
                    _mappingName);
            }
            else
            {
                handle = CreateFileMappingW(
                    new nint(-1),
                    null,
                    PageReadWrite,
                    0u,
                    (uint)sizeof(NativeGlobalSharedPolicy),
                    _mappingName);
            }
        }
        finally
        {
            if (securityDescriptor != 0)
            {
                _ = LocalFree(securityDescriptor);
            }
        }

        if (handle == 0)
        {
            if (logger?.IsEnabled(LogLevel.Debug) == true)
            {
                logger.LogDebug("Failed to create shared policy mapping {MappingName} with error {Error}", _mappingName, Marshal.GetLastPInvokeError());
            }

            return false;
        }

        var mapped = MapViewOfFile(handle, FileMapAllAccess, 0u, 0u, (nuint)sizeof(NativeGlobalSharedPolicy));
        if (mapped == 0)
        {
            if (logger?.IsEnabled(LogLevel.Debug) == true)
            {
                logger.LogDebug("Failed to map shared policy view {MappingName} with error {Error}", _mappingName, Marshal.GetLastPInvokeError());
            }

            _ = CloseHandle(handle);
            return false;
        }

        _mappingHandle = handle;
        _view = (NativeGlobalSharedPolicy*)mapped;

        if ((Interlocked.Read(ref _view->Sequence) & 1ul) != 0ul)
        {
            Interlocked.Increment(ref _view->Sequence);
        }

        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public uint Length;
        public nint SecurityDescriptor;
        public int InheritHandle;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileMappingW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFileMappingW(
        nint hFile,
        SecurityAttributes* lpFileMappingAttributes,
        uint flProtect,
        uint dwMaximumSizeHigh,
        uint dwMaximumSizeLow,
        string lpName);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint MapViewOfFile(
        nint hFileMappingObject,
        uint dwDesiredAccess,
        uint dwFileOffsetHigh,
        uint dwFileOffsetLow,
        nuint dwNumberOfBytesToMap);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnmapViewOfFile(nint lpBaseAddress);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint hObject);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint LocalFree(nint hMem);

    [LibraryImport("advapi32.dll", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string stringSecurityDescriptor,
        uint stringSdRevision,
        out nint securityDescriptor,
        out uint securityDescriptorSize);
}
