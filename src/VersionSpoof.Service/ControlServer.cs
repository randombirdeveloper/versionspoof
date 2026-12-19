using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VersionSpoof.Core.Models;
using VersionSpoof.Infrastructure.Services;

namespace VersionSpoof.Service;

public sealed class ControlServer(GlobalEngine engine, ILogger<ControlServer> logger) : BackgroundService
{
    private const int MaxConcurrentInstances = 4;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
        {
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(sid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        }

        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        var listeners = new Task[MaxConcurrentInstances];
        for (var i = 0; i < MaxConcurrentInstances; i++)
        {
            listeners[i] = RunListenerLoopAsync(security, stoppingToken);
        }

        await Task.WhenAll(listeners).ConfigureAwait(false);
    }

    private async Task RunListenerLoopAsync(PipeSecurity security, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = NamedPipeServerStreamAcl.Create(
                    GlobalSpoofClient.PipeName,
                    PipeDirection.InOut,
                    MaxConcurrentInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    65536,
                    65536,
                    security);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (UnauthorizedAccessException exception)
            {
                logger.LogDebug(exception, "Failed to create control pipe instance");
                return;
            }
            catch (IOException exception)
            {
                logger.LogWarning(exception, "Failed to create control pipe instance; retrying");
                try
                {
                    await Task.Delay(150, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                continue;
            }

            await using (pipe.ConfigureAwait(false))
            {
                try
                {
                    await pipe.WaitForConnectionAsync(stoppingToken).ConfigureAwait(false);
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    deadline.CancelAfter(TimeSpan.FromSeconds(15));
                    using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                    using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
                    var content = new StringBuilder();
                    var character = new char[1];
                    while (content.Length <= 65536 && await reader.ReadAsync(character, deadline.Token).ConfigureAwait(false) != 0 && character[0] != '\n')
                    {
                        content.Append(character[0]);
                    }

                    if (content.Length > 65536)
                    {
                        continue;
                    }

                    var request = JsonSerializer.Deserialize<GlobalSpoofRequest>(content.ToString());
                    if (request is not null)
                    {
                        var response = await engine.HandleAsync(request, deadline.Token).ConfigureAwait(false);
                        await writer.WriteLineAsync(JsonSerializer.Serialize(response).AsMemory(), deadline.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception exception) when (exception is IOException or JsonException or OperationCanceledException or ArgumentException)
                {
                    logger.LogDebug(exception, "Control connection ended");
                }
            }
        }
    }
}
