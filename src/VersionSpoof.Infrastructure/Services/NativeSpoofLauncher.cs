using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;
using VersionSpoof.Infrastructure.Interop;

namespace VersionSpoof.Infrastructure.Services;

public sealed class NativeSpoofLauncher : ISpoofLauncher
{
    private readonly ILocalizationService _localization;
    private readonly string _binDirectory;

    public NativeSpoofLauncher(ILocalizationService localization, string? binDirectory = null)
    {
        _localization = localization;
        _binDirectory = (binDirectory ?? EmbeddedRuntimeExtractor.ResolveRuntimeDirectory()).TrimEnd('\\', '/');
        NativeBridgeMethods.ConfigureBridgeDirectory(_binDirectory);
    }

    public int DetectPeArchitecture(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return 0;
        }

        if (IsBridgePresent())
        {
            try
            {
                return NativeBridgeMethods.VsDetectPeArchitecture(exePath);
            }
            catch (DllNotFoundException)
            {
            }
            catch (EntryPointNotFoundException)
            {
            }
            catch (BadImageFormatException)
            {
            }
        }

        return DetectPeArchitectureManaged(exePath);
    }

    public HostOsInfo GetHostOsVersion()
    {
        if (IsBridgePresent())
        {
            try
            {
                if (NativeBridgeMethods.VsGetHostOsVersion(out var major, out var minor, out var build, out var ubr) != 0)
                {
                    return new HostOsInfo(major, minor, build, ubr, true);
                }
            }
            catch (DllNotFoundException)
            {
            }
            catch (EntryPointNotFoundException)
            {
            }
            catch (BadImageFormatException)
            {
            }
        }

        return GetHostOsVersionManaged();
    }

    public LaunchResult Launch(SpoofProfile profile)
    {
        var bridgePath = Path.Combine(_binDirectory, NativeBridgeMethods.BridgeDllName);
        if (!File.Exists(bridgePath))
        {
            return LaunchResult.Failed(_localization.Format("Error_BridgeMissing", bridgePath));
        }

        var effectiveProfile = profile;
        var startsSession = profile.StartsCommandSession();
        if (startsSession)
        {
            effectiveProfile = profile.Clone();
            effectiveProfile.TargetPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            effectiveProfile.Arguments = string.IsNullOrWhiteSpace(profile.Arguments)
                ? "/K title VersionSpoof"
                : profile.Arguments;
            effectiveProfile.Flags |= SpoofLayerFlags.PropagateToChildren;
        }

        if (string.IsNullOrWhiteSpace(effectiveProfile.TargetPath) || !File.Exists(effectiveProfile.TargetPath))
        {
            return LaunchResult.Failed(_localization.GetString("Validation_TargetNotFound"));
        }

        int arch;
        try
        {
            arch = NativeBridgeMethods.VsDetectPeArchitecture(effectiveProfile.TargetPath);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return LaunchResult.Failed(_localization.Format("Error_BridgeLoadFailed", ex.Message));
        }

        if (arch != 32 && arch != 64)
        {
            return LaunchResult.Failed(_localization.GetString("Error_InvalidPe"));
        }

        if (!HasHookDllForArchitecture(arch, out var expectedHookName))
        {
            return LaunchResult.Failed(_localization.Format("Error_HookDllMissing", expectedHookName));
        }

        var workingDirectory = string.IsNullOrWhiteSpace(effectiveProfile.WorkingDirectory)
            ? Path.GetDirectoryName(effectiveProfile.TargetPath) ?? string.Empty
            : effectiveProfile.WorkingDirectory;

        var config = BuildNativeConfig(effectiveProfile, workingDirectory, _binDirectory);
        if (startsSession)
        {
            config.Flags |= NativeLaunchConfig.NewConsoleFlag;
        }

        try
        {
            var ok = NativeBridgeMethods.VsLaunchProcess(ref config, out var nativeResult);
            if (ok != 0 && nativeResult.Success != 0)
            {
                return new LaunchResult
                {
                    Success = true,
                    ProcessId = nativeResult.ProcessId,
                    TargetArchitecture = nativeResult.TargetArch != 0 ? nativeResult.TargetArch : (uint)arch,
                    Win32Error = nativeResult.Win32Error,
                    ProcessExitCode = nativeResult.ProcessExitCode
                };
            }

            var win32Message = nativeResult.Win32Error != 0
                ? new Win32Exception((int)nativeResult.Win32Error).Message
                : _localization.GetString("Error_NativeLaunchFailed");

            return LaunchResult.Failed(
                _localization.Format("Error_LaunchWin32", nativeResult.Win32Error, win32Message),
                nativeResult.Win32Error,
                nativeResult.TargetArch != 0 ? nativeResult.TargetArch : (uint)arch);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return LaunchResult.Failed(_localization.Format("Error_BridgeLoadFailed", ex.Message));
        }
    }

    private static unsafe NativeLaunchConfig BuildNativeConfig(
        SpoofProfile profile,
        string workingDirectory,
        string binDirectory)
    {
        var config = new NativeLaunchConfig
        {
            StructSize = (uint)sizeof(NativeLaunchConfig),
            Major = profile.Major,
            Minor = profile.Minor,
            Build = profile.Build,
            Revision = profile.Revision,
            ServicePack = profile.ServicePack,
            DeviceFamily = profile.DeviceFamily,
            Flags = (uint)profile.Flags,
            WaitForExit = profile.WaitForExit ? 1u : 0u
        };

        NativeLaunchConfig.CopyString(config.TargetPath, 520, profile.TargetPath);
        NativeLaunchConfig.CopyString(config.Arguments, 2048, profile.Arguments);
        NativeLaunchConfig.CopyString(config.WorkingDirectory, 520, workingDirectory);
        NativeLaunchConfig.CopyString(config.DisplayVersion, 64, profile.DisplayVersion);
        NativeLaunchConfig.CopyString(config.ReleaseId, 32, profile.ReleaseId);
        NativeLaunchConfig.CopyString(config.ProductName, 128, profile.ProductName);
        NativeLaunchConfig.CopyString(config.EditionId, 64, profile.EditionId);
        NativeLaunchConfig.CopyString(config.ExtraSystemFiles, 512, profile.ExtraSystemFiles);
        NativeLaunchConfig.CopyString(config.BinDirectory, 520, binDirectory);

        return config;
    }

    private bool IsBridgePresent()
    {
        return File.Exists(Path.Combine(_binDirectory, NativeBridgeMethods.BridgeDllName));
    }

    private bool HasHookDllForArchitecture(int arch, out string expectedName)
    {
        expectedName = arch == 64 ? "VersionSpoofHook64.dll" : "VersionSpoofHook32.dll";
        if (File.Exists(Path.Combine(_binDirectory, expectedName)))
        {
            return true;
        }

        var suffix = arch == 64 ? "64.dll" : "32.dll";
        if (!Directory.Exists(_binDirectory))
        {
            return false;
        }

        foreach (var file in Directory.EnumerateFiles(_binDirectory, "*.dll"))
        {
            var name = Path.GetFileName(file);
            if (name.Equals(NativeBridgeMethods.BridgeDllName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
                name.Contains("Spoof", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static int DetectPeArchitectureManaged(string exePath)
    {
        try
        {
            using var stream = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 64)
            {
                return 0;
            }

            if (reader.ReadUInt16() != 0x5A4D)
            {
                return 0;
            }

            stream.Seek(0x3C, SeekOrigin.Begin);
            var peOffset = reader.ReadInt32();
            if (peOffset < 0 || peOffset + 6 > stream.Length)
            {
                return 0;
            }

            stream.Seek(peOffset, SeekOrigin.Begin);
            if (reader.ReadUInt32() != 0x00004550)
            {
                return 0;
            }

            var machine = reader.ReadUInt16();
            return machine switch
            {
                0x8664 => 64,
                0xAA64 => 0,
                0x014C => 32,
                _ => 0
            };
        }
        catch
        {
            return 0;
        }
    }

    private static HostOsInfo GetHostOsVersionManaged()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is not null)
            {
                var major = Convert.ToUInt32(key.GetValue("CurrentMajorVersionNumber") ?? 10u, CultureInfo.InvariantCulture);
                var minor = Convert.ToUInt32(key.GetValue("CurrentMinorVersionNumber") ?? 0u, CultureInfo.InvariantCulture);
                var buildStr = key.GetValue("CurrentBuildNumber")?.ToString() ?? key.GetValue("CurrentBuild")?.ToString() ?? "0";
                _ = uint.TryParse(buildStr, NumberStyles.None, CultureInfo.InvariantCulture, out var build);
                var ubr = Convert.ToUInt32(key.GetValue("UBR") ?? 0u, CultureInfo.InvariantCulture);
                if (build > 0)
                {
                    return new HostOsInfo(major, minor, build, ubr, true);
                }
            }
        }
        catch
        {
        }

        var osVer = Environment.OSVersion.Version;
        return new HostOsInfo((uint)osVer.Major, (uint)osVer.Minor, (uint)osVer.Build, (uint)Math.Max(0, osVer.Revision), true);
    }
}
