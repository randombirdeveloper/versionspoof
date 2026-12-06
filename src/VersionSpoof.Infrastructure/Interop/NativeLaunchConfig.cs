using System.Runtime.InteropServices;

namespace VersionSpoof.Infrastructure.Interop;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct NativeLaunchConfig
{
    public uint StructSize;
    public uint Major;
    public uint Minor;
    public uint Build;
    public uint Revision;
    public uint ServicePack;
    public uint DeviceFamily;
    public uint Flags;
    public uint WaitForExit;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 520)]
    public string TargetPath;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 2048)]
    public string Arguments;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 520)]
    public string WorkingDirectory;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
    public string DisplayVersion;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
    public string ReleaseId;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
    public string ProductName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
    public string EditionId;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 512)]
    public string ExtraSystemFiles;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 520)]
    public string BinDirectory;
}
