using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace VersionSpoof.Service;

public sealed unsafe partial class EtwProcessMonitor(ILogger<EtwProcessMonitor>? logger = null) : IDisposable
{
    private const string SessionName = "VersionSpoofKernelProcessMonitor";
    private const uint EventTraceRealTimeMode = 0x00000100u;
    private const uint ProcessTraceModeRealTime = 0x00000100u;
    private const uint ProcessTraceModeEventRecord = 0x10000000u;
    private const uint WnodeFlagTracedGuid = 0x00020000u;
    private const uint EventControlCodeEnableProvider = 1u;
    private const uint EventTraceControlStop = 1u;
    private const uint ErrorAlreadyExists = 183u;
    private const byte TraceLevelInformation = 4;
    private const ulong KeywordProcess = 0x10ul;
    private const ushort EventIdProcessStart = 1;
    private const ushort EventIdProcessStop = 2;
    private const ulong InvalidProcessTraceHandle = ulong.MaxValue;
    private const int PropertiesNameBufferBytes = 1024;

    private static readonly Guid KernelProcessProviderGuid = new(
        0x22FB2CD6,
        0x0E7B,
        0x422B,
        0xA0,
        0xC7,
        0x2F,
        0xAD,
        0x1F,
        0xD0,
        0xE7,
        0x16);

    private readonly Lock _sync = new();
    private ulong _sessionHandle;
    private ulong _traceHandle = InvalidProcessTraceHandle;
    private Thread? _traceThread;
    private int _active;
    private bool _started;
    private bool _disposed;

    public bool IsActive => Volatile.Read(ref _active) == 1;

    public event Action<int>? ProcessStarted;

    public event Action<int>? ProcessStopped;

