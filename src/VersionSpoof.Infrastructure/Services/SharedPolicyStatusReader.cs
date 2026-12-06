using System.Runtime.InteropServices;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Infrastructure.Interop;

namespace VersionSpoof.Infrastructure.Services;

public sealed unsafe partial class SharedPolicyStatusReader(string? mappingName = null) : IGlobalStatusReader
{
    private const uint FileMapRead = 0x0004u;

    private readonly string _mappingName = string.IsNullOrWhiteSpace(mappingName)
        ? GlobalProtocolConstants.PolicyMappingName
        : mappingName;

    public bool TryReadLiveEnabled(out bool enabled)
    {
        enabled = false;
        var handle = OpenFileMappingW(FileMapRead, false, _mappingName);
        if (handle == 0)
        {
            return false;
        }

        nint mapped = 0;
        try
        {
            mapped = MapViewOfFile(handle, FileMapRead, 0u, 0u, (nuint)sizeof(NativeGlobalSharedPolicy));
            if (mapped == 0)
            {
                return false;
            }

            var view = (NativeGlobalSharedPolicy*)mapped;
            for (var attempt = 0; attempt < 8; attempt++)
            {
                var seqBefore = Volatile.Read(ref view->Sequence);
                if ((seqBefore & 1ul) != 0ul)
                {
                    Thread.SpinWait(1);
                    continue;
                }

                Thread.MemoryBarrier();
                var magic = view->Magic;
                var version = view->Version;
                var size = view->Size;
                var enabledFlag = view->Enabled;
                var heartbeat = view->HeartbeatTickMs;
                var lease = view->LeaseMilliseconds;
                Thread.MemoryBarrier();

                var seqAfter = Volatile.Read(ref view->Sequence);
                if (seqBefore != seqAfter)
                {
                    continue;
                }

                if (magic != GlobalProtocolConstants.PolicyMagic ||
                    version != GlobalProtocolConstants.PolicyVersion ||
                    size != (uint)sizeof(NativeGlobalSharedPolicy))
                {
                    return false;
                }

                var now = (ulong)Environment.TickCount64;
                var leaseFresh = heartbeat > 0ul && lease > 0u && now >= heartbeat && (now - heartbeat) <= lease;
                enabled = enabledFlag == 1u && leaseFresh;
                return true;
            }

            return false;
        }
        finally
        {
            if (mapped != 0)
            {
                _ = UnmapViewOfFile(mapped);
            }

            _ = CloseHandle(handle);
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "OpenFileMappingW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenFileMappingW(
        uint dwDesiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle,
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
}
