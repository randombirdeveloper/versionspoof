using System.Runtime.InteropServices;

namespace VersionSpoof.Infrastructure.Interop;

internal static class NativeBridgeMethods
{
    internal const string BridgeDllName = "VersionSpoofBridge64.dll";

    [DllImport(BridgeDllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern int VsDetectPeArchitecture(string exePath);

    [DllImport(BridgeDllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern int VsLaunchProcess(ref NativeLaunchConfig config, out NativeLaunchResult result);

    [DllImport(BridgeDllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern int VsGetHostOsVersion(out uint major, out uint minor, out uint build, out uint ubr);
}
