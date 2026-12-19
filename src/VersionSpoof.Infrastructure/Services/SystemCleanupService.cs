using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Security;
using System.ServiceProcess;
using Microsoft.Win32;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;

namespace VersionSpoof.Infrastructure.Services;

public sealed class SystemCleanupService(
    IShellContextMenuService contextMenu,
    IGlobalSpoofController? globalController = null,
    string? profilesPath = null,
    string? persistedPolicyPath = null,
    string? serviceRootPath = null) : ISystemCleanupService
{
    private const string ServiceName = "VersionSpoof";
    private const string IfeoRootPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";
    private const string DebuggerValueName = "Debugger";
    private const string HelperExecutableName = "VersionSpoofHelper64.exe";
    private const string IfeoLaunchFlag = "--ifeo-launch";

    public const string StepContextMenu = "Cleanup_Step_ContextMenu";
    public const string StepIfeo = "Cleanup_Step_Ifeo";
    public const string StepPersistedPolicy = "Cleanup_Step_PersistedPolicy";
    public const string StepService = "Cleanup_Step_Service";
    public const string StepServiceFiles = "Cleanup_Step_ServiceFiles";
    public const string StepSavedProfiles = "Cleanup_Step_SavedProfiles";

    private readonly IShellContextMenuService _contextMenu = contextMenu;
    private readonly IGlobalSpoofController? _globalController = globalController;
    private readonly string _profilesPath = profilesPath ?? Path.Combine(AppContext.BaseDirectory, "profiles.json");
    private readonly string _persistedPolicyPath = persistedPolicyPath ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        ServiceName,
        "global-policy.json");
    private readonly bool _usesDefaultPersistedPolicyPath = persistedPolicyPath is null;
    private readonly string _serviceRootPath = serviceRootPath ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        ServiceName,
        "Service");

    public async Task<SystemCleanupResult> ExecuteAsync(SystemCleanupOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var completed = new List<string>();
        var failed = new List<string>();
        string? firstError = null;

        if (options.RemoveContextMenu)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RunStep(StepContextMenu, _contextMenu.Uninstall, completed, failed, ref firstError);
        }

        if (options.RemoveService)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await RunStepAsync(
                StepService,
                () => RemoveServiceAsync(cancellationToken),
                completed,
                failed,
                error => firstError ??= error,
                cancellationToken).ConfigureAwait(false);
        }

        if (options.RemoveIfeoEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RunStep(StepIfeo, () => RemoveIfeoEntries(cancellationToken), completed, failed, ref firstError);
        }

        if (options.RemovePersistedPolicy)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RunStep(StepPersistedPolicy, RemovePersistedPolicy, completed, failed, ref firstError);
        }

        if (options.RemoveServiceFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RunStep(StepServiceFiles, () => RemoveServiceFiles(cancellationToken), completed, failed, ref firstError);
        }

        if (options.RemoveSavedProfiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RunStep(StepSavedProfiles, RemoveSavedProfiles, completed, failed, ref firstError);
        }

        return new SystemCleanupResult(failed.Count == 0, completed, failed, firstError);
    }

    private static void RunStep(
        string stepKey,
        Action action,
        List<string> completed,
        List<string> failed,
        ref string? firstError)
    {
        try
        {
            action();
            completed.Add(stepKey);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            failed.Add(stepKey);
            firstError ??= ex.Message;
        }
    }

    private static async Task RunStepAsync(
        string stepKey,
        Func<Task> action,
        List<string> completed,
        List<string> failed,
        Action<string> captureError,
        CancellationToken cancellationToken)
    {
        try
        {
            await action().ConfigureAwait(false);
            completed.Add(stepKey);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            failed.Add(stepKey);
            captureError(ex.Message);
        }
    }

    private async Task RemoveServiceAsync(CancellationToken cancellationToken)
    {
        if (_globalController is not null)
        {
            try
            {
                using var disableTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                disableTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                _ = await _globalController.ExecuteAsync(new("disable"), disableTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
            }
        }

        using (var service = new ServiceController(ServiceName))
        {
            var exists = true;
            try
            {
                _ = service.Status;
            }
            catch (InvalidOperationException ex) when (ex.InnerException is Win32Exception { NativeErrorCode: 1060 })
            {
                exists = false;
            }

            if (!exists)
            {
                return;
            }

            if (service.Status == ServiceControllerStatus.StartPending)
            {
                await WaitForStartPendingExitAsync(service, cancellationToken).ConfigureAwait(false);
                service.Refresh();
            }

            if (service.Status != ServiceControllerStatus.Stopped)
            {
                if (service.Status != ServiceControllerStatus.StopPending)
                {
                    service.Stop();
                }

                await WaitForServiceStopAsync(service, cancellationToken).ConfigureAwait(false);
            }
        }

        var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("delete");
        startInfo.ArgumentList.Add(ServiceName);

        using var process = Process.Start(startInfo) ?? throw new Win32Exception(31);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        if (process.ExitCode is not (0 or 1060 or 1072))
        {
            throw new Win32Exception(process.ExitCode);
        }
    }

    private static async Task WaitForStartPendingExitAsync(ServiceController service, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while (true)
        {
            service.Refresh();
            if (service.Status != ServiceControllerStatus.StartPending)
            {
                return;
            }

            await Task.Delay(200, timeout.Token).ConfigureAwait(false);
        }
    }

    private static async Task WaitForServiceStopAsync(ServiceController service, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while (true)
        {
            service.Refresh();
            if (service.Status == ServiceControllerStatus.Stopped)
            {
                return;
            }

            await Task.Delay(200, timeout.Token).ConfigureAwait(false);
        }
    }

    private static void RemoveIfeoEntries(CancellationToken cancellationToken)
    {
        using var root = Registry.LocalMachine.OpenSubKey(IfeoRootPath, writable: true);
        if (root is null)
        {
            return;
        }

        Exception? firstException = null;
        foreach (var subKeyName in root.GetSubKeyNames())
        {
            cancellationToken.ThrowIfCancellationRequested();

            string? debuggerValue;
            try
            {
                using var readOnlyKey = root.OpenSubKey(subKeyName, writable: false);
                debuggerValue = readOnlyKey?.GetValue(DebuggerValueName) as string;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
            {
                continue;
            }

            if (!IsOwnedIfeoDebugger(debuggerValue))
            {
                continue;
            }

            try
            {
                var canDeleteSubKey = false;
                using (var writableKey = root.OpenSubKey(subKeyName, writable: true))
                {
                    if (writableKey is null)
                    {
                        continue;
                    }

                    var currentValue = writableKey.GetValue(DebuggerValueName) as string;
                    if (!IsOwnedIfeoDebugger(currentValue))
                    {
                        continue;
                    }

                    writableKey.DeleteValue(DebuggerValueName, throwOnMissingValue: false);
                    canDeleteSubKey = writableKey.ValueCount == 0 && writableKey.SubKeyCount == 0;
                }

                if (canDeleteSubKey)
                {
                    root.DeleteSubKey(subKeyName, throwOnMissingSubKey: false);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
            {
                firstException ??= ex;
            }
        }

        if (firstException is not null)
        {
            ExceptionDispatchInfo.Capture(firstException).Throw();
        }
    }

    private static bool IsOwnedIfeoDebugger(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Contains(HelperExecutableName, StringComparison.OrdinalIgnoreCase) &&
        value.Contains(IfeoLaunchFlag, StringComparison.OrdinalIgnoreCase);

    private void RemovePersistedPolicy()
    {
        if (File.Exists(_persistedPolicyPath))
        {
            File.Delete(_persistedPolicyPath);
        }

        if (_usesDefaultPersistedPolicyPath)
        {
            var parent = Path.GetDirectoryName(_persistedPolicyPath);
            TryDeleteEmptyDirectory(parent);
        }
    }

    private void RemoveServiceFiles(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_serviceRootPath))
        {
            TryDeleteEmptyVersionSpoofParent(_serviceRootPath);
            return;
        }

        DeleteUnlockedContents(_serviceRootPath, cancellationToken);
        TryDeleteEmptyDirectory(_serviceRootPath);
        TryDeleteEmptyVersionSpoofParent(_serviceRootPath);
    }

    private static void DeleteUnlockedContents(string directoryPath, CancellationToken cancellationToken)
    {
        var directory = new DirectoryInfo(directoryPath);
        if (!directory.Exists || (directory.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            return;
        }

        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            if (entry is DirectoryInfo subDirectory)
            {
                DeleteUnlockedContents(subDirectory.FullName, cancellationToken);
                TryDeleteEmptyDirectory(subDirectory.FullName);
            }
            else if (entry is FileInfo file)
            {
                try
                {
                    if ((file.Attributes & FileAttributes.ReadOnly) != 0)
                    {
                        file.Attributes = FileAttributes.Normal;
                    }

                    file.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private static void TryDeleteEmptyVersionSpoofParent(string serviceRootPath)
    {
        var trimmed = serviceRootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Path.GetDirectoryName(trimmed);
        if (!string.IsNullOrWhiteSpace(parent) &&
            string.Equals(Path.GetFileName(parent), ServiceName, StringComparison.OrdinalIgnoreCase))
        {
            TryDeleteEmptyDirectory(parent);
        }
    }

    private static void TryDeleteEmptyDirectory(string? directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return;
        }

        try
        {
            if (!Directory.EnumerateFileSystemEntries(directoryPath).Any())
            {
                Directory.Delete(directoryPath, recursive: false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void RemoveSavedProfiles()
    {
        if (File.Exists(_profilesPath))
        {
            File.Delete(_profilesPath);
        }
    }
}
