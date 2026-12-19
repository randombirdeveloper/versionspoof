using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;
using VersionSpoof.Core.Interfaces;

namespace VersionSpoof.Infrastructure.Services;

public sealed class WindowsGlobalServiceSetup : IGlobalServiceSetup
{
    private const string ServiceName = "VersionSpoof";

    public async Task EnsureRunningAsync(CancellationToken cancellationToken = default)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ServiceName, "Service");
        var source = EmbeddedRuntimeExtractor.PrepareServicePayloadDirectory(out var cleanupSource)
            ?? Path.Combine(AppContext.BaseDirectory, "ServicePayload");
        try
        {
            await EnsureRunningFromSourceAsync(root, source, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (cleanupSource && Directory.Exists(source))
            {
                try
                {
                    Directory.Delete(source, recursive: true);
                }
                catch
                {
                }
            }
        }
    }

    private static async Task EnsureRunningFromSourceAsync(string root, string source, CancellationToken cancellationToken)
    {
        var files = ReadPayload(new DirectoryInfo(source)).ToArray();
        if (!files.Any(file => file.Name == "VersionSpoof.Service.exe"))
        {
            throw new FileNotFoundException("VersionSpoof.Service.exe", source);
        }
        using var service = new ServiceController(ServiceName);
        string? registered = null;
        try
        {
            _ = service.Status;
            using var registration = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\VersionSpoof");
            registered = (registration?.GetValue("ImagePath") as string)?.Trim().Trim('"');
            if (registered is null || !Path.IsPathFullyQualified(registered) ||
                !string.Equals(Path.GetFileName(registered), "VersionSpoof.Service.exe", StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFullPath(registered).StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new Win32Exception(13);
            }
        }
        catch (InvalidOperationException exception) when (exception.InnerException is Win32Exception { NativeErrorCode: 1060 })
        {
        }
        var installed = registered is not null && ServicePayloadComparer.Matches(source, Path.GetDirectoryName(registered)!, files);
        if (!installed)
        {
            if (registered is not null)
            {
                service.Refresh();
                if (service.Status == ServiceControllerStatus.StartPending)
                {
                    await WaitUntilNotAsync(service, ServiceControllerStatus.StartPending, cancellationToken).ConfigureAwait(false);
                    service.Refresh();
                }

                if (service.Status != ServiceControllerStatus.Stopped)
                {
                    if (service.Status != ServiceControllerStatus.StopPending)
                    {
                        service.Stop();
                    }
                    await WaitForAsync(service, ServiceControllerStatus.Stopped, cancellationToken).ConfigureAwait(false);
                }
            }
            Directory.CreateDirectory(root);
            HardenDirectory(Path.GetDirectoryName(root)!);
            HardenDirectory(root);
            var destination = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(destination);
            HardenDirectory(destination);
            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(source, file.FullName);
                var target = Path.Combine(destination, relative);
                var parent = Path.GetDirectoryName(target)!;
                Directory.CreateDirectory(parent);
                HardenDirectory(parent);
                File.Copy(file.FullName, target, false);
                var security = new FileSecurity();
                security.SetAccessRuleProtection(false, false);
                security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
                new FileInfo(target).SetAccessControl(security);
            }
            var executable = Path.Combine(destination, "VersionSpoof.Service.exe");
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var arguments = registered is null
                ? new[] { "create", ServiceName, "binPath=", '"' + executable + '"', "start=", "demand", "obj=", "LocalSystem" }
                : new[] { "config", ServiceName, "binPath=", '"' + executable + '"' };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }
            using var registration = Process.Start(start) ?? throw new Win32Exception(31);
            await registration.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            if (registration.ExitCode != 0)
            {
                throw new Win32Exception(registration.ExitCode);
            }
        }
        service.Refresh();
        if (service.Status == ServiceControllerStatus.StopPending)
        {
            await WaitForAsync(service, ServiceControllerStatus.Stopped, cancellationToken).ConfigureAwait(false);
        }
        else if (service.Status == ServiceControllerStatus.PausePending)
        {
            await WaitUntilNotAsync(service, ServiceControllerStatus.PausePending, cancellationToken).ConfigureAwait(false);
            service.Refresh();
        }

        if (service.Status == ServiceControllerStatus.Paused)
        {
            try
            {
                service.Continue();
            }
            catch (InvalidOperationException)
            {
                service.Stop();
                await WaitForAsync(service, ServiceControllerStatus.Stopped, cancellationToken).ConfigureAwait(false);
                SyncServiceEnvironment();
                service.Start();
            }
        }
        else if (service.Status == ServiceControllerStatus.Stopped)
        {
            SyncServiceEnvironment();
            service.Start();
        }
        await WaitForAsync(service, ServiceControllerStatus.Running, cancellationToken).ConfigureAwait(false);
    }

    private static void SyncServiceEnvironment()
    {
        using var registration = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\VersionSpoof", writable: true);
        if (registration is null)
        {
            return;
        }

        var dotNetRoot = ServiceDotNetEnvironment.ResolveDotNetRoot();
        var existing = registration.GetValue("Environment") as string[];
        var updated = ServiceDotNetEnvironment.BuildServiceEnvironment(existing, dotNetRoot);

        if (updated.Length == 0)
        {
            if (existing is not null)
            {
                registration.DeleteValue("Environment", throwOnMissingValue: false);
            }
            return;
        }

        if (existing is not null && existing.AsSpan().SequenceEqual(updated))
        {
            return;
        }

        registration.SetValue("Environment", updated, RegistryValueKind.MultiString);
    }

    private static async Task WaitForAsync(ServiceController service, ServiceControllerStatus desired, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(32));
        var observedStartPending = false;
        while (true)
        {
            service.Refresh();
            if (service.Status == desired)
            {
                return;
            }
            if (desired == ServiceControllerStatus.Running)
            {
                if (service.Status == ServiceControllerStatus.StartPending)
                {
                    observedStartPending = true;
                }
                else if (observedStartPending && service.Status == ServiceControllerStatus.Stopped)
                {
                    throw new Win32Exception(1067);
                }
            }
            await Task.Delay(200, timeout.Token).ConfigureAwait(false);
        }
    }

    private static async Task WaitUntilNotAsync(ServiceController service, ServiceControllerStatus status, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(32));
        while (true)
        {
            service.Refresh();
            if (service.Status != status)
            {
                return;
            }
            await Task.Delay(200, timeout.Token).ConfigureAwait(false);
        }
    }

    private static IEnumerable<FileInfo> ReadPayload(DirectoryInfo directory)
    {
        if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new Win32Exception(13);
        }
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new Win32Exception(13);
            }
            if (entry is FileInfo file)
            {
                yield return file;
            }
            else if (entry is DirectoryInfo child)
            {
                foreach (var descendant in ReadPayload(child))
                {
                    yield return descendant;
                }
            }
        }
    }

    private static void HardenDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        for (var ancestor = directory; ancestor is not null; ancestor = ancestor.Parent)
        {
            if ((ancestor.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new Win32Exception(13);
            }
        }
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.BuiltinUsersSid })
        {
            var rights = sid == WellKnownSidType.BuiltinUsersSid ? FileSystemRights.ReadAndExecute : FileSystemRights.FullControl;
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), rights,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        }
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
        directory.SetAccessControl(security);
    }
}