    public bool Start()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return false;
            }

            if (_started)
            {
                return IsActive;
            }

            var bufferSize = sizeof(EventTraceProperties) + PropertiesNameBufferBytes;
            var propertiesBuffer = Marshal.AllocHGlobal(bufferSize);
            nint loggerNamePtr = 0;
            GCHandle selfHandle = default;

            try
            {
                InitializeProperties(propertiesBuffer, (uint)bufferSize);
                var status = StartTraceW(out var sessionHandle, SessionName, propertiesBuffer);
                if (status == ErrorAlreadyExists)
                {
                    InitializeProperties(propertiesBuffer, (uint)bufferSize);
                    _ = ControlTraceW(0ul, SessionName, propertiesBuffer, EventTraceControlStop);
                    InitializeProperties(propertiesBuffer, (uint)bufferSize);
                    status = StartTraceW(out sessionHandle, SessionName, propertiesBuffer);
                }

                if (status != 0u)
                {
                    if (logger?.IsEnabled(LogLevel.Debug) == true)
                    {
                        logger.LogDebug("ETW StartTraceW failed with error {Error}", status);
                    }

                    return false;
                }

                var providerGuid = KernelProcessProviderGuid;
                var enableStatus = EnableTraceEx2(
                    sessionHandle,
                    in providerGuid,
                    EventControlCodeEnableProvider,
                    TraceLevelInformation,
                    KeywordProcess,
                    0ul,
                    0u,
                    0);
                if (enableStatus != 0u)
                {
                    if (logger?.IsEnabled(LogLevel.Debug) == true)
                    {
                        logger.LogDebug("ETW EnableTraceEx2 failed with error {Error}", enableStatus);
                    }

                    InitializeProperties(propertiesBuffer, (uint)bufferSize);
                    _ = ControlTraceW(sessionHandle, SessionName, propertiesBuffer, EventTraceControlStop);
                    return false;
                }

                loggerNamePtr = Marshal.StringToHGlobalUni(SessionName);
                selfHandle = GCHandle.Alloc(this);

                var logfile = new EventTraceLogfile
                {
                    LoggerName = loggerNamePtr,
                    ProcessTraceMode = ProcessTraceModeRealTime | ProcessTraceModeEventRecord,
                    EventRecordCallback = (nint)(delegate* unmanaged[Stdcall]<EventRecord*, void>)&OnEventRecord,
                    Context = GCHandle.ToIntPtr(selfHandle)
                };

                var traceHandle = OpenTraceW(ref logfile);
                if (traceHandle == InvalidProcessTraceHandle)
                {
                    if (logger?.IsEnabled(LogLevel.Debug) == true)
                    {
                        logger.LogDebug("ETW OpenTraceW failed with error {Error}", Marshal.GetLastPInvokeError());
                    }
                    InitializeProperties(propertiesBuffer, (uint)bufferSize);
                    _ = ControlTraceW(sessionHandle, SessionName, propertiesBuffer, EventTraceControlStop);
                    selfHandle.Free();
                    Marshal.FreeHGlobal(loggerNamePtr);
                    return false;
                }

                _sessionHandle = sessionHandle;
                _traceHandle = traceHandle;
                _started = true;
                Volatile.Write(ref _active, 1);

                var capturedTraceHandle = traceHandle;
                var capturedLoggerNamePtr = loggerNamePtr;
                var capturedSelfHandle = selfHandle;

                _traceThread = new Thread(() => RunTraceLoop(capturedTraceHandle, capturedLoggerNamePtr, capturedSelfHandle))
                {
                    IsBackground = true,
                    Name = "VersionSpoof.ETW"
                };
                _traceThread.Start();
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(propertiesBuffer);
            }
        }
    }

    public void Stop()
    {
        ulong sessionHandle;
        ulong traceHandle;
        Thread? thread;

        lock (_sync)
        {
            if (!_started)
            {
                return;
            }

            _started = false;
            Volatile.Write(ref _active, 0);
            sessionHandle = _sessionHandle;
            traceHandle = _traceHandle;
            thread = _traceThread;
            _sessionHandle = 0ul;
            _traceHandle = InvalidProcessTraceHandle;
            _traceThread = null;
        }

        if (sessionHandle != 0ul)
        {
            var bufferSize = sizeof(EventTraceProperties) + PropertiesNameBufferBytes;
            var propertiesBuffer = Marshal.AllocHGlobal(bufferSize);
            try
            {
                InitializeProperties(propertiesBuffer, (uint)bufferSize);
                _ = ControlTraceW(sessionHandle, SessionName, propertiesBuffer, EventTraceControlStop);
            }
            finally
            {
                Marshal.FreeHGlobal(propertiesBuffer);
            }
        }

        if (traceHandle != InvalidProcessTraceHandle)
        {
            _ = CloseTrace(traceHandle);
        }

        if (thread is not null && thread != Thread.CurrentThread)
        {
            _ = thread.Join(TimeSpan.FromSeconds(2));
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Stop();
    }

    private void RunTraceLoop(ulong traceHandle, nint loggerNamePtr, GCHandle selfHandle)
    {
        try
        {
            var handles = traceHandle;
            _ = ProcessTrace(ref handles, 1u, 0, 0);
        }
        finally
        {
            Volatile.Write(ref _active, 0);
            if (selfHandle.IsAllocated)
            {
                selfHandle.Free();
            }

            if (loggerNamePtr != 0)
            {
                Marshal.FreeHGlobal(loggerNamePtr);
            }
        }
    }

    private void DispatchEvent(EventRecord* record)
    {
        if (record is null || record->UserData == 0 || record->UserDataLength < sizeof(uint))
        {
            return;
        }

        if (record->EventHeader.ProviderId != KernelProcessProviderGuid)
        {
            return;
        }

        var eventId = record->EventHeader.EventDescriptor.Id;
        if (eventId is not (EventIdProcessStart or EventIdProcessStop))
        {
            return;
        }

        var pid = *(int*)record->UserData;
        if (pid <= 4)
        {
            return;
        }

        try
        {
            if (eventId == EventIdProcessStart)
            {
                ProcessStarted?.Invoke(pid);
            }
            else
            {
                ProcessStopped?.Invoke(pid);
            }
        }
        catch (Exception exception)
        {
            if (logger?.IsEnabled(LogLevel.Debug) == true)
            {
                logger.LogDebug(exception, "ETW process event handler failed for PID {ProcessId}", pid);
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnEventRecord(EventRecord* record)
    {
        if (record is null || record->UserContext == 0)
        {
            return;
        }

        var handle = GCHandle.FromIntPtr(record->UserContext);
        if (handle.Target is EtwProcessMonitor monitor)
        {
            monitor.DispatchEvent(record);
        }
    }

    private static void InitializeProperties(nint buffer, uint bufferSize)
    {
        new Span<byte>((void*)buffer, (int)bufferSize).Clear();
        var properties = (EventTraceProperties*)buffer;
        properties->Wnode.BufferSize = bufferSize;
        properties->Wnode.Flags = WnodeFlagTracedGuid;
        properties->Wnode.ClientContext = 1u;
        properties->LogFileMode = EventTraceRealTimeMode;
        properties->LoggerNameOffset = (uint)sizeof(EventTraceProperties);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WnodeHeader
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTraceProperties
    {
        public WnodeHeader Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public nint LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTime
    {
        public ushort Year;
        public ushort Month;
        public ushort DayOfWeek;
        public ushort Day;
        public ushort Hour;
        public ushort Minute;
        public ushort Second;
        public ushort Milliseconds;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TimeZoneInformation
    {
        public int Bias;
        public fixed char StandardName[32];
        public SystemTime StandardDate;
        public int StandardBias;
        public fixed char DaylightName[32];
        public SystemTime DaylightDate;
        public int DaylightBias;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTraceHeader
    {
        public ushort Size;
        public ushort FieldTypeFlags;
        public uint Version;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid Guid;
        public uint KernelTime;
        public uint UserTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTrace
    {
        public EventTraceHeader Header;
        public uint InstanceId;
        public uint ParentInstanceId;
        public Guid ParentGuid;
        public nint MofData;
        public uint MofLength;
        public uint ClientContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TraceLogfileHeader
    {
        public uint BufferSize;
        public uint Version;
        public uint ProviderVersion;
        public uint NumberOfProcessors;
        public long EndTime;
        public uint TimerResolution;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint BuffersWritten;
        public Guid LogInstanceGuid;
        public nint LoggerName;
        public nint LogFileName;
        public TimeZoneInformation TimeZone;
        public long BootTime;
        public long PerfFreq;
        public long StartTime;
        public uint ReservedFlags;
        public uint BuffersLost;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTraceLogfile
    {
        public nint LogFileName;
        public nint LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public EventTrace CurrentEvent;
        public TraceLogfileHeader LogfileHeader;
        public nint BufferCallback;
        public uint BufferSize;
        public uint Filled;
        public uint EventsLost;
        public nint EventRecordCallback;
        public uint IsKernelTrace;
        public nint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventDescriptor
    {
        public ushort Id;
        public byte Version;
        public byte Channel;
        public byte Level;
        public byte Opcode;
        public ushort Task;
        public ulong Keyword;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventHeader
    {
        public ushort Size;
        public ushort HeaderType;
        public ushort Flags;
        public ushort EventProperty;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid ProviderId;
        public EventDescriptor EventDescriptor;
        public uint KernelTime;
        public uint UserTime;
        public Guid ActivityId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EtwBufferContext
    {
        public byte ProcessorNumber;
        public byte Alignment;
        public ushort LoggerId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventRecord
    {
        public EventHeader EventHeader;
        public EtwBufferContext BufferContext;
        public ushort ExtendedDataCount;
        public ushort UserDataLength;
        public nint ExtendedData;
        public nint UserData;
        public nint UserContext;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "StartTraceW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint StartTraceW(out ulong sessionHandle, string instanceName, nint properties);

    [LibraryImport("advapi32.dll", EntryPoint = "EnableTraceEx2")]
    private static partial uint EnableTraceEx2(
        ulong traceHandle,
        in Guid providerId,
        uint controlCode,
        byte level,
        ulong matchAnyKeyword,
        ulong matchAllKeyword,
        uint timeout,
        nint enableParameters);

    [LibraryImport("advapi32.dll", EntryPoint = "OpenTraceW", SetLastError = true)]
    private static partial ulong OpenTraceW(ref EventTraceLogfile logfile);

    [LibraryImport("advapi32.dll", EntryPoint = "ProcessTrace")]
    private static partial uint ProcessTrace(ref ulong handleArray, uint handleCount, nint startTime, nint endTime);

    [LibraryImport("advapi32.dll", EntryPoint = "CloseTrace")]
    private static partial uint CloseTrace(ulong traceHandle);

    [LibraryImport("advapi32.dll", EntryPoint = "ControlTraceW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint ControlTraceW(ulong traceHandle, string instanceName, nint properties, uint controlCode);
}
