#include "ProcessInjector.hpp"
#include "GlobalPolicyShared.hpp"

namespace {

struct HelperArgs {
    DWORD pid;
    wchar_t dllPath[520];
    bool hasConfig;
    vspoof::SpoofConfig config;
    vspoof::HookOperation operation;
    unsigned long long created;
    bool workerMode;
    wchar_t pipeName[260];
    uint32_t leaseMilliseconds;
};

template <typename T>
struct HeapBuffer {
    T* ptr;

    explicit HeapBuffer(size_t count) noexcept
        : ptr(nullptr)
    {
        if (count > 0u && count <= (static_cast<size_t>(-1) / sizeof(T)))
        {
            ptr = static_cast<T*>(HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, count * sizeof(T)));
        }
    }

    ~HeapBuffer() noexcept
    {
        if (ptr)
        {
            HeapFree(GetProcessHeap(), 0u, ptr);
            ptr = nullptr;
        }
    }

    HeapBuffer(const HeapBuffer&) = delete;
    HeapBuffer& operator=(const HeapBuffer&) = delete;
};

bool NextToken(LPCWSTR& cursor, wchar_t* outBuf, size_t outCap) noexcept
{
    if (!cursor || !outBuf || outCap == 0)
        return false;

    while (*cursor == L' ' || *cursor == L'\t')
        ++cursor;

    if (*cursor == L'\0')
        return false;

    size_t len = 0;
    bool inQuotes = false;

    while (*cursor != L'\0')
    {
        if (*cursor == L'"')
        {
            inQuotes = !inQuotes;
            ++cursor;
            continue;
        }
        if (!inQuotes && (*cursor == L' ' || *cursor == L'\t'))
            break;

        if (len + 1 >= outCap)
            return false;
        outBuf[len++] = *cursor;
        ++cursor;
    }

    outBuf[len] = L'\0';
    return true;
}

bool TryExtractIfeoRemainder(LPCWSTR cmdLine, LPCWSTR& outRemainder) noexcept
{
    outRemainder = nullptr;
    if (!cmdLine)
        return false;

    LPCWSTR p = cmdLine;
    while (*p == L' ' || *p == L'\t')
        ++p;

    if (*p == L'\0')
        return false;

    if (*p == L'"')
    {
        ++p;
        while (*p != L'\0' && *p != L'"')
            ++p;
        if (*p == L'"')
            ++p;
    }
    else
    {
        while (*p != L'\0' && *p != L' ' && *p != L'\t')
            ++p;
    }

    while (*p == L' ' || *p == L'\t')
        ++p;

    static constexpr wchar_t kFlag[] = L"--ifeo-launch";
    static constexpr size_t kFlagLen = 13u;
    if (wcsnlen(p, kFlagLen + 1u) < kFlagLen)
        return false;
    if (!vspoof::StringUtils::AsciiEqualsIW(p, kFlag, kFlagLen))
        return false;
    if (p[kFlagLen] != L'\0' && p[kFlagLen] != L' ' && p[kFlagLen] != L'\t')
        return false;

    p += kFlagLen;
    while (*p == L' ' || *p == L'\t')
        ++p;

    outRemainder = p;
    return true;
}

bool ReadExact(HANDLE hPipe, void* buffer, size_t size) noexcept
{
    auto* dst = static_cast<uint8_t*>(buffer);
    size_t offset = 0u;
    while (offset < size)
    {
        DWORD chunk = 0u;
        const DWORD toRead = static_cast<DWORD>(size - offset);
        if (!ReadFile(hPipe, dst + offset, toRead, &chunk, nullptr) || chunk == 0u)
            return false;
        offset += chunk;
    }
    return true;
}

bool WriteExact(HANDLE hPipe, const void* buffer, size_t size) noexcept
{
    const auto* src = static_cast<const uint8_t*>(buffer);
    size_t offset = 0u;
    while (offset < size)
    {
        DWORD chunk = 0u;
        const DWORD toWrite = static_cast<DWORD>(size - offset);
        if (!WriteFile(hPipe, src + offset, toWrite, &chunk, nullptr) || chunk == 0u)
            return false;
        offset += chunk;
    }
    return true;
}

