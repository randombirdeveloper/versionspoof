using System.Diagnostics;
using System.Globalization;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Infrastructure.Services;

public sealed class NativeProcessController(ISpoofLauncher launcher)
{
    public int DetectArchitecture(string path) => launcher.DetectPeArchitecture(path);

    public async Task<int> ExecuteAsync(
        GlobalProcessState target,
        SpoofProfile? profile,
        CancellationToken cancellationToken,
        bool launcherOnly = false)
    {
        var architecture = launcher.DetectPeArchitecture(target.Path);
        if (architecture is not (32 or 64))
        {
            return 193;
        }

        var directory = AppContext.BaseDirectory;
        var start = new ProcessStartInfo(Path.Combine(directory, $"VersionSpoofHelper{architecture}.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };

        string[] arguments =
        [
            "--pid",
            target.ProcessId.ToString(CultureInfo.InvariantCulture),
            "--created",
            target.Created.ToString(CultureInfo.InvariantCulture),
            "--dll",
            Path.Combine(directory, $"VersionSpoofHook{architecture}.dll")
        ];
        foreach (var value in arguments)
        {
            start.ArgumentList.Add(value);
        }

        if (!launcherOnly && profile is null)
        {
            start.ArgumentList.Add("--deactivate");
        }
        else
        {
            var flags = launcherOnly
                ? (uint)(SpoofLayerFlags.MonitorChildrenOnly | SpoofLayerFlags.PropagateToChildren)
                : (uint)((profile!.Flags & ~SpoofLayerFlags.MonitorChildrenOnly) | SpoofLayerFlags.PropagateToChildren);

            var values = new Dictionary<string, string>
            {
                ["ACTIVE"] = "1",
                ["LEASE_MS"] = "30000",
                ["FLAGS"] = flags.ToString(CultureInfo.InvariantCulture),
                ["HOOK64"] = Path.Combine(directory, "VersionSpoofHook64.dll"),
                ["HOOK32"] = Path.Combine(directory, "VersionSpoofHook32.dll"),
                ["HELPER64"] = Path.Combine(directory, "VersionSpoofHelper64.exe"),
                ["HELPER32"] = Path.Combine(directory, "VersionSpoofHelper32.exe")
            };

            if (profile is not null)
            {
                values["MAJOR"] = profile.Major.ToString(CultureInfo.InvariantCulture);
                values["MINOR"] = profile.Minor.ToString(CultureInfo.InvariantCulture);
                values["BUILD"] = profile.Build.ToString(CultureInfo.InvariantCulture);
                values["REVISION"] = profile.Revision.ToString(CultureInfo.InvariantCulture);
                values["SP"] = profile.ServicePack.ToString(CultureInfo.InvariantCulture);
                values["DEVICE_FAMILY"] = profile.DeviceFamily.ToString(CultureInfo.InvariantCulture);
                values["DISPLAY_VERSION"] = profile.DisplayVersion;
                values["RELEASE_ID"] = profile.ReleaseId;
                values["PRODUCT_NAME"] = profile.ProductName;
                values["EDITION_ID"] = profile.EditionId;
                values["EXTRA_FILES"] = profile.ExtraSystemFiles;
            }

            foreach (var pair in values)
            {
                start.Environment["VSPOOF_" + pair.Key] = pair.Value;
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return 1460;
        }

        using var process = Process.Start(start);
        if (process is null)
        {
            return 31;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill();
            }

            return 1460;
        }
    }
}
