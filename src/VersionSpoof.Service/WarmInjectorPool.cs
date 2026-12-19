using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Extensions.Logging;
using VersionSpoof.Core.Models;
using VersionSpoof.Infrastructure.Interop;
using VersionSpoof.Infrastructure.Services;

namespace VersionSpoof.Service;

public sealed class WarmInjectorPool(
    NativeProcessController controller,
    ILogger<WarmInjectorPool> logger) : IDisposable
{
    private const uint DefaultLeaseMilliseconds = 30000u;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(2);

    private readonly WorkerSlot _worker64 = new(64);
    private readonly WorkerSlot _worker32 = new(32);

    public bool IsWorker64Ready => _worker64.IsReady;

    public bool IsWorker32Ready => _worker32.IsReady;

    public async Task EnsureStartedAsync(CancellationToken cancellationToken)
    {
        var directory = AppContext.BaseDirectory;
        await Task.WhenAll(
            _worker64.EnsureStartedAsync(directory, logger, cancellationToken),
            _worker32.EnsureStartedAsync(directory, logger, cancellationToken)).ConfigureAwait(false);
    }

    public async Task<int> ExecuteAsync(
        GlobalProcessState target,
        SpoofProfile? profile,
        bool launcherOnly,
        CancellationToken cancellationToken)
    {
        var architecture = controller.DetectArchitecture(target.Path);
        if (architecture is not (32 or 64))
        {
            return 193;
        }

        var directory = AppContext.BaseDirectory;
        var slot = architecture == 64 ? _worker64 : _worker32;
        var request = BuildRequest(target, profile, launcherOnly, architecture, directory);
        NativeWorkerInjectResponse? response;
        try
        {
            response = await slot.SendAsync(request, directory, logger, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 1460;
        }

        if (response is { } reply)
        {
            return (int)reply.Win32Error;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return 1460;
        }

        return await controller.ExecuteAsync(target, profile, cancellationToken, launcherOnly).ConfigureAwait(false);
    }

    public async Task StopWorkersAsync(CancellationToken cancellationToken)
    {
        await Task.WhenAll(
            _worker64.StopAsync(logger, cancellationToken),
            _worker32.StopAsync(logger, cancellationToken)).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _worker64.Dispose();
        _worker32.Dispose();
    }

    private static unsafe NativeWorkerInjectRequest BuildRequest(
        GlobalProcessState target,
        SpoofProfile? profile,
        bool launcherOnly,
        int architecture,
        string directory)
    {
        var isDeactivate = !launcherOnly && profile is null;
        var request = new NativeWorkerInjectRequest
        {
            Size = (uint)sizeof(NativeWorkerInjectRequest),
            Version = GlobalProtocolConstants.WorkerVersion,
            ProcessId = (uint)target.ProcessId,
            Operation = isDeactivate ? GlobalProtocolConstants.WorkerOpDeactivate : GlobalProtocolConstants.WorkerOpApply,
            CreatedFileTime = (ulong)target.Created,
            LeaseMilliseconds = DefaultLeaseMilliseconds,
            Reserved = 0u
        };

        var dllPath = Path.Combine(directory, $"VersionSpoofHook{architecture}.dll");
        NativeLaunchConfig.CopyString(request.DllPath, 520, dllPath);

        if (!isDeactivate)
        {
            var flags = launcherOnly
                ? (uint)(SpoofLayerFlags.MonitorChildrenOnly | SpoofLayerFlags.PropagateToChildren)
                : (uint)((profile!.Flags & ~SpoofLayerFlags.MonitorChildrenOnly) | SpoofLayerFlags.PropagateToChildren);

            request.Config = NativeSpoofConfig.FromProfile(
                profile ?? new SpoofProfile(),
                flags,
                Path.Combine(directory, "VersionSpoofHook64.dll"),
                Path.Combine(directory, "VersionSpoofHook32.dll"),
                Path.Combine(directory, "VersionSpoofHelper64.exe"),
                Path.Combine(directory, "VersionSpoofHelper32.exe"));
        }

        return request;
    }

    private static PipeSecurity CreateWorkerPipeSecurity()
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
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Deny));
        return security;
    }

    private sealed class WorkerSlot(int architecture) : IDisposable
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private Process? _process;
        private NamedPipeServerStream? _pipe;
        private volatile bool _isReady;
        private int _disposed;

        public bool IsReady => Volatile.Read(ref _disposed) == 0 && _isReady;

        public async Task EnsureStartedAsync(string binDirectory, ILogger logger, CancellationToken cancellationToken)
        {
            if (!await TryEnterGateAsync(cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            try
            {
                _ = await EnsureStartedLockedAsync(binDirectory, logger, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                TryReleaseGate();
            }
        }

        public async Task<NativeWorkerInjectResponse?> SendAsync(
            NativeWorkerInjectRequest request,
            string binDirectory,
            ILogger logger,
            CancellationToken cancellationToken)
        {
            if (!await TryEnterGateAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            var protocolStarted = false;
            try
            {
                if (!await EnsureStartedLockedAsync(binDirectory, logger, cancellationToken).ConfigureAwait(false))
                {
                    return null;
                }

                var requestBytes = SerializeRequest(in request);
                var responseBytes = new byte[Marshal.SizeOf<NativeWorkerInjectResponse>()];

                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(RequestTimeout);

                protocolStarted = true;
                await _pipe!.WriteAsync(requestBytes, deadline.Token).ConfigureAwait(false);
                await _pipe.FlushAsync(deadline.Token).ConfigureAwait(false);
                await _pipe.ReadExactlyAsync(responseBytes, deadline.Token).ConfigureAwait(false);

                var response = MemoryMarshal.Read<NativeWorkerInjectResponse>(responseBytes);
                if (response.Size != (uint)responseBytes.Length || response.Version != GlobalProtocolConstants.WorkerVersion)
                {
                    CleanupLocked();
                    return null;
                }

                return response;
            }
            catch (Exception exception) when (exception is IOException or EndOfStreamException or OperationCanceledException or ObjectDisposedException)
            {
                if (logger.IsEnabled(LogLevel.Debug))
                {
                    logger.LogDebug(exception, "Warm injector worker {Architecture} request failed", architecture);
                }

                if (protocolStarted || exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    CleanupLocked();
                }

                return null;
            }
            finally
            {
                TryReleaseGate();
            }
        }

        public async Task StopAsync(ILogger logger, CancellationToken cancellationToken)
        {
            if (!await TryEnterGateAsync(cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            try
            {
                if (_pipe is { IsConnected: true } && _process is { HasExited: false })
                {
                    try
                    {
                        var shutdown = new NativeWorkerInjectRequest
                        {
                            Size = (uint)Marshal.SizeOf<NativeWorkerInjectRequest>(),
                            Version = GlobalProtocolConstants.WorkerVersion,
                            Operation = GlobalProtocolConstants.WorkerOpShutdown
                        };
                        var bytes = SerializeRequest(in shutdown);
                        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        deadline.CancelAfter(ShutdownTimeout);
                        await _pipe.WriteAsync(bytes, deadline.Token).ConfigureAwait(false);
                        await _pipe.FlushAsync(deadline.Token).ConfigureAwait(false);
                        await _process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
                    }
                    catch (Exception exception) when (exception is IOException or OperationCanceledException or InvalidOperationException or ObjectDisposedException)
                    {
                        if (logger.IsEnabled(LogLevel.Debug))
                        {
                            logger.LogDebug(exception, "Warm injector worker {Architecture} graceful shutdown timed out", architecture);
                        }
                    }
                }

                CleanupLocked();
            }
            finally
            {
                TryReleaseGate();
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _isReady = false;
            _gate.Wait();
            try
            {
                CleanupLocked();
            }
            finally
            {
                _gate.Release();
                _gate.Dispose();
            }
        }

        private async Task<bool> TryEnterGateAsync(CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            try
            {
                await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                if (Volatile.Read(ref _disposed) != 0)
                {
                    TryReleaseGate();
                    return false;
                }

                return true;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        private void TryReleaseGate()
        {
            try
            {
                _gate.Release();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private async Task<bool> EnsureStartedLockedAsync(string binDirectory, ILogger logger, CancellationToken cancellationToken)
        {
            if (_isReady && _pipe is { IsConnected: true } && _process is { HasExited: false })
            {
                return true;
            }

            CleanupLocked();

            var helperPath = Path.Combine(binDirectory, $"VersionSpoofHelper{architecture}.exe");
            if (!File.Exists(helperPath))
            {
                return false;
            }

            var pipeName = $"VersionSpoof.Worker.{architecture}.{Guid.NewGuid():N}";
            NamedPipeServerStream? pipe = null;
            Process? process = null;

            try
            {
                pipe = NamedPipeServerStreamAcl.Create(
                    pipeName,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    16384,
                    16384,
                    CreateWorkerPipeSecurity());

                var startInfo = new ProcessStartInfo(helperPath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                startInfo.ArgumentList.Add("--worker");
                startInfo.ArgumentList.Add("--pipe");
                startInfo.ArgumentList.Add($@"\\.\pipe\{pipeName}");

                process = Process.Start(startInfo);
                if (process is null)
                {
                    pipe.Dispose();
                    return false;
                }

                using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                connectCts.CancelAfter(ConnectTimeout);

                var connectTask = pipe.WaitForConnectionAsync(connectCts.Token);
                var exitTask = process.WaitForExitAsync(connectCts.Token);
                var completed = await Task.WhenAny(connectTask, exitTask).ConfigureAwait(false);
                if (completed != connectTask || process.HasExited)
                {
                    await connectCts.CancelAsync().ConfigureAwait(false);
                    DisposeProcess(process);
                    pipe.Dispose();
                    return false;
                }

                await connectTask.ConfigureAwait(false);
                _pipe = pipe;
                _process = process;
                _isReady = true;
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception or OperationCanceledException or InvalidOperationException)
            {
                if (logger.IsEnabled(LogLevel.Debug))
                {
                    logger.LogDebug(exception, "Failed to start warm injector worker {Architecture}", architecture);
                }

                DisposeProcess(process);
                pipe?.Dispose();
                return false;
            }
        }

        private void CleanupLocked()
        {
            _isReady = false;
            var pipe = _pipe;
            var process = _process;
            _pipe = null;
            _process = null;

            pipe?.Dispose();
            DisposeProcess(process);
        }

        private static void DisposeProcess(Process? process)
        {
            if (process is null)
            {
                return;
            }

            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
            {
            }
            finally
            {
                process.Dispose();
            }
        }

        private static byte[] SerializeRequest(in NativeWorkerInjectRequest request)
        {
            var bytes = new byte[Marshal.SizeOf<NativeWorkerInjectRequest>()];
            MemoryMarshal.Write(bytes, in request);
            return bytes;
        }
    }
}
