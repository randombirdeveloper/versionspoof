using System.Buffers;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VersionSpoof.Core.Models;
using VersionSpoof.Core.Services;
using VersionSpoof.Infrastructure.Interop;
using VersionSpoof.Infrastructure.Services;

namespace VersionSpoof.Service;

public enum ProcessClassification
{
    Skip = 0,
    LauncherOnly = 1,
    FullSpoof = 2
}

public sealed partial class GlobalEngine(
    NativeProcessController controller,
    ILogger<GlobalEngine> logger,
    SharedPolicyPublisher? sharedPolicy = null,
    WarmInjectorPool? injectorPool = null,
    IfeoRegistrationManager? ifeoManager = null,
    EtwProcessMonitor? etwMonitor = null,
    PersistedPolicyStore? persistedPolicy = null) : BackgroundService
{
    private const long HeartbeatIntervalMs = 2000;
    private const long ReconcileIntervalMs = 5000;
    private const long LeaseRenewalIntervalMs = 10000;
    private const long LeaseDurationMs = 30000;
    private const int MaxTransientRetries = 3;
    private const long TransientRetryDelayMs = 1500;
    private const int EnableWarmupTimeoutMs = 2500;

    private static readonly string WindowsDirectoryPrefix =
        Environment.GetFolderPath(Environment.SpecialFolder.Windows) + Path.DirectorySeparatorChar;

    private static readonly string WindowsAppsDirectoryPrefix = ResolveWindowsAppsDirectoryPrefix();

    private static readonly HashSet<string> LauncherExecutableNames = new(
        SharedPolicyPublisher.DefaultLauncherNames,
        StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> ShellLauncherExecutableNames = new(
        SharedPolicyPublisher.ShellLauncherNames,
        StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> AllowedWindowsToolNames = new(
        SharedPolicyPublisher.AllowedWindowsTools,
        StringComparer.OrdinalIgnoreCase);

    private static readonly SearchValues<char> InvalidRulePathChars = SearchValues.Create([.. Path.GetInvalidPathChars(), '*', '?']);
    private static readonly SearchValues<char> InvalidRuleFileNameChars = SearchValues.Create(Path.GetInvalidFileNameChars());

    private static readonly HashSet<string> VersionSpoofBinaries = new(StringComparer.OrdinalIgnoreCase)
    {
        "VersionSpoof.exe",
        "VersionSpoof.Service.exe",
        "VersionSpoofHelper64.exe",
        "VersionSpoofHelper32.exe"
    };

    private readonly Lock _sync = new();
    private readonly Lock _persistenceSync = new();
    private readonly Dictionary<(int, long), GlobalProcessState> _states = [];
    private readonly Dictionary<(int, long), long> _attempts = [];
    private readonly Dictionary<(int, long), long> _renewed = [];
    private readonly Dictionary<(int, long), long> _lastAttempt = [];
    private readonly Dictionary<(int, long), int> _transientRetries = [];
    private readonly SemaphoreSlim _wakeSignal = new(0, 1);
    private readonly Channel<int> _etwStartQueue = Channel.CreateBounded<int>(new BoundedChannelOptions(512)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
        SingleWriter = false
    });
    private GlobalSpoofPolicy? _policy;
    private TaskCompletionSource _scanCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _revision;
    private long _lastPersistedRevision;
    private long _completedScanRevision;
    private long _enabledAt;
    private bool _engineRunning;
    private bool _disposed;

    public GlobalSpoofResponse Handle(GlobalSpoofRequest request)
    {
        GlobalSpoofResponse response;
        long persistenceRevision = 0;
        GlobalSpoofPolicy? policyToSave = null;
        var shouldPersist = false;
        var shouldDelete = false;
        bool? startupAuto = null;

        lock (_sync)
        {
            if (request.Operation == "enable")
            {
                var policy = request.Policy;
                var validator = new ProfileValidator(new PhysicalFileSystem());
                if (policy is null ||
                    policy.ExcludedPaths is null ||
                    policy.ExcludedPaths.Any(path => string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) ||
                    (policy.IfeoTargets is not null && policy.IfeoTargets.Any(name => !IfeoRegistrationManager.IsValidTargetName(name))) ||
                    !IsValidProfile(policy.Profile, validator) ||
                    !AreValidAppRules(policy.AppRules, validator) ||
                    policy.SessionId is <= 0)
                {
                    return Snapshot(87);
                }

                _policy = policy with
                {
                    Profile = policy.Profile.Clone(),
                    ExcludedPaths = [.. policy.ExcludedPaths.Select(NormalizePolicyPath)],
                    IfeoTargets = policy.IfeoTargets is null ? null : [.. policy.IfeoTargets],
                    AppRules = policy.AppRules is null
                        ? null
                        : [.. policy.AppRules.Select(rule => new GlobalAppRule(NormalizePolicyPath(rule.Target), rule.Profile.Clone()))]
                };
                Volatile.Write(ref _enabledAt, DateTime.UtcNow.ToFileTimeUtc());
                _revision++;
                persistenceRevision = _revision;
                shouldPersist = true;

                var baseDir = AppContext.BaseDirectory;
                sharedPolicy?.Publish(_policy, baseDir);
                ifeoManager?.SyncTargets(_policy.IfeoTargets ?? [], Path.Combine(baseDir, "VersionSpoofHelper64.exe"));
                if (_policy.PersistAcrossRestarts)
                {
                    policyToSave = _policy;
                    if (persistedPolicy is { IsDefaultLocation: true })
                    {
                        startupAuto = true;
                    }
                }
                else
                {
                    shouldDelete = true;
                    if (persistedPolicy is { IsDefaultLocation: true })
                    {
                        startupAuto = false;
                    }
                }

                SignalWakeup();
            }
            else if (request.Operation == "disable")
            {
                _policy = null;
                _revision++;
                persistenceRevision = _revision;
                shouldPersist = true;
                shouldDelete = true;
                sharedPolicy?.Disable();
                ifeoManager?.ClearAll();
                if (persistedPolicy is { IsDefaultLocation: true })
                {
                    startupAuto = false;
                }

                SignalWakeup();
            }
            else if (request.Operation != "status")
            {
                return Snapshot(87);
            }

            response = Snapshot();
        }

        if (shouldPersist)
        {
            ApplyPersistence(persistenceRevision, policyToSave, shouldDelete, startupAuto);
        }

        return response;
    }

    public async Task<GlobalSpoofResponse> HandleAsync(GlobalSpoofRequest request, CancellationToken cancellationToken)
    {
        var initial = Handle(request);
        if (request.Operation != "enable" || initial.Error != 0)
        {
            return initial;
        }

        long targetRevision;
        TaskCompletionSource? waiter;
        lock (_sync)
        {
            targetRevision = _revision;
            if (!_engineRunning || _completedScanRevision >= targetRevision)
            {
                return Snapshot();
            }

            waiter = _scanCompleted;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(EnableWarmupTimeoutMs));

        try
        {
            while (waiter is not null)
            {
                await waiter.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
                lock (_sync)
                {
                    if (!_engineRunning || _completedScanRevision >= targetRevision)
                    {
                        break;
                    }

                    waiter = _scanCompleted;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }

        lock (_sync)
        {
            return Snapshot();
        }
    }

    public static bool IsValidAppRuleTarget(string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return false;
        }

        if (target.Length >= GlobalProtocolConstants.AppRuleTargetChars ||
            target.Length <= 4 ||
            target.Length != target.Trim().Length)
        {
            return false;
        }

        if (target.AsSpan().IndexOfAny(InvalidRulePathChars) >= 0)
        {
            return false;
        }

        if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var hasSeparator = target.Contains('\\', StringComparison.Ordinal) || target.Contains('/', StringComparison.Ordinal);
        if (!hasSeparator)
        {
            return target.AsSpan().IndexOfAny(InvalidRuleFileNameChars) < 0;
        }

        if (!Path.IsPathFullyQualified(target))
        {
            return false;
        }

        var fileName = Path.GetFileName(target);
        return fileName.Length > 4 && fileName.AsSpan().IndexOfAny(InvalidRuleFileNameChars) < 0;
    }

    [SuppressMessage("Performance", "CA1822:Mark members as static")]
    public SpoofProfile? ResolveProfileForProcess(string fullPath, GlobalSpoofPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        if (policy.AppRules is { Length: > 0 } rules && !string.IsNullOrWhiteSpace(fullPath))
        {
            var fileName = Path.GetFileName(fullPath);
            foreach (var rule in rules)
            {
                if (rule is null || string.IsNullOrWhiteSpace(rule.Target))
                {
                    continue;
                }

                var isPathRule = rule.Target.Contains('\\', StringComparison.Ordinal) || rule.Target.Contains('/', StringComparison.Ordinal);
                if (isPathRule)
                {
                    var normalizedTarget = rule.Target.Replace('/', '\\');
                    if (string.Equals(fullPath, normalizedTarget, StringComparison.OrdinalIgnoreCase))
                    {
                        return rule.Profile;
                    }
                }
                else if (string.Equals(fileName, rule.Target, StringComparison.OrdinalIgnoreCase))
                {
                    return rule.Profile;
                }
            }
        }

        return policy.OnlyMatchingRules ? null : policy.Profile;
    }

    public ProcessClassification ClassifyProcess(
        string fullPath,
        int sessionId,
        long created,
        GlobalSpoofPolicy policy,
        bool isAlreadyActive,
        bool ignoreIncludeExisting = false,
        GlobalCaptureMode previousCaptureMode = GlobalCaptureMode.Unknown)
    {
        if (sessionId == 0 || (policy.SessionId is not null && sessionId != policy.SessionId))
        {
            return ProcessClassification.Skip;
        }

        if (string.IsNullOrWhiteSpace(fullPath) || IsVersionSpoofBinary(fullPath))
        {
            return ProcessClassification.Skip;
        }

        if (policy.ExcludedPaths.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
        {
            return ProcessClassification.Skip;
        }

        var fileName = Path.GetFileName(fullPath);
        if (LauncherExecutableNames.Contains(fileName))
        {
            return ProcessClassification.LauncherOnly;
        }

        var isAllowedWindowsTool = AllowedWindowsToolNames.Contains(fileName);
        if (fullPath.StartsWith(WindowsDirectoryPrefix, StringComparison.OrdinalIgnoreCase) && !isAllowedWindowsTool)
        {
            return ProcessClassification.Skip;
        }

        if (!string.IsNullOrEmpty(WindowsAppsDirectoryPrefix) &&
            fullPath.StartsWith(WindowsAppsDirectoryPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ProcessClassification.Skip;
        }

        if (isAlreadyActive && previousCaptureMode == GlobalCaptureMode.LauncherOnly)
        {
            return ProcessClassification.LauncherOnly;
        }

        if (!ignoreIncludeExisting && !policy.IncludeExisting && created < Volatile.Read(ref _enabledAt) && !isAlreadyActive)
        {
            return ShellLauncherExecutableNames.Contains(fileName)
                ? ProcessClassification.LauncherOnly
                : ProcessClassification.Skip;
        }

        return ProcessClassification.FullSpoof;
    }

    public Task<NativeBrokerInjectResponse> HandleBrokerRequestAsync(
        NativeBrokerInjectRequest request,
        CancellationToken cancellationToken) =>
        HandleBrokerRequestAsync(request, 0u, cancellationToken);

    public async Task<NativeBrokerInjectResponse> HandleBrokerRequestAsync(
        NativeBrokerInjectRequest request,
        uint clientProcessId,
        CancellationToken cancellationToken)
    {
        GlobalSpoofPolicy? policy;
        long revision;
        lock (_sync)
        {
            policy = _policy;
            revision = _revision;
        }

        if (policy is null || request.DesiredMode == GlobalProtocolConstants.BrokerModeSkip)
        {
            return CreateBrokerResponse(0u, GlobalProtocolConstants.BrokerModeSkip);
        }

        if (clientProcessId <= 4u)
        {
            return CreateBrokerResponse(5u, GlobalProtocolConstants.BrokerModeSkip);
        }

        if (request.CreatedFileTime == 0ul)
        {
            return CreateBrokerResponse(6u, GlobalProtocolConstants.BrokerModeSkip);
        }

        try
        {
            int clientSessionId;
            try
            {
                using var clientProcess = Process.GetProcessById((int)clientProcessId);
                clientSessionId = clientProcess.SessionId;
            }
            catch (Exception exception) when (exception is ArgumentException or Win32Exception or InvalidOperationException or NotSupportedException)
            {
                return CreateBrokerResponse(5u, GlobalProtocolConstants.BrokerModeSkip);
            }

            using var process = Process.GetProcessById((int)request.ProcessId);
            var created = process.StartTime.ToFileTimeUtc();
            if ((ulong)created != request.CreatedFileTime)
            {
                return CreateBrokerResponse(6u, GlobalProtocolConstants.BrokerModeSkip);
            }

            var sessionId = process.SessionId;
            if (clientSessionId != 0 && clientSessionId != sessionId)
            {
                return CreateBrokerResponse(5u, GlobalProtocolConstants.BrokerModeSkip);
            }

            var path = TryGetProcessImagePath(process);
            if (string.IsNullOrWhiteSpace(path))
            {
                return CreateBrokerResponse(0u, GlobalProtocolConstants.BrokerModeSkip);
            }

            var classification = ClassifyProcess(path, sessionId, created, policy, isAlreadyActive: false, ignoreIncludeExisting: true);
            if (classification == ProcessClassification.Skip)
            {
                return CreateBrokerResponse(0u, GlobalProtocolConstants.BrokerModeSkip);
            }

            var launcherOnly = classification == ProcessClassification.LauncherOnly;
            var targetProfile = launcherOnly ? policy.Profile : ResolveProfileForProcess(path, policy);
            if (targetProfile is null)
            {
                return CreateBrokerResponse(0u, GlobalProtocolConstants.BrokerModeSkip);
            }

            var isIfeo = !launcherOnly && IsHelperParentProcess((int)clientProcessId);
            var captureMode = launcherOnly
                ? GlobalCaptureMode.LauncherOnly
                : isIfeo
                    ? GlobalCaptureMode.IfeoPreStart
                    : GlobalCaptureMode.PreStart;

            var key = ((int)request.ProcessId, created);
            var state = new GlobalProcessState(key.Item1, key.Item2, path, 0, false, captureMode);
            var error = await ExecuteTargetAsync(state, targetProfile, launcherOnly, cancellationToken).ConfigureAwait(false);

            var stale = false;
            lock (_sync)
            {
                if (_policy is null || _revision != revision)
                {
                    stale = true;
                }
                else
                {
                    RecordAttemptOutcomeLocked(key, revision, error, eligible: true);

                    _states[key] = state with
                    {
                        Error = error,
                        Active = error == 0,
                        CaptureMode = captureMode
                    };
                }
            }

            if (stale)
            {
                if (error == 0)
                {
                    SignalWakeup();
                }

                return CreateBrokerResponse(0u, GlobalProtocolConstants.BrokerModeSkip);
            }

            var appliedMode = error == 0
                ? launcherOnly
                    ? GlobalProtocolConstants.BrokerModeLauncherOnly
                    : GlobalProtocolConstants.BrokerModeFullSpoof
                : GlobalProtocolConstants.BrokerModeSkip;
            return CreateBrokerResponse((uint)error, appliedMode);
        }
        catch (Exception exception) when (exception is ArgumentException or Win32Exception or InvalidOperationException or NotSupportedException or IOException)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug(exception, "Broker request failed for PID {ProcessId}", request.ProcessId);
            }

            return CreateBrokerResponse(1168u, GlobalProtocolConstants.BrokerModeSkip);
        }
    }

    public override void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
        }

        _wakeSignal.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        lock (_sync)
        {
            _engineRunning = true;
        }

        Task? etwConsumerTask = null;
        Task? heartbeatTask = null;

        try
        {
            try
            {
                _ = StaleServiceCleanup.CleanUnlockedSiblings();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogDebug(exception, "Stale service cleanup skipped");
            }

            var restored = persistedPolicy?.TryLoad();
            if (restored is { PersistAcrossRestarts: true })
            {
                _ = Handle(new("enable", restored));
            }

            if (etwMonitor is not null)
            {
                etwMonitor.ProcessStarted += OnEtwProcessStarted;
                etwMonitor.ProcessStopped += OnEtwProcessStopped;
                _ = etwMonitor.Start();
                etwConsumerTask = ProcessEtwStartsAsync(stoppingToken);
            }

            heartbeatTask = RunHeartbeatLoopAsync(stoppingToken);
            long lastScannedRevision = -1;
            long lastReconcileTick = 0;

            while (!stoppingToken.IsCancellationRequested)
            {
                bool enabled;
                long currentRevision;
                lock (_sync)
                {
                    enabled = _policy is not null;
                    currentRevision = _revision;
                }

                if (enabled && injectorPool is not null && (!injectorPool.IsWorker64Ready || !injectorPool.IsWorker32Ready))
                {
                    await injectorPool.EnsureStartedAsync(stoppingToken).ConfigureAwait(false);
                }

                var now = Environment.TickCount64;
                var revisionChanged = currentRevision != lastScannedRevision;
                if (revisionChanged || now - lastReconcileTick >= ReconcileIntervalMs)
                {
                    await ScanAsync(stoppingToken).ConfigureAwait(false);
                    lastScannedRevision = currentRevision;
                    lastReconcileTick = Environment.TickCount64;

                    bool shouldStopWorkers;
                    lock (_sync)
                    {
                        _completedScanRevision = Math.Max(_completedScanRevision, currentRevision);
                        SignalScanCompletedLocked();
                        shouldStopWorkers = _policy is null && !_states.Values.Any(state => state.Active);
                    }

                    if (shouldStopWorkers && injectorPool is not null)
                    {
                        await injectorPool.StopWorkersAsync(stoppingToken).ConfigureAwait(false);
                    }
                }

                await _wakeSignal.WaitAsync(TimeSpan.FromMilliseconds(HeartbeatIntervalMs), stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            lock (_sync)
            {
                _engineRunning = false;
                SignalScanCompletedLocked();
            }

            if (heartbeatTask is not null)
            {
                try
                {
                    await heartbeatTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }

            if (etwMonitor is not null)
            {
                etwMonitor.ProcessStarted -= OnEtwProcessStarted;
                etwMonitor.ProcessStopped -= OnEtwProcessStopped;
                etwMonitor.Stop();
            }

            _etwStartQueue.Writer.TryComplete();
            if (etwConsumerTask is not null)
            {
                try
                {
                    await etwConsumerTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }

            sharedPolicy?.Disable();
            ifeoManager?.ClearAll();

            GlobalProcessState[] active;
            lock (_sync)
            {
                active = _states.Values.Where(state => state.Active).ToArray();
            }

            foreach (var state in active)
            {
                await ExecuteTargetAsync(state, null, false, CancellationToken.None).ConfigureAwait(false);
            }

            if (injectorPool is not null)
            {
                await injectorPool.StopWorkersAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private GlobalSpoofResponse Snapshot(int error = 0)
    {
        var now = Environment.TickCount64;
        var states = _states.Select(pair => pair.Value with
        {
            Active = pair.Value.Active && _renewed.TryGetValue(pair.Key, out var renewed) && now - renewed < LeaseDurationMs
        }).ToArray();

        var activeLauncherHooks = states.Count(state => state.Active && state.CaptureMode == GlobalCaptureMode.LauncherOnly);
        var telemetry = new GlobalEngineTelemetry(
            sharedPolicy?.IsActive ?? false,
            etwMonitor?.IsActive ?? false,
            injectorPool?.IsWorker64Ready ?? false,
            injectorPool?.IsWorker32Ready ?? false,
            activeLauncherHooks,
            ifeoManager?.RegisteredCount ?? 0,
            _policy?.AppRules?.Length ?? 0,
            _policy?.PersistAcrossRestarts ?? false);

        return new(new(_policy is not null, states, telemetry), error);
    }

    private async Task RunHeartbeatLoopAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(HeartbeatIntervalMs), stoppingToken).ConfigureAwait(false);
            bool enabled;
            lock (_sync)
            {
                enabled = _policy is not null;
            }

            if (enabled)
            {
                sharedPolicy?.UpdateHeartbeat();
            }
        }
    }

    private void SignalScanCompletedLocked()
    {
        _scanCompleted.TrySetResult();
        _scanCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private void OnEtwProcessStarted(int pid)
    {
        _ = _etwStartQueue.Writer.TryWrite(pid);
    }

    private void OnEtwProcessStopped(int pid)
    {
        lock (_sync)
        {
            var stoppedKeys = _states.Keys.Where(key => key.Item1 == pid).ToArray();
            foreach (var key in stoppedKeys)
            {
                RemoveProcessTrackingLocked(key);
            }
        }
    }

    private async Task ProcessEtwStartsAsync(CancellationToken stoppingToken)
    {
        await foreach (var pid in _etwStartQueue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            await InspectEtwProcessAsync(pid, stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task InspectEtwProcessAsync(int pid, CancellationToken cancellationToken)
    {
        GlobalSpoofPolicy? policy;
        long revision;
        lock (_sync)
        {
            policy = _policy;
            revision = _revision;
        }

        if (policy is null)
        {
            return;
        }

        try
        {
            await Task.Delay(35, cancellationToken).ConfigureAwait(false);
            using var process = Process.GetProcessById(pid);
            var key = (process.Id, process.StartTime.ToFileTimeUtc());
            GlobalProcessState? previous;
            lock (_sync)
            {
                policy = _policy;
                revision = _revision;
                if (policy is null)
                {
                    return;
                }

                _states.TryGetValue(key, out previous);
                if (ShouldSkipProcessAttemptLocked(key, revision, previous))
                {
                    return;
                }
            }

            var path = TryGetProcessImagePath(process);
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            var classification = ClassifyProcess(
                path,
                process.SessionId,
                key.Item2,
                policy,
                previous?.Active == true,
                ignoreIncludeExisting: true,
                previousCaptureMode: previous?.CaptureMode ?? GlobalCaptureMode.Unknown);
            if (classification == ProcessClassification.Skip)
            {
                return;
            }

            var launcherOnly = classification == ProcessClassification.LauncherOnly;
            var targetProfile = launcherOnly ? policy.Profile : ResolveProfileForProcess(path, policy);
            if (targetProfile is null)
            {
                return;
            }

            var captureMode = launcherOnly
                ? GlobalCaptureMode.LauncherOnly
                : previous is { CaptureMode: not GlobalCaptureMode.Unknown }
                    ? previous.CaptureMode
                    : GlobalCaptureMode.EtwFallback;

            var state = previous ?? new GlobalProcessState(key.Id, key.Item2, path, 0, false, captureMode);
            var error = await ExecuteTargetAsync(state, targetProfile, launcherOnly, cancellationToken).ConfigureAwait(false);

            var shouldWake = false;
            lock (_sync)
            {
                if (_policy is null || _revision != revision)
                {
                    shouldWake = error == 0;
                }
                else
                {
                    RecordAttemptOutcomeLocked(key, revision, error, eligible: true);

                    _states[key] = state with
                    {
                        Error = error,
                        Active = error == 0 || state.Active,
                        CaptureMode = captureMode
                    };
                }
            }

            if (shouldWake)
            {
                SignalWakeup();
            }
        }
        catch (Exception exception) when (exception is ArgumentException or Win32Exception or InvalidOperationException or NotSupportedException or IOException)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug(exception, "ETW process inspection failed for PID {ProcessId}", pid);
            }
        }
    }

    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        var alive = new ConcurrentDictionary<(int, long), byte>();
        HashSet<int> active;
        lock (_sync)
        {
            active = _states.Values.Where(state => state.Active).Select(state => state.ProcessId).ToHashSet();
        }

        await Parallel.ForEachAsync(
            Process.GetProcesses().OrderBy(process => active.Contains(process.Id) ? 0 : 1),
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken },
            async (process, processCancellation) =>
            {
                using (process)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    try
                    {
                        var key = (process.Id, process.StartTime.ToFileTimeUtc());
                        alive.TryAdd(key, 0);

                        GlobalSpoofPolicy? policy;
                        GlobalProcessState? previous;
                        long revision;
                        lock (_sync)
                        {
                            policy = _policy;
                            revision = _revision;
                            _states.TryGetValue(key, out previous);
                            if (ShouldSkipProcessAttemptLocked(key, revision, previous))
                            {
                                return;
                            }
                        }

                        if (policy is null && previous?.Active != true)
                        {
                            return;
                        }

                        var path = TryGetProcessImagePath(process);
                        if (string.IsNullOrWhiteSpace(path))
                        {
                            return;
                        }

                        var classification = policy is null
                            ? ProcessClassification.Skip
                            : ClassifyProcess(
                                path,
                                process.SessionId,
                                key.Item2,
                                policy,
                                previous?.Active == true,
                                previousCaptureMode: previous?.CaptureMode ?? GlobalCaptureMode.Unknown);
                        var launcherOnly = classification == ProcessClassification.LauncherOnly;
                        var targetProfile = classification switch
                        {
                            ProcessClassification.LauncherOnly => policy!.Profile,
                            ProcessClassification.FullSpoof => ResolveProfileForProcess(path, policy!),
                            _ => null
                        };
                        var eligible = targetProfile is not null;
                        if (!eligible && previous?.Active != true)
                        {
                            return;
                        }

                        var captureMode = launcherOnly
                            ? GlobalCaptureMode.LauncherOnly
                            : previous is { CaptureMode: not GlobalCaptureMode.Unknown }
                                ? previous.CaptureMode
                                : GlobalCaptureMode.ExistingScan;

                        var state = previous ?? new GlobalProcessState(key.Id, key.Item2, path, 0, false, captureMode);
                        var error = await ExecuteTargetAsync(
                            state,
                            eligible ? targetProfile : null,
                            eligible && launcherOnly,
                            processCancellation).ConfigureAwait(false);

                        lock (_sync)
                        {
                            RecordAttemptOutcomeLocked(key, revision, error, eligible);

                            _states[key] = state with
                            {
                                Error = error,
                                Active = error == 0 ? eligible : state.Active,
                                CaptureMode = eligible ? captureMode : state.CaptureMode
                            };
                        }
                    }
                    catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or NotSupportedException or IOException)
                    {
                        logger.LogDebug(exception, "Process inspection failed");
                    }
                }
            }).ConfigureAwait(false);

        lock (_sync)
        {
            foreach (var key in _states.Keys.Where(key => !alive.ContainsKey(key)).ToArray())
            {
                RemoveProcessTrackingLocked(key);
            }
        }
    }

    private bool ShouldSkipProcessAttemptLocked((int, long) key, long revision, GlobalProcessState? previous)
    {
        if (_attempts.GetValueOrDefault(key, -1) != revision)
        {
            return false;
        }

        var elapsedMs = Environment.TickCount64 - _lastAttempt.GetValueOrDefault(key);
        if (previous?.Active == true)
        {
            return elapsedMs < LeaseRenewalIntervalMs;
        }

        var canRetryTransient = previous is { Error: not 0 } &&
            IsTransientError(previous.Error) &&
            _transientRetries.GetValueOrDefault(key) < MaxTransientRetries &&
            elapsedMs >= TransientRetryDelayMs;
        return !canRetryTransient;
    }

    private void RecordAttemptOutcomeLocked((int, long) key, long revision, int error, bool eligible)
    {
        _attempts[key] = revision;
        _lastAttempt[key] = Environment.TickCount64;
        if (error == 0)
        {
            _transientRetries.Remove(key);
            if (eligible)
            {
                _renewed[key] = Environment.TickCount64;
            }
        }
        else if (IsTransientError(error))
        {
            _transientRetries[key] = _transientRetries.GetValueOrDefault(key) + 1;
        }
    }

    private void RemoveProcessTrackingLocked((int, long) key)
    {
        _states.Remove(key);
        _attempts.Remove(key);
        _renewed.Remove(key);
        _lastAttempt.Remove(key);
        _transientRetries.Remove(key);
    }

    private static bool IsTransientError(int error) => error is 24 or 299 or 1460 or 231;

    private Task<int> ExecuteTargetAsync(
        GlobalProcessState target,
        SpoofProfile? profile,
        bool launcherOnly,
        CancellationToken cancellationToken) =>
        injectorPool is not null
            ? injectorPool.ExecuteAsync(target, profile, launcherOnly, cancellationToken)
            : controller.ExecuteAsync(target, profile, cancellationToken, launcherOnly);

    private void SignalWakeup()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            if (_wakeSignal.CurrentCount == 0)
            {
                _wakeSignal.Release();
            }
        }
        catch (Exception exception) when (exception is SemaphoreFullException or ObjectDisposedException)
        {
        }
    }

    private void ApplyPersistence(long revision, GlobalSpoofPolicy? policyToSave, bool shouldDelete, bool? startupAuto)
    {
        lock (_persistenceSync)
        {
            if (revision <= _lastPersistedRevision)
            {
                return;
            }

            _lastPersistedRevision = revision;
            if (policyToSave is not null)
            {
                TrySavePersistedPolicy(policyToSave);
            }
            else if (shouldDelete)
            {
                persistedPolicy?.Delete();
            }

            if (startupAuto is { } auto)
            {
                PersistedPolicyStore.TryConfigureServiceStartup(auto);
            }
        }
    }

    private static string NormalizePolicyPath(string path) => path.Replace('/', '\\');

    private void TrySavePersistedPolicy(GlobalSpoofPolicy policy)
    {
        if (persistedPolicy is null)
        {
            return;
        }

        try
        {
            persistedPolicy.Save(policy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(exception, "Failed to persist global spoof policy");
        }
    }

    private static bool IsValidProfile(SpoofProfile? profile, ProfileValidator validator) =>
        profile is not null &&
        !HasInvalidProfileText(profile) &&
        ((uint)profile.Flags & ~31u) == 0 &&
        validator.Validate(profile, false).IsValid &&
        profile.Build <= 65535;

    private static bool AreValidAppRules(GlobalAppRule[]? rules, ProfileValidator validator)
    {
        if (rules is null)
        {
            return true;
        }

        if (rules.Length > GlobalProtocolConstants.MaxAppRules)
        {
            return false;
        }

        foreach (var rule in rules)
        {
            if (rule is null ||
                !IsValidAppRuleTarget(rule.Target) ||
                !IsValidProfile(rule.Profile, validator))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasInvalidProfileText(SpoofProfile profile)
    {
        string[] values =
        [
            profile.DisplayVersion,
            profile.ReleaseId,
            profile.ProductName,
            profile.EditionId,
            profile.ExtraSystemFiles
        ];
        return values.Any(value => value is null || value.Contains('\0'));
    }

    private static string ResolveWindowsAppsDirectoryPrefix()
    {
        var programFiles = Environment.GetEnvironmentVariable("ProgramW6432");
        if (string.IsNullOrWhiteSpace(programFiles))
        {
            programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        }

        if (string.IsNullOrWhiteSpace(programFiles))
        {
            return string.Empty;
        }

        return Path.Combine(
            programFiles.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            "WindowsApps") + Path.DirectorySeparatorChar;
    }

    private static bool IsVersionSpoofBinary(string fullPath)
    {
        if (fullPath.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var fileName = Path.GetFileName(fullPath);
        return VersionSpoofBinaries.Contains(fileName) ||
            string.Equals(Path.GetFileNameWithoutExtension(fullPath), "VersionSpoof", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHelperParentProcess(int parentPid)
    {
        try
        {
            using var parent = Process.GetProcessById(parentPid);
            var parentPath = TryGetProcessImagePath(parent);
            return !string.IsNullOrWhiteSpace(parentPath) &&
                string.Equals(Path.GetFileName(parentPath), "VersionSpoofHelper64.exe", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return false;
        }
    }

    private static unsafe string? TryGetProcessImagePath(Process process)
    {
        try
        {
            var length = 1024u;
            var buffer = stackalloc char[(int)length];
            if (QueryFullProcessImageNameW(process.Handle, 0u, buffer, ref length) && length > 0u)
            {
                return new string(buffer, 0, (int)length);
            }
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or NotSupportedException)
        {
        }

        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static NativeBrokerInjectResponse CreateBrokerResponse(uint win32Error, uint appliedMode) => new()
    {
        Size = (uint)Marshal.SizeOf<NativeBrokerInjectResponse>(),
        Version = GlobalProtocolConstants.BrokerVersion,
        Win32Error = win32Error,
        AppliedMode = appliedMode
    };

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageNameW(
        nint hProcess,
        uint dwFlags,
        char* lpExeName,
        ref uint lpdwSize);
}
