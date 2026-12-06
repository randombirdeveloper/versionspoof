using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Infrastructure.Interop;

public static class GlobalProtocolConstants
{
    public const string PolicyMappingName = @"Global\VersionSpoofPolicy_v1";
    public const string BrokerPipeName = "VersionSpoof.Broker.v1";
    public const uint PolicyMagic = 0x56535031u;
    public const uint PolicyVersion = 2u;
    public const uint PolicyFlagOnlyMatchingRules = 1u << 31;
    public const uint BrokerVersion = 1u;
    public const uint WorkerVersion = 1u;
    public const int MaxExcludedPaths = 64;
    public const int ExcludedPathChars = 260;
    public const int MaxLauncherNames = 16;
    public const int LauncherNameChars = 64;
    public const int MaxAppRules = 16;
    public const int AppRuleTargetChars = 260;
    public const uint WorkerOpApply = 1u;
    public const uint WorkerOpQuery = 2u;
    public const uint WorkerOpDeactivate = 3u;
    public const uint WorkerOpShutdown = 5u;
    public const uint BrokerModeSkip = 0u;
    public const uint BrokerModeFullSpoof = 1u;
    public const uint BrokerModeLauncherOnly = 2u;
    public const uint BrokerModeAuto = 3u;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct NativeSpoofConfig
{
    public byte Active;
    public byte Padding0;
    public byte Padding1;
    public byte Padding2;
    public uint Major;
    public uint Minor;
    public uint Build;
    public uint Revision;
    public uint ServicePack;
    public uint DeviceFamily;
    public uint Flags;
    public fixed char DisplayVersion[64];
    public fixed char ReleaseId[32];
    public fixed char ProductName[128];
    public fixed char EditionId[64];
    public fixed char ExtraSystemFiles[512];
    public fixed char Hook64Path[520];
    public fixed char Hook32Path[520];
    public fixed char Helper64Path[520];
    public fixed char Helper32Path[520];
    public fixed char VersionStringW[64];
    public uint VersionStringWLen;
    public fixed byte VersionStringA[64];
    public uint VersionStringALen;

    public static NativeSpoofConfig FromProfile(
        SpoofProfile profile,
        uint flags,
        string hook64Path,
        string hook32Path,
        string helper64Path,
        string helper32Path)
    {
        var native = new NativeSpoofConfig
        {
            Active = 1,
            Major = profile.Major,
            Minor = profile.Minor,
            Build = profile.Build,
            Revision = profile.Revision,
            ServicePack = profile.ServicePack,
            DeviceFamily = profile.DeviceFamily,
            Flags = flags
        };

        NativeLaunchConfig.CopyString(native.DisplayVersion, 64, profile.DisplayVersion);
        NativeLaunchConfig.CopyString(native.ReleaseId, 32, profile.ReleaseId);
        NativeLaunchConfig.CopyString(native.ProductName, 128, profile.ProductName);
        NativeLaunchConfig.CopyString(native.EditionId, 64, profile.EditionId);
        NativeLaunchConfig.CopyString(native.ExtraSystemFiles, 512, profile.ExtraSystemFiles);
        NativeLaunchConfig.CopyString(native.Hook64Path, 520, hook64Path);
        NativeLaunchConfig.CopyString(native.Hook32Path, 520, hook32Path);
        NativeLaunchConfig.CopyString(native.Helper64Path, 520, helper64Path);
        NativeLaunchConfig.CopyString(native.Helper32Path, 520, helper32Path);

        var formatted = string.Create(
            CultureInfo.InvariantCulture,
            $"{profile.Major}.{profile.Minor}.{profile.Build}.{profile.Revision}");
        NativeLaunchConfig.CopyString(native.VersionStringW, 64, formatted);
        native.VersionStringWLen = (uint)(Math.Min(formatted.Length, 63) + 1);

        var ascii = Encoding.ASCII.GetBytes(formatted);
        var asciiLen = Math.Min(ascii.Length, 63);
        for (var i = 0; i < asciiLen; i++)
        {
            native.VersionStringA[i] = ascii[i];
        }
        native.VersionStringA[asciiLen] = 0;
        native.VersionStringALen = (uint)(asciiLen + 1);

        return native;
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public unsafe struct NativeGlobalAppRuleEntry
{
    public fixed char Target[GlobalProtocolConstants.AppRuleTargetChars];
    public NativeSpoofConfig Config;
}

[InlineArray(GlobalProtocolConstants.MaxAppRules)]
public struct NativeGlobalAppRuleArray
{
    private NativeGlobalAppRuleEntry _element0;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public unsafe struct NativeGlobalSharedPolicy
{
    public uint Magic;
    public uint Version;
    public uint Size;
    public uint Enabled;
    public ulong Sequence;
    public ulong HeartbeatTickMs;
    public uint LeaseMilliseconds;
    public int TargetSessionId;
    public uint ExcludedCount;
    public uint LauncherCount;
    public uint FlagsMask;
    public uint AppRuleCount;
    public NativeSpoofConfig Config;
    public fixed char ExcludedPaths[GlobalProtocolConstants.MaxExcludedPaths * GlobalProtocolConstants.ExcludedPathChars];
    public fixed char LauncherNames[GlobalProtocolConstants.MaxLauncherNames * GlobalProtocolConstants.LauncherNameChars];
    public NativeGlobalAppRuleArray AppRules;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct NativeBrokerInjectRequest
{
    public uint Size;
    public uint Version;
    public uint ProcessId;
    public uint ParentProcessId;
    public ulong CreatedFileTime;
    public uint DesiredMode;
    public uint Reserved;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct NativeBrokerInjectResponse
{
    public uint Size;
    public uint Version;
    public uint Win32Error;
    public uint AppliedMode;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public unsafe struct NativeWorkerInjectRequest
{
    public uint Size;
    public uint Version;
    public uint ProcessId;
    public uint Operation;
    public ulong CreatedFileTime;
    public uint LeaseMilliseconds;
    public uint Reserved;
    public fixed char DllPath[520];
    public NativeSpoofConfig Config;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct NativeWorkerInjectResponse
{
    public uint Size;
    public uint Version;
    public uint Win32Error;
    public uint Active;
}
