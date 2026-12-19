using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;
using VersionSpoof.Infrastructure.Interop;

namespace VersionSpoof.Service;

public sealed partial class ProcessBrokerServer(GlobalEngine engine, ILogger<ProcessBrokerServer> logger) : BackgroundService
{
    private const int MaxConcurrentInstances = 8;
    private static readonly TimeSpan RequestDeadline = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var security = CreateBrokerPipeSecurity();
        var listeners = new Task[MaxConcurrentInstances];
        for (var i = 0; i < MaxConcurrentInstances; i++)
        {
            listeners[i] = RunListenerLoopAsync(security, stoppingToken);
        }

        await Task.WhenAll(listeners).ConfigureAwait(false);
    }

    private async Task RunListenerLoopAsync(PipeSecurity security, CancellationToken stoppingToken)
    {
        var requestSize = Marshal.SizeOf<NativeBrokerInjectRequest>();
        var responseSize = Marshal.SizeOf<NativeBrokerInjectResponse>();
        var requestBuffer = new byte[requestSize];
        var responseBuffer = new byte[responseSize];

        while (!stoppingToken.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = NamedPipeServerStreamAcl.Create(
                    GlobalProtocolConstants.BrokerPipeName,
                    PipeDirection.InOut,
                    MaxConcurrentInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    4096,
                    4096,
                    security);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (UnauthorizedAccessException exception)
            {
                logger.LogDebug(exception, "Failed to create broker pipe instance");
                return;
            }
            catch (IOException exception)
            {
                logger.LogWarning(exception, "Failed to create broker pipe instance; retrying");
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
                    deadline.CancelAfter(RequestDeadline);

                    await pipe.ReadExactlyAsync(requestBuffer, deadline.Token).ConfigureAwait(false);
                    var request = MemoryMarshal.Read<NativeBrokerInjectRequest>(requestBuffer);

                    NativeBrokerInjectResponse response;
                    if (request.Size != (uint)requestSize ||
                        request.Version != GlobalProtocolConstants.BrokerVersion ||
                        request.ProcessId <= 4u)
                    {
                        response = new NativeBrokerInjectResponse
                        {
                            Size = (uint)responseSize,
                            Version = GlobalProtocolConstants.BrokerVersion,
                            Win32Error = 87u,
                            AppliedMode = GlobalProtocolConstants.BrokerModeSkip
                        };
                    }
                    else
                    {
                        var hasClientPid = GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var clientProcessId);
                        response = await engine.HandleBrokerRequestAsync(
                            request,
                            hasClientPid ? clientProcessId : 0u,
                            deadline.Token).ConfigureAwait(false);
                    }

                    MemoryMarshal.Write(responseBuffer, in response);
                    await pipe.WriteAsync(responseBuffer, deadline.Token).ConfigureAwait(false);
                    await pipe.FlushAsync(deadline.Token).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or EndOfStreamException or OperationCanceledException or ObjectDisposedException)
                {
                    logger.LogDebug(exception, "Broker connection ended");
                }
            }
        }
    }

    private static PipeSecurity CreateBrokerPipeSecurity()
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Deny));
        return security;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);
}
