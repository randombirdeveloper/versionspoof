using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using VersionSpoof.Core.Interfaces;
using VersionSpoof.Core.Models;
using VersionSpoof.Infrastructure.Services;

namespace VersionSpoof.App.Services;

public sealed class ElevatedCleanupController(ISystemCleanupService inner) : ISystemCleanupService
{
    public const string RelayArgument = "--cleanup-elevated-relay";
    private const string RelayPrefix = "VersionSpoof.Cleanup.";

    private readonly ISystemCleanupService _inner = inner;

    public async Task<SystemCleanupResult> ExecuteAsync(SystemCleanupOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!options.HasAnySelection)
        {
            return new SystemCleanupResult(true, [], []);
        }

        using var identity = WindowsIdentity.GetCurrent();
        if (!options.RequiresElevation || new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        {
            return await _inner.ExecuteAsync(options, cancellationToken).ConfigureAwait(false);
        }

        var localOptions = new SystemCleanupOptions(
            RemoveService: false,
            RemoveContextMenu: options.RemoveContextMenu,
            RemoveIfeoEntries: false,
            RemovePersistedPolicy: false,
            RemoveServiceFiles: false,
            RemoveSavedProfiles: options.RemoveSavedProfiles);

        var elevatedOptions = new SystemCleanupOptions(
            RemoveService: options.RemoveService,
            RemoveContextMenu: false,
            RemoveIfeoEntries: options.RemoveIfeoEntries,
            RemovePersistedPolicy: options.RemovePersistedPolicy,
            RemoveServiceFiles: options.RemoveServiceFiles,
            RemoveSavedProfiles: false);

        SystemCleanupResult? elevatedResult = null;
        if (elevatedOptions.HasAnySelection)
        {
            elevatedResult = await RelayElevatedAsync(identity, elevatedOptions, cancellationToken).ConfigureAwait(false);
        }

        SystemCleanupResult? localResult = null;
        if (localOptions.HasAnySelection)
        {
            localResult = await _inner.ExecuteAsync(localOptions, cancellationToken).ConfigureAwait(false);
        }

        if (localResult is null)
        {
            return elevatedResult ?? new SystemCleanupResult(true, [], []);
        }

        if (elevatedResult is null)
        {
            return localResult;
        }

        var completed = new List<string>(localResult.CompletedStepKeys.Count + elevatedResult.CompletedStepKeys.Count);
        completed.AddRange(localResult.CompletedStepKeys);
        completed.AddRange(elevatedResult.CompletedStepKeys);

        var failed = new List<string>(localResult.FailedStepKeys.Count + elevatedResult.FailedStepKeys.Count);
        failed.AddRange(localResult.FailedStepKeys);
        failed.AddRange(elevatedResult.FailedStepKeys);

        var error = localResult.ErrorMessage ?? elevatedResult.ErrorMessage;
        var success = failed.Count == 0 && localResult.Success && elevatedResult.Success;
        return new SystemCleanupResult(success, completed, failed, error);
    }

    public static async Task<int> RunRelayAsync(string name)
    {
        if (!name.StartsWith(RelayPrefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(name[RelayPrefix.Length..], "N", out _))
        {
            return 87;
        }

        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        {
            return 5;
        }

        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await pipe.ConnectAsync(10000, deadline.Token).ConfigureAwait(false);
            using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

            var content = new StringBuilder();
            var buffer = new char[1];
            while (content.Length <= 65536 &&
                await reader.ReadAsync(buffer, deadline.Token).ConfigureAwait(false) != 0 &&
                buffer[0] != '\n')
            {
                content.Append(buffer[0]);
            }

            if (content.Length > 65536)
            {
                return 87;
            }

            SystemCleanupResult result;
            try
            {
                var options = JsonSerializer.Deserialize<SystemCleanupOptions>(content.ToString())
                    ?? throw new IOException(RelayArgument);
                var service = new SystemCleanupService(new ShellContextMenuService(), new GlobalSpoofClient());
                result = await service.ExecuteAsync(options, deadline.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception
                or TimeoutException or InvalidOperationException or OperationCanceledException or JsonException)
            {
                result = new SystemCleanupResult(false, [], [], exception.Message);
            }

            await writer.WriteLineAsync(JsonSerializer.Serialize(result).AsMemory(), deadline.Token).ConfigureAwait(false);
            return result.Success ? 0 : 1;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or OperationCanceledException)
        {
            return 1067;
        }
    }

    private static async Task<SystemCleanupResult> RelayElevatedAsync(
        WindowsIdentity identity,
        SystemCleanupOptions options,
        CancellationToken cancellationToken)
    {
        var name = RelayPrefix + Guid.NewGuid().ToString("N");
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { identity.User!, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
        {
            security.AddAccessRule(new PipeAccessRule(sid, PipeAccessRights.FullControl, AccessControlType.Allow));
        }

        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Deny));

        using var pipe = NamedPipeServerStreamAcl.Create(
            name,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            65536,
            65536,
            security);

        var start = new ProcessStartInfo(Environment.ProcessPath ?? throw new IOException(RelayArgument))
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        start.ArgumentList.Add(RelayArgument);
        start.ArgumentList.Add(name);

        using var elevated = Process.Start(start) ?? throw new Win32Exception(31);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));

        var connectTask = pipe.WaitForConnectionAsync(deadline.Token);
        var exitTask = elevated.WaitForExitAsync(deadline.Token);
        var completedTask = await Task.WhenAny(connectTask, exitTask).ConfigureAwait(false);
        if (completedTask == exitTask && !connectTask.IsCompletedSuccessfully)
        {
            throw new Win32Exception(elevated.ExitCode != 0 ? elevated.ExitCode : 1067);
        }

        await connectTask.ConfigureAwait(false);

        using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);

        await writer.WriteLineAsync(JsonSerializer.Serialize(options).AsMemory(), deadline.Token).ConfigureAwait(false);
        var content = await reader.ReadLineAsync(deadline.Token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<SystemCleanupResult>(content ?? string.Empty)
            ?? throw new IOException(RelayArgument);
    }
}