int RunWarmWorker(LPCWSTR pipeName) noexcept
{
    if (!pipeName || !*pipeName)
        return ERROR_INVALID_PARAMETER;

    wchar_t fullPipeName[520] = {};
    static constexpr wchar_t kPipePrefix[] = L"\\\\.\\pipe\\";
    static constexpr size_t kPipePrefixLen = 9u;
    const size_t nameLen = wcsnlen(pipeName, ARRAYSIZE(fullPipeName));
    if (nameLen == 0u || nameLen >= ARRAYSIZE(fullPipeName))
        return ERROR_INVALID_PARAMETER;

    if (nameLen >= kPipePrefixLen && vspoof::StringUtils::AsciiEqualsIW(pipeName, kPipePrefix, kPipePrefixLen))
    {
        vspoof::StringUtils::CopyWideTruncated(fullPipeName, ARRAYSIZE(fullPipeName), pipeName);
    }
    else
    {
        const int written = swprintf(fullPipeName, ARRAYSIZE(fullPipeName), L"%ls%ls", kPipePrefix, pipeName);
        if (written <= 0 || static_cast<size_t>(written) >= ARRAYSIZE(fullPipeName))
            return ERROR_INVALID_PARAMETER;
    }

    const ULONGLONG deadline = GetTickCount64() + 3000ull;
    HANDLE hPipe = INVALID_HANDLE_VALUE;
    for (;;)
    {
        hPipe = CreateFileW(
            fullPipeName,
            GENERIC_READ | GENERIC_WRITE,
            0u,
            nullptr,
            OPEN_EXISTING,
            0u,
            nullptr
        );
        if (hPipe != INVALID_HANDLE_VALUE)
            break;

        const DWORD err = GetLastError();
        const ULONGLONG now = GetTickCount64();
        if (now >= deadline)
            return err ? static_cast<int>(err) : ERROR_PIPE_NOT_CONNECTED;

        const DWORD remaining = static_cast<DWORD>(deadline - now);
        if (err == ERROR_PIPE_BUSY)
        {
            WaitNamedPipeW(fullPipeName, remaining > 200u ? 200u : remaining);
        }
        else if (err == ERROR_FILE_NOT_FOUND)
        {
            Sleep(remaining > 25u ? 25u : remaining);
        }
        else
        {
            return err ? static_cast<int>(err) : ERROR_ACCESS_DENIED;
        }
    }

    DWORD pipeMode = PIPE_READMODE_BYTE;
    SetNamedPipeHandleState(hPipe, &pipeMode, nullptr, nullptr);

    HeapBuffer<vspoof::WorkerInjectRequest> reqBuf(1u);
    if (!reqBuf.ptr)
    {
        CloseHandle(hPipe);
        return ERROR_OUTOFMEMORY;
    }

    for (;;)
    {
        std::memset(reqBuf.ptr, 0, sizeof(vspoof::WorkerInjectRequest));
        if (!ReadExact(hPipe, reqBuf.ptr, sizeof(vspoof::WorkerInjectRequest)))
            break;

        auto& req = *reqBuf.ptr;
        vspoof::WorkerInjectResponse resp = {};
        resp.size = sizeof(resp);
        resp.version = vspoof::kWorkerProtocolVersion;
        resp.win32Error = ERROR_SUCCESS;
        resp.active = 0u;

        if (req.size != sizeof(req) || req.version != vspoof::kWorkerProtocolVersion)
        {
            resp.win32Error = ERROR_REVISION_MISMATCH;
            if (!WriteExact(hPipe, &resp, sizeof(resp)))
                break;
            continue;
        }

        const auto op = static_cast<vspoof::HookOperation>(req.operation);
        if (op == vspoof::HookOperation::ShutdownWorker)
        {
            resp.win32Error = ERROR_SUCCESS;
            WriteExact(hPipe, &resp, sizeof(resp));
            FlushFileBuffers(hPipe);
            break;
        }

        req.dllPath[ARRAYSIZE(req.dllPath) - 1u] = L'\0';
        if (req.processId == 0u || req.dllPath[0] == L'\0')
        {
            resp.win32Error = ERROR_INVALID_PARAMETER;
            if (!WriteExact(hPipe, &resp, sizeof(resp)))
                break;
            continue;
        }

        if (op == vspoof::HookOperation::Apply)
        {
            if (!vspoof::ValidateControlConfig(req.config))
            {
                resp.win32Error = ERROR_INVALID_PARAMETER;
                if (!WriteExact(hPipe, &resp, sizeof(resp)))
                    break;
                continue;
            }
        }
        else if (op != vspoof::HookOperation::Query && op != vspoof::HookOperation::Deactivate)
        {
            resp.win32Error = ERROR_INVALID_FUNCTION;
            if (!WriteExact(hPipe, &resp, sizeof(resp)))
                break;
            continue;
        }

        HANDLE hProcess = OpenProcess(
            PROCESS_CREATE_THREAD |
            PROCESS_QUERY_INFORMATION |
            PROCESS_VM_OPERATION |
            PROCESS_VM_WRITE |
            PROCESS_VM_READ,
            FALSE,
            req.processId
        );
        if (!hProcess)
        {
            const DWORD err = GetLastError();
            resp.win32Error = err ? err : ERROR_ACCESS_DENIED;
            if (!WriteExact(hPipe, &resp, sizeof(resp)))
                break;
            continue;
        }

        if (req.createdFileTime != 0ull)
        {
            uint64_t actualCreated = 0ull;
            if (!vspoof::ProcessInjector::QueryProcessCreatedTime(hProcess, actualCreated) ||
                actualCreated != req.createdFileTime)
            {
                CloseHandle(hProcess);
                resp.win32Error = ERROR_INVALID_HANDLE;
                if (!WriteExact(hPipe, &resp, sizeof(resp)))
                    break;
                continue;
            }
        }

        if (op == vspoof::HookOperation::Apply)
        {
            DWORD mitigationErr = ERROR_SUCCESS;
            if (vspoof::ProcessInjector::IsMitigationBlocked(hProcess, mitigationErr))
            {
                resp.win32Error = mitigationErr;
            }
            else
            {
                DWORD injectErr = ERROR_SUCCESS;
                const bool ok = vspoof::ProcessInjector::InjectDllSameArch(
                    hProcess,
                    req.dllPath,
                    &injectErr,
                    &req.config,
                    req.leaseMilliseconds
                );
                resp.win32Error = ok ? ERROR_SUCCESS : (injectErr ? injectErr : ERROR_GEN_FAILURE);
                resp.active = ok ? 1u : 0u;
            }
        }
        else
        {
            vspoof::HookControlRequest ctrl = {};
            ctrl.size = sizeof(ctrl);
            ctrl.version = 1u;
            ctrl.operation = op;
            const DWORD ctrlErr = vspoof::ExecuteRemoteControl(hProcess, req.dllPath, ctrl);
            resp.win32Error = ctrlErr;
            resp.active = (ctrlErr == ERROR_SUCCESS) ? ctrl.active : 0u;
        }

        CloseHandle(hProcess);

        if (!WriteExact(hPipe, &resp, sizeof(resp)))
            break;
    }

    CloseHandle(hPipe);
    return 0;
}

