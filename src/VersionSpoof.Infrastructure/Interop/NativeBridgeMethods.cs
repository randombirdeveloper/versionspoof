using System.Runtime.InteropServices;

namespace VersionSpoof.Infrastructure.Interop;

internal static partial class NativeBridgeMethods
{
    internal const string BridgeDllName = "VersionSpoofBridge64.dll";

    [LibraryImport(BridgeDllName, EntryPoint = "VsDetectPeArchitecture", StringMarshalling = StringMarshalling.Utf16)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    internal static partial int VsDetectPeArchitecture(string exePath);

    [LibraryImport(BridgeDllName, EntryPoint = "VsLaunchProcess")]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    internal static partial int VsLaunchProcess(ref NativeLaunchConfig config, out NativeLaunchResult result);

    [LibraryImport(BridgeDllName, EntryPoint = "VsGetHostOsVersion")]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    internal static partial int VsGetHostOsVersion(out uint major, out uint minor, out uint build, out uint ubr);
}
