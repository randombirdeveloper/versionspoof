using System.Runtime.InteropServices;

namespace VersionSpoof.Infrastructure.Interop;

[StructLayout(LayoutKind.Sequential)]
public struct NativeLaunchResult
{
    public int Success;
    public uint ProcessId;
    public uint TargetArch;
    public uint Win32Error;
    public int ProcessExitCode;
}
