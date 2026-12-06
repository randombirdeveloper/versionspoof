using System.Runtime.InteropServices;

namespace VersionSpoof.Infrastructure.Interop;

[StructLayout(LayoutKind.Sequential)]
public unsafe struct NativeLaunchConfig
{
    internal const uint NewConsoleFlag = 1u << 31;

    public uint StructSize;
    public uint Major;
    public uint Minor;
    public uint Build;
    public uint Revision;
    public uint ServicePack;
    public uint DeviceFamily;
    public uint Flags;
    public uint WaitForExit;
    public fixed char TargetPath[520];
    public fixed char Arguments[2048];
    public fixed char WorkingDirectory[520];
    public fixed char DisplayVersion[64];
    public fixed char ReleaseId[32];
    public fixed char ProductName[128];
    public fixed char EditionId[64];
    public fixed char ExtraSystemFiles[512];
    public fixed char BinDirectory[520];

    public static void CopyString(char* destination, int capacity, string? value)
    {
        if (destination is null || capacity <= 0)
        {
            return;
        }

        if (string.IsNullOrEmpty(value))
        {
            destination[0] = '\0';
            return;
        }

        var copyLen = Math.Min(value.Length, capacity - 1);
        value.AsSpan(0, copyLen).CopyTo(new Span<char>(destination, capacity));
        destination[copyLen] = '\0';
    }
}
