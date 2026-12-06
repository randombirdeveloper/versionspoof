using System.Reflection;
using System.Runtime.InteropServices;

namespace VersionSpoof.Infrastructure.Interop;

internal static partial class NativeBridgeMethods
{
    internal const string BridgeDllName = "VersionSpoofBridge64.dll";
    private static readonly Lock ResolverLock = new();
    private static string _bridgeDirectory = AppContext.BaseDirectory;
    private static bool _resolverRegistered;

    internal static void ConfigureBridgeDirectory(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        lock (ResolverLock)
        {
            _bridgeDirectory = directory.TrimEnd('\\', '/');
            if (!_resolverRegistered)
            {
                NativeLibrary.SetDllImportResolver(typeof(NativeBridgeMethods).Assembly, ResolveLibrary);
                _resolverRegistered = true;
            }
        }
    }

    private static nint ResolveLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (string.Equals(libraryName, BridgeDllName, StringComparison.OrdinalIgnoreCase))
        {
            string directory;
            lock (ResolverLock)
            {
                directory = _bridgeDirectory;
            }

            var candidate = Path.Combine(directory, BridgeDllName);
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
            {
                return handle;
            }
        }

        return nint.Zero;
    }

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