int RunIfeoLauncher(LPCWSTR remainder) noexcept
{
    if (!remainder || !*remainder)
        return ERROR_INVALID_PARAMETER;

    static constexpr size_t kMaxCmdLineCch = 32767u;
    const size_t remLen = wcsnlen(remainder, kMaxCmdLineCch + 1u);
    if (remLen == 0u || remLen > kMaxCmdLineCch)
        return ERROR_INVALID_PARAMETER;

    HeapBuffer<wchar_t> mutableRemainder(remLen + 1u);
    if (!mutableRemainder.ptr)
        return ERROR_OUTOFMEMORY;
    std::memcpy(mutableRemainder.ptr, remainder, (remLen + 1u) * sizeof(wchar_t));

    STARTUPINFOW si = {};
    si.cb = sizeof(si);
    PROCESS_INFORMATION pi = {};

    if (!CreateProcessW(
            nullptr,
            mutableRemainder.ptr,
            nullptr,
            nullptr,
            FALSE,
            CREATE_SUSPENDED | DEBUG_ONLY_THIS_PROCESS,
            nullptr,
            nullptr,
            &si,
            &pi))
    {
        const DWORD err = GetLastError();
        return err ? static_cast<int>(err) : 1;
    }

    DebugSetProcessKillOnExit(FALSE);
    DebugActiveProcessStop(pi.dwProcessId);

    HeapBuffer<vspoof::GlobalSharedPolicy> policyBuf(1u);
    if (policyBuf.ptr && vspoof::GlobalPolicyReader::TryReadActive(*policyBuf.ptr))
    {
        const auto& policy = *policyBuf.ptr;
        uint64_t createdTime = 0ull;
        vspoof::ProcessInjector::QueryProcessCreatedTime(pi.hProcess, createdTime);

        DWORD brokerErr = ERROR_SUCCESS;
        const bool brokerOk = vspoof::ProcessInjector::SendBrokerInjectRequest(
            pi.dwProcessId,
            GetCurrentProcessId(),
            createdTime,
            vspoof::BrokerMode::FullSpoof,
            1500u,
            &brokerErr
        );

        if (!brokerOk)
        {
            const uint32_t targetArch = vspoof::ProcessInjector::DetectProcessArchitecture(pi.hProcess);
            if (targetArch == 64u || targetArch == 32u)
            {
                DWORD targetSession = 0u;
                const bool sessionAllowed =
                    ProcessIdToSessionId(pi.dwProcessId, &targetSession) &&
                    targetSession != 0u &&
                    (policy.targetSessionId <= 0 || static_cast<int32_t>(targetSession) == policy.targetSessionId);
                wchar_t targetPath[1024] = {};
                DWORD mitigationErr = ERROR_SUCCESS;
                if (sessionAllowed &&
                    vspoof::ProcessInjector::QueryProcessImagePath(pi.hProcess, targetPath, ARRAYSIZE(targetPath)) &&
                    !vspoof::GlobalPolicyReader::IsVersionSpoofBinary(policy, targetPath) &&
                    !vspoof::GlobalPolicyReader::IsExcludedPath(policy, targetPath) &&
                    !vspoof::ProcessInjector::IsMitigationBlocked(pi.hProcess, mitigationErr) &&
                    !vspoof::ProcessInjector::IsSandboxedProcess(pi.hProcess))
                {
                    vspoof::SpoofConfig childCfg = {};
                    bool shouldInject = false;
                    if (vspoof::GlobalPolicyReader::IsLauncherExecutable(policy, targetPath))
                    {
                        childCfg = policy.config;
                        childCfg.active = true;
                        childCfg.flags = static_cast<uint32_t>(
                            vspoof::SpoofFlags::MonitorChildrenOnly | vspoof::SpoofFlags::PropagateToChildren
                        );
                        shouldInject = true;
                    }
                    else if (!vspoof::GlobalPolicyReader::IsInWindowsDirectory(targetPath) ||
                             vspoof::GlobalPolicyReader::IsAllowedWindowsTool(targetPath))
                    {
                        if (vspoof::GlobalPolicyReader::ResolveProfileForPath(policy, targetPath, childCfg))
                        {
                            if (childCfg.hook64Path[0] == L'\0')
                                vspoof::StringUtils::CopyWideTruncated(childCfg.hook64Path, ARRAYSIZE(childCfg.hook64Path), policy.config.hook64Path);
                            if (childCfg.hook32Path[0] == L'\0')
                                vspoof::StringUtils::CopyWideTruncated(childCfg.hook32Path, ARRAYSIZE(childCfg.hook32Path), policy.config.hook32Path);
                            if (childCfg.helper64Path[0] == L'\0')
                                vspoof::StringUtils::CopyWideTruncated(childCfg.helper64Path, ARRAYSIZE(childCfg.helper64Path), policy.config.helper64Path);
                            if (childCfg.helper32Path[0] == L'\0')
                                vspoof::StringUtils::CopyWideTruncated(childCfg.helper32Path, ARRAYSIZE(childCfg.helper32Path), policy.config.helper32Path);
                            childCfg.active = true;
                            childCfg.flags = (childCfg.flags | static_cast<uint32_t>(vspoof::SpoofFlags::PropagateToChildren))
                                & ~static_cast<uint32_t>(vspoof::SpoofFlags::MonitorChildrenOnly);
                            shouldInject = true;
                        }
                    }

                    if (shouldInject)
                    {
                        LPCWSTR dllPath = (targetArch == 64u) ? childCfg.hook64Path : childCfg.hook32Path;
                        if (dllPath && *dllPath)
                        {
                            DWORD injectErr = ERROR_SUCCESS;
                            if (targetArch == vspoof::ProcessInjector::CurrentArch())
                            {
                                vspoof::ProcessInjector::InjectDllSameArch(
                                    pi.hProcess,
                                    dllPath,
                                    &injectErr,
                                    &childCfg,
                                    policy.leaseMilliseconds
                                );
                            }
                            else
                            {
                                LPCWSTR helperPath = (targetArch == 64u) ? childCfg.helper64Path : childCfg.helper32Path;
                                if (helperPath && *helperPath)
                                {
                                    vspoof::ProcessInjector::InjectViaHelper(
                                        helperPath,
                                        pi.dwProcessId,
                                        dllPath,
                                        &injectErr,
                                        nullptr,
                                        &childCfg,
                                        policy.leaseMilliseconds
                                    );
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    vspoof::GlobalPolicyReader::Cleanup();

    if (pi.hThread)
    {
        ResumeThread(pi.hThread);
        CloseHandle(pi.hThread);
    }
    if (pi.hProcess)
    {
        CloseHandle(pi.hProcess);
    }

    return 0;
}

bool ParseArgs(LPCWSTR cmdLine, HelperArgs& args) noexcept
{
    std::memset(&args, 0, sizeof(args));
    if (!cmdLine)
        return false;

    LPCWSTR cursor = cmdLine;
    wchar_t tok[16000] = {};
    args.operation = vspoof::HookOperation::Apply;

    if (!NextToken(cursor, tok, ARRAYSIZE(tok)))
        return false;

    while (NextToken(cursor, tok, ARRAYSIZE(tok)))
    {
        if (_wcsicmp(tok, L"--worker") == 0)
        {
            args.workerMode = true;
        }
        else if (_wcsicmp(tok, L"--pipe") == 0)
        {
            if (!NextToken(cursor, args.pipeName, ARRAYSIZE(args.pipeName)))
                return false;
        }
        else if (_wcsicmp(tok, L"--pid") == 0)
        {
            wchar_t val[64] = {};
            if (!NextToken(cursor, val, ARRAYSIZE(val)))
                return false;
            wchar_t* endPtr = nullptr;
            const unsigned long parsed = wcstoul(val, &endPtr, 10);
            if (endPtr == val || parsed == 0ul)
                return false;
            args.pid = static_cast<DWORD>(parsed);
        }
        else if (_wcsicmp(tok, L"--created") == 0)
        {
            wchar_t value[64] = {};
            if (!NextToken(cursor, value, ARRAYSIZE(value)))
                return false;
            wchar_t* end = nullptr;
            args.created = wcstoull(value, &end, 10);
            if (end == value || *end || !args.created)
                return false;
        }
        else if (_wcsicmp(tok, L"--query") == 0)
            args.operation = vspoof::HookOperation::Query;
        else if (_wcsicmp(tok, L"--deactivate") == 0)
            args.operation = vspoof::HookOperation::Deactivate;
        else if (_wcsicmp(tok, L"--config") == 0)
        {
            wchar_t value[sizeof(vspoof::SpoofConfig) * 2 + 1] = {};
            if (!NextToken(cursor, value, ARRAYSIZE(value)))
                return false;
            if (!*value)
                continue;
            if (wcsnlen(value, ARRAYSIZE(value)) != sizeof(vspoof::SpoofConfig) * 2)
                return false;
            auto* bytes = reinterpret_cast<unsigned char*>(&args.config);
            for (size_t i = 0; i < sizeof(vspoof::SpoofConfig); ++i)
            {
                unsigned int byte = 0u;
                for (size_t j = 0; j < 2; ++j)
                {
                    const wchar_t c = value[i * 2 + j];
                    if (!((c >= L'0' && c <= L'9') || (c >= L'a' && c <= L'f')))
                        return false;
                    byte = byte * 16 + static_cast<unsigned int>(c <= L'9' ? c - L'0' : c - L'a' + 10);
                }
                bytes[i] = static_cast<unsigned char>(byte);
            }
            if (bytes[0] != 1u)
                return false;
            args.hasConfig = vspoof::ValidateControlConfig(args.config);
            if (!args.hasConfig)
                return false;
        }
        else if (_wcsicmp(tok, L"--dll") == 0)
        {
            if (!NextToken(cursor, args.dllPath, ARRAYSIZE(args.dllPath)))
                return false;
        }
        else if (_wcsicmp(tok, L"--lease") == 0)
        {
            wchar_t val[32] = {};
            if (!NextToken(cursor, val, ARRAYSIZE(val)))
                return false;
            if (val[0] < L'0' || val[0] > L'9')
                return false;
            wchar_t* endPtr = nullptr;
            const unsigned long parsed = wcstoul(val, &endPtr, 10);
            if (endPtr == val || *endPtr != L'\0' || parsed > 300000ul)
                return false;
            args.leaseMilliseconds = static_cast<uint32_t>(parsed);
        }
    }

    if (args.workerMode)
        return args.pipeName[0] != L'\0';

    return args.pid != 0u && args.dllPath[0] != L'\0';
}

void EnableDebugPrivilege() noexcept
{
    HANDLE hToken = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &hToken))
        return;

    LUID luid = {};
    if (LookupPrivilegeValueW(nullptr, SE_DEBUG_NAME, &luid))
    {
        TOKEN_PRIVILEGES tp = {};
        tp.PrivilegeCount = 1u;
        tp.Privileges[0].Luid = luid;
        tp.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;
        AdjustTokenPrivileges(hToken, FALSE, &tp, sizeof(tp), nullptr, nullptr);
    }

    CloseHandle(hToken);
}

}

int WINAPI wWinMain(HINSTANCE hInstance, HINSTANCE hPrevInstance, PWSTR lpCmdLine, int nShowCmd)
{
    (void)hInstance;
    (void)hPrevInstance;
    (void)lpCmdLine;
    (void)nShowCmd;

    EnableDebugPrivilege();

    LPCWSTR rawCmdLine = GetCommandLineW();
    LPCWSTR ifeoRemainder = nullptr;
    if (TryExtractIfeoRemainder(rawCmdLine, ifeoRemainder))
        return RunIfeoLauncher(ifeoRemainder);

    HelperArgs args = {};
    if (!ParseArgs(rawCmdLine, args))
        return ERROR_INVALID_PARAMETER;

    if (args.workerMode)
        return RunWarmWorker(args.pipeName);

    HANDLE hProcess = OpenProcess(
        PROCESS_CREATE_THREAD |
        PROCESS_QUERY_INFORMATION |
        PROCESS_VM_OPERATION |
        PROCESS_VM_WRITE |
        PROCESS_VM_READ,
        FALSE,
        args.pid
    );
    if (!hProcess)
    {
        const DWORD err = GetLastError();
        return err ? static_cast<int>(err) : ERROR_ACCESS_DENIED;
    }

    if (args.created)
    {
        uint64_t actualCreated = 0ull;
        if (!vspoof::ProcessInjector::QueryProcessCreatedTime(hProcess, actualCreated) ||
            actualCreated != args.created)
        {
            CloseHandle(hProcess);
            return ERROR_INVALID_HANDLE;
        }
    }
    if (!args.hasConfig && args.operation == vspoof::HookOperation::Apply)
        args.hasConfig = vspoof::SpoofConfigLoader::LoadFromEnvironment(args.config);

    if (args.operation == vspoof::HookOperation::Apply)
    {
        DWORD mitigationErr = ERROR_SUCCESS;
        if (vspoof::ProcessInjector::IsMitigationBlocked(hProcess, mitigationErr))
        {
            CloseHandle(hProcess);
            return static_cast<int>(mitigationErr);
        }
    }

    DWORD injectErr = ERROR_SUCCESS;
    bool ok = false;
    if (args.operation == vspoof::HookOperation::Apply)
        ok = vspoof::ProcessInjector::InjectDllSameArch(
            hProcess,
            args.dllPath,
            &injectErr,
            args.hasConfig ? &args.config : nullptr,
            args.leaseMilliseconds
        );
    else
    {
        vspoof::HookControlRequest request = {};
        request.size = sizeof(request);
        request.version = 1u;
        request.operation = args.operation;
        injectErr = vspoof::ExecuteRemoteControl(hProcess, args.dllPath, request);
        ok = injectErr == ERROR_SUCCESS;
    }
    CloseHandle(hProcess);

    if (!ok)
        return injectErr ? static_cast<int>(injectErr) : 1;

    return 0;
}
