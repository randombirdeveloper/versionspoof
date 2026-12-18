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

public sealed class ElevatedGlobalController : IGlobalSpoofController
{
    public const string RelayArgument = "--global-elevated-relay";
    private const string RelayPrefix = "VersionSpoof.Elevated.";

    public async Task<GlobalSpoofResponse> ExecuteAsync(GlobalSpoofRequest request, CancellationToken cancellationToken = default)
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        {
            return await CreateController().ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        }
        var name = RelayPrefix + Guid.NewGuid().ToString("N");
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { identity.User!, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
        {
            security.AddAccessRule(new PipeAccessRule(sid, PipeAccessRights.FullControl, AccessControlType.Allow));
        }
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        using var pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 65536, 65536, security);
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
        await writer.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(), deadline.Token).ConfigureAwait(false);
        var content = await reader.ReadLineAsync(deadline.Token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<GlobalSpoofResponse>(content ?? string.Empty) ?? throw new IOException(RelayArgument);
    }

    public static async Task<int> RunRelayAsync(string name)
    {
        if (!name.StartsWith(RelayPrefix, StringComparison.Ordinal) || !Guid.TryParseExact(name[RelayPrefix.Length..], "N", out _))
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
            while (content.Length <= 65536 && await reader.ReadAsync(buffer, deadline.Token).ConfigureAwait(false) != 0 && buffer[0] != '\n')
            {
                content.Append(buffer[0]);
            }
            if (content.Length > 65536)
            {
                return 87;
            }
            GlobalSpoofResponse response;
            try
            {
                var request = JsonSerializer.Deserialize<GlobalSpoofRequest>(content.ToString()) ?? throw new IOException(RelayArgument);
                response = await CreateController().ExecuteAsync(request, deadline.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception or TimeoutException or InvalidOperationException or OperationCanceledException or JsonException)
            {
                response = new(new(false, []), ExtractErrorCode(exception), ExtractErrorDetail(exception));
            }
            await writer.WriteLineAsync(JsonSerializer.Serialize(response).AsMemory(), deadline.Token).ConfigureAwait(false);
            return response.Error;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or OperationCanceledException)
        {
            return 1067;
        }
    }

    public static int ExtractErrorCode(Exception exception) =>
        exception switch
        {
            Win32Exception native => native.NativeErrorCode,
            { InnerException: Win32Exception innerNative } => innerNative.NativeErrorCode,
            FileNotFoundException => 2,
            DirectoryNotFoundException => 3,
            UnauthorizedAccessException => 5,
            TimeoutException or OperationCanceledException => 1460,
            _ => 1067
        };

    public static string ExtractErrorDetail(Exception exception) =>
        exception.InnerException?.Message ?? exception.Message;

    private static InstallingGlobalSpoofController CreateController() => new(new GlobalSpoofClient(), new WindowsGlobalServiceSetup());
}
