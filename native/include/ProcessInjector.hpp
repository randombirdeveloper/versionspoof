#pragma once

#include "RemoteHookControl.hpp"
#include "GlobalPolicyShared.hpp"

namespace vspoof {

class ProcessInjector {
public:
    using PFN_CreateProcessW = BOOL (WINAPI *)(
        LPCWSTR,
        LPWSTR,
        LPSECURITY_ATTRIBUTES,
        LPSECURITY_ATTRIBUTES,
        BOOL,
        DWORD,
        LPVOID,
        LPCWSTR,
        LPSTARTUPINFOW,
        LPPROCESS_INFORMATION
    );

    static constexpr uint32_t CurrentArch() noexcept
    {
#if defined(_WIN64)
        return 64u;
#else
        return 32u;
#endif
    }

    static inline uint32_t DetectPeArchitecture(LPCWSTR exePath) noexcept
    {
        if (!exePath || !*exePath)
            return 0u;

        HANDLE hFile = CreateFileW(
            exePath,
            GENERIC_READ,
            FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
            nullptr,
            OPEN_EXISTING,
            FILE_ATTRIBUTE_NORMAL,
            nullptr
        );
        if (hFile == INVALID_HANDLE_VALUE)
            return 0u;

        LARGE_INTEGER fileSize = {};
        if (!GetFileSizeEx(hFile, &fileSize) || fileSize.QuadPart < static_cast<LONGLONG>(sizeof(IMAGE_DOS_HEADER)))
        {
            CloseHandle(hFile);
            return 0u;
        }

        IMAGE_DOS_HEADER dosHeader = {};
        DWORD bytesRead = 0;
        if (!ReadFile(hFile, &dosHeader, sizeof(dosHeader), &bytesRead, nullptr) ||
            bytesRead != sizeof(dosHeader) ||
            dosHeader.e_magic != IMAGE_DOS_SIGNATURE ||
            dosHeader.e_lfanew < static_cast<LONG>(sizeof(IMAGE_DOS_HEADER)))
        {
            CloseHandle(hFile);
            return 0u;
        }

        const LONGLONG minNtTail = static_cast<LONGLONG>(sizeof(DWORD) + sizeof(IMAGE_FILE_HEADER));
        if (static_cast<LONGLONG>(dosHeader.e_lfanew) > fileSize.QuadPart - minNtTail)
        {
            CloseHandle(hFile);
            return 0u;
        }

        LARGE_INTEGER offset = {};
        offset.QuadPart = dosHeader.e_lfanew;
        if (!SetFilePointerEx(hFile, offset, nullptr, FILE_BEGIN))
        {
            CloseHandle(hFile);
            return 0u;
        }

        DWORD ntSignature = 0;
        IMAGE_FILE_HEADER fileHeader = {};
        if (!ReadFile(hFile, &ntSignature, sizeof(ntSignature), &bytesRead, nullptr) ||
            bytesRead != sizeof(ntSignature) ||
            ntSignature != IMAGE_NT_SIGNATURE ||
            !ReadFile(hFile, &fileHeader, sizeof(fileHeader), &bytesRead, nullptr) ||
            bytesRead != sizeof(fileHeader))
        {
            CloseHandle(hFile);
            return 0u;
        }

        CloseHandle(hFile);

        if (fileHeader.Machine == IMAGE_FILE_MACHINE_AMD64)
            return 64u;
        if (fileHeader.Machine == IMAGE_FILE_MACHINE_I386)
            return 32u;
        return 0u;
    }

    static inline uint32_t DetectProcessArchitecture(HANDLE hProcess) noexcept
    {
        if (!hProcess)
            return 0u;

        using PFN_IsWow64Process2 = BOOL (WINAPI *)(HANDLE, PUSHORT, PUSHORT);
        HMODULE hKernel32 = GetModuleHandleW(L"kernel32.dll");
        if (hKernel32)
        {
            auto pfnIsWow64Process2 = reinterpret_cast<PFN_IsWow64Process2>(
                GetProcAddress(hKernel32, "IsWow64Process2")
            );
            if (pfnIsWow64Process2)
            {
                USHORT processMachine = 0;
                USHORT nativeMachine = 0;
                if (pfnIsWow64Process2(hProcess, &processMachine, &nativeMachine))
                {
                    if (processMachine == IMAGE_FILE_MACHINE_UNKNOWN)
                    {
                        if (nativeMachine == IMAGE_FILE_MACHINE_AMD64)
                            return 64u;
                        if (nativeMachine == IMAGE_FILE_MACHINE_I386)
                            return 32u;
                        return 0u;
                    }
                    if (processMachine == IMAGE_FILE_MACHINE_I386)
                        return 32u;
                    if (processMachine == IMAGE_FILE_MACHINE_AMD64)
                        return 64u;
                    return 0u;
                }
            }
        }

        BOOL isWow64 = FALSE;
        if (IsWow64Process(hProcess, &isWow64))
        {
            if (isWow64)
                return 32u;

            SYSTEM_INFO si = {};
            GetNativeSystemInfo(&si);
            if (si.wProcessorArchitecture == PROCESSOR_ARCHITECTURE_AMD64)
                return 64u;
            if (si.wProcessorArchitecture == PROCESSOR_ARCHITECTURE_INTEL)
                return 32u;
        }

        return 0u;
    }

    static inline bool QueryProcessCreatedTime(HANDLE hProcess, uint64_t& outCreated) noexcept
    {
        outCreated = 0ull;
        if (!hProcess)
            return false;

        FILETIME created = {};
        FILETIME exited = {};
        FILETIME kernel = {};
        FILETIME user = {};
        if (!GetProcessTimes(hProcess, &created, &exited, &kernel, &user))
            return false;

        outCreated = (static_cast<uint64_t>(created.dwHighDateTime) << 32) |
            static_cast<uint64_t>(created.dwLowDateTime);
        return true;
    }

    static inline bool QueryProcessImagePath(HANDLE hProcess, wchar_t* outBuf, size_t outCap) noexcept
    {
        if (!outBuf || outCap == 0u)
            return false;
        outBuf[0] = L'\0';
        if (!hProcess)
            return false;

        DWORD len = (outCap > 32768u) ? 32768u : static_cast<DWORD>(outCap);
        if (!QueryFullProcessImageNameW(hProcess, 0u, outBuf, &len) || len == 0u || static_cast<size_t>(len) >= outCap)
        {
            outBuf[0] = L'\0';
            return false;
        }
        outBuf[len] = L'\0';
        return true;
    }

    static inline bool IsSandboxedProcess(HANDLE hProcess) noexcept
    {
        if (!hProcess)
            return true;

        HMODULE hKernelBase = GetModuleHandleW(L"kernelbase.dll");
        HMODULE hAdvapi = GetModuleHandleW(L"advapi32.dll");
        const auto resolve = [&](LPCSTR name) noexcept -> FARPROC {
            FARPROC fn = hKernelBase ? GetProcAddress(hKernelBase, name) : nullptr;
            if (!fn && hAdvapi)
                fn = GetProcAddress(hAdvapi, name);
            return fn;
        };

        using PFN_OpenProcessToken = BOOL (WINAPI *)(HANDLE, DWORD, PHANDLE);
        using PFN_GetTokenInformation = BOOL (WINAPI *)(HANDLE, TOKEN_INFORMATION_CLASS, LPVOID, DWORD, PDWORD);
        using PFN_IsTokenRestricted = BOOL (WINAPI *)(HANDLE);
        using PFN_IsValidSid = BOOL (WINAPI *)(PSID);
        using PFN_GetSidSubAuthorityCount = PUCHAR (WINAPI *)(PSID);
        using PFN_GetSidSubAuthority = PDWORD (WINAPI *)(PSID, DWORD);

        const auto pOpenProcessToken = reinterpret_cast<PFN_OpenProcessToken>(resolve("OpenProcessToken"));
        const auto pGetTokenInformation = reinterpret_cast<PFN_GetTokenInformation>(resolve("GetTokenInformation"));
        if (!pOpenProcessToken || !pGetTokenInformation)
            return false;

        HANDLE hToken = nullptr;
        if (!pOpenProcessToken(hProcess, TOKEN_QUERY, &hToken))
            return false;

        bool sandboxed = false;

        const auto pIsTokenRestricted = reinterpret_cast<PFN_IsTokenRestricted>(resolve("IsTokenRestricted"));
        if (pIsTokenRestricted && pIsTokenRestricted(hToken))
        {
            sandboxed = true;
        }

        if (!sandboxed)
        {
            DWORD isAppContainer = 0u;
            DWORD retLen = 0u;
            if (pGetTokenInformation(hToken, TokenIsAppContainer, &isAppContainer, sizeof(isAppContainer), &retLen) &&
                isAppContainer != 0u)
            {
                sandboxed = true;
            }
        }

        if (!sandboxed)
        {
            const auto pIsValidSid = reinterpret_cast<PFN_IsValidSid>(resolve("IsValidSid"));
            const auto pGetSidSubAuthCount = reinterpret_cast<PFN_GetSidSubAuthorityCount>(resolve("GetSidSubAuthorityCount"));
            const auto pGetSidSubAuth = reinterpret_cast<PFN_GetSidSubAuthority>(resolve("GetSidSubAuthority"));
            alignas(8) BYTE labelBuf[256] = {};
            DWORD retLen = 0u;
            if (pIsValidSid && pGetSidSubAuthCount && pGetSidSubAuth &&
                pGetTokenInformation(hToken, TokenIntegrityLevel, labelBuf, sizeof(labelBuf), &retLen) &&
                retLen >= sizeof(TOKEN_MANDATORY_LABEL))
            {
                const auto* tml = reinterpret_cast<const TOKEN_MANDATORY_LABEL*>(labelBuf);
                if (tml->Label.Sid && pIsValidSid(tml->Label.Sid))
                {
                    const PUCHAR count = pGetSidSubAuthCount(tml->Label.Sid);
                    if (count && *count > 0u)
                    {
                        const PDWORD rid = pGetSidSubAuth(tml->Label.Sid, static_cast<DWORD>(*count - 1u));
                        if (rid && *rid < SECURITY_MANDATORY_MEDIUM_RID)
                        {
                            sandboxed = true;
                        }
                    }
                }
            }
        }

        CloseHandle(hToken);
        return sandboxed;
    }

    static inline bool HasSignatureMitigationOptIn(HANDLE hProcess) noexcept
    {
        if (!hProcess)
            return false;

        using PFN_GetProcessMitigationPolicy = BOOL (WINAPI *)(HANDLE, PROCESS_MITIGATION_POLICY, PVOID, SIZE_T);
        HMODULE hKernel32 = GetModuleHandleW(L"kernel32.dll");
        const auto queryMitigation = hKernel32
            ? reinterpret_cast<PFN_GetProcessMitigationPolicy>(GetProcAddress(hKernel32, "GetProcessMitigationPolicy"))
            : nullptr;
        if (!queryMitigation)
            return false;

        PROCESS_MITIGATION_BINARY_SIGNATURE_POLICY signature = {};
        return queryMitigation(hProcess, ProcessSignaturePolicy, &signature, sizeof(signature)) &&
               signature.MitigationOptIn != 0u;
    }

    static inline bool IsMitigationBlocked(HANDLE hProcess, DWORD& outError) noexcept
    {
        outError = ERROR_SUCCESS;
        if (!hProcess)
            return false;

        using PFN_GetProcessMitigationPolicy = BOOL (WINAPI *)(HANDLE, PROCESS_MITIGATION_POLICY, PVOID, SIZE_T);
        HMODULE hKernel32 = GetModuleHandleW(L"kernel32.dll");
        const auto queryMitigation = hKernel32
            ? reinterpret_cast<PFN_GetProcessMitigationPolicy>(GetProcAddress(hKernel32, "GetProcessMitigationPolicy"))
            : nullptr;
        if (!queryMitigation)
            return false;

        PROCESS_MITIGATION_BINARY_SIGNATURE_POLICY signature = {};
        if (queryMitigation(hProcess, ProcessSignaturePolicy, &signature, sizeof(signature)) &&
            (signature.MicrosoftSignedOnly || signature.StoreSignedOnly))
        {
            outError = ERROR_INVALID_IMAGE_HASH;
            return true;
        }

        PROCESS_MITIGATION_DYNAMIC_CODE_POLICY dynamicCode = {};
        if (queryMitigation(hProcess, ProcessDynamicCodePolicy, &dynamicCode, sizeof(dynamicCode)) &&
            dynamicCode.ProhibitDynamicCode)
        {
            outError = ERROR_DYNAMIC_CODE_BLOCKED;
            return true;
        }

        return false;
    }

    static inline bool SendBrokerInjectRequest(
        DWORD pid,
        DWORD parentPid,
        uint64_t createdFileTime,
        BrokerMode desiredMode,
        DWORD timeoutMs = 1500u,
        DWORD* outError = nullptr
    ) noexcept
    {
        if (outError)
            *outError = ERROR_SUCCESS;

        if (pid == 0u)
        {
            if (outError)
                *outError = ERROR_INVALID_PARAMETER;
            return false;
        }

        const DWORD effectiveTimeout = (timeoutMs > 0u) ? timeoutMs : 1500u;
        const ULONGLONG deadline = GetTickCount64() + static_cast<ULONGLONG>(effectiveTimeout);

        HANDLE hPipe = INVALID_HANDLE_VALUE;
        for (;;)
        {
            hPipe = CreateFileW(
                kGlobalBrokerPipeName,
                GENERIC_READ | GENERIC_WRITE,
                0u,
                nullptr,
                OPEN_EXISTING,
                FILE_FLAG_OVERLAPPED,
                nullptr
            );
            if (hPipe != INVALID_HANDLE_VALUE)
                break;

            const DWORD err = GetLastError();
            if (err != ERROR_PIPE_BUSY)
            {
                if (outError)
                    *outError = err ? err : ERROR_FILE_NOT_FOUND;
                return false;
            }

            const DWORD waitMs = RemainingMs(deadline);
            if (waitMs == 0u)
            {
                if (outError)
                    *outError = ERROR_TIMEOUT;
                return false;
            }

            if (!WaitNamedPipeW(kGlobalBrokerPipeName, waitMs))
            {
                const DWORD waitErr = GetLastError();
                if (outError)
                    *outError = waitErr ? waitErr : ERROR_TIMEOUT;
                return false;
            }
        }

        DWORD pipeMode = PIPE_READMODE_BYTE;
        SetNamedPipeHandleState(hPipe, &pipeMode, nullptr, nullptr);

        HANDLE hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (!hEvent)
        {
            const DWORD err = GetLastError();
            CloseHandle(hPipe);
            if (outError)
                *outError = err ? err : ERROR_OUTOFMEMORY;
            return false;
        }

        BrokerInjectRequest req = {};
        req.size = sizeof(req);
        req.version = kBrokerProtocolVersion;
        req.processId = pid;
        req.parentProcessId = parentPid;
        req.createdFileTime = createdFileTime;
        req.desiredMode = static_cast<uint32_t>(desiredMode);
        req.reserved = 0u;

        DWORD ioErr = ERROR_SUCCESS;
        const bool wrote = WriteExactOverlapped(hPipe, hEvent, &req, sizeof(req), deadline, ioErr);
        BrokerInjectResponse resp = {};
        const bool read = wrote && ReadExactOverlapped(hPipe, hEvent, &resp, sizeof(resp), deadline, ioErr);

        CloseHandle(hEvent);
        CloseHandle(hPipe);

        if (!read)
        {
            if (outError)
                *outError = ioErr ? ioErr : ERROR_BROKEN_PIPE;
            return false;
        }

        if (resp.size != sizeof(resp) || resp.version != kBrokerProtocolVersion)
        {
            if (outError)
                *outError = ERROR_INVALID_DATA;
            return false;
        }

        if (outError)
            *outError = resp.win32Error;
        return resp.win32Error == ERROR_SUCCESS;
    }

    static inline bool InjectDllSameArch(
        HANDLE hProcess,
        LPCWSTR dllPath,
        DWORD* outWin32Error = nullptr,
        const SpoofConfig* configuration = nullptr,
        uint32_t leaseMilliseconds = 0u
    ) noexcept
    {
        if (outWin32Error)
            *outWin32Error = ERROR_SUCCESS;

        if (!hProcess || !dllPath || !*dllPath)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_INVALID_PARAMETER;
            return false;
        }

        const uint32_t resolvedLeaseMs = ResolveLeaseMilliseconds(leaseMilliseconds);

        HookControlRequest existing = {};
        existing.size = sizeof(existing);
        existing.version = 1u;
        existing.operation = configuration ? HookOperation::Apply : HookOperation::ApplyEnvironment;
        if (configuration)
        {
            existing.config = *configuration;
            existing.leaseMilliseconds = resolvedLeaseMs;
        }
        else if (resolvedLeaseMs > 0u)
        {
            existing.leaseMilliseconds = resolvedLeaseMs;
        }
        const DWORD existingResult = ExecuteRemoteControl(hProcess, dllPath, existing);
        if (existingResult != ERROR_MOD_NOT_FOUND && existingResult != ERROR_PARTIAL_COPY && existingResult != ERROR_BAD_LENGTH)
        {
            if (outWin32Error)
                *outWin32Error = existingResult;
            return existingResult == ERROR_SUCCESS;
        }

        DeactivateStaleHookModules(hProcess, dllPath);

        static constexpr size_t kMaxDllPathCch = 32767u;
        const size_t pathLen = wcsnlen(dllPath, kMaxDllPathCch + 1u);
        if (pathLen == 0u || pathLen > kMaxDllPathCch)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_FILENAME_EXCED_RANGE;
            return false;
        }

        const size_t pathBytes = (pathLen + 1u) * sizeof(wchar_t);
        LPVOID remoteMem = VirtualAllocEx(
            hProcess,
            nullptr,
            pathBytes,
            MEM_COMMIT | MEM_RESERVE,
            PAGE_READWRITE
        );
        if (!remoteMem)
        {
            if (outWin32Error)
                *outWin32Error = GetLastError();
            return false;
        }

        SIZE_T written = 0;
        if (!WriteProcessMemory(hProcess, remoteMem, dllPath, pathBytes, &written) ||
            written != pathBytes)
        {
            const DWORD err = GetLastError();
            VirtualFreeEx(hProcess, remoteMem, 0, MEM_RELEASE);
            if (outWin32Error)
                *outWin32Error = err;
            return false;
        }

        HMODULE hKernel32 = GetModuleHandleW(L"kernel32.dll");
        auto pLoadLibraryW = hKernel32
            ? reinterpret_cast<LPTHREAD_START_ROUTINE>(GetProcAddress(hKernel32, "LoadLibraryW"))
            : nullptr;
        if (!pLoadLibraryW)
        {
            const DWORD err = GetLastError();
            VirtualFreeEx(hProcess, remoteMem, 0, MEM_RELEASE);
            if (outWin32Error)
                *outWin32Error = err ? err : ERROR_PROC_NOT_FOUND;
            return false;
        }

        HANDLE hRemoteThread = CreateRemoteThread(
            hProcess,
            nullptr,
            0,
            pLoadLibraryW,
            remoteMem,
            0,
            nullptr
        );
        if (!hRemoteThread)
        {
            const DWORD err = GetLastError();
            VirtualFreeEx(hProcess, remoteMem, 0, MEM_RELEASE);
            if (outWin32Error)
                *outWin32Error = err;
            return false;
        }

        const DWORD waitRes = WaitForSingleObject(hRemoteThread, 5000u);
        DWORD exitCode = 0;
        const BOOL gotExit = GetExitCodeThread(hRemoteThread, &exitCode);
        CloseHandle(hRemoteThread);

        if (waitRes != WAIT_OBJECT_0)
        {
            if (outWin32Error)
                *outWin32Error = (waitRes == WAIT_TIMEOUT) ? ERROR_TIMEOUT : GetLastError();
            return false;
        }

        VirtualFreeEx(hProcess, remoteMem, 0, MEM_RELEASE);

#if !defined(_WIN64)
        if (gotExit && exitCode == 0u)
        {
            if (outWin32Error)
                *outWin32Error = HasSignatureMitigationOptIn(hProcess)
                    ? ERROR_INVALID_IMAGE_HASH
                    : ERROR_MOD_NOT_FOUND;
            return false;
        }
#else
        (void)gotExit;
        (void)exitCode;
#endif

        HookControlRequest request = {};
        request.size = sizeof(request);
        request.version = 1u;
        request.operation = configuration ? HookOperation::Apply : HookOperation::ApplyEnvironment;
        if (configuration)
        {
            request.config = *configuration;
            request.leaseMilliseconds = resolvedLeaseMs;
        }
        else if (resolvedLeaseMs > 0u)
        {
            request.leaseMilliseconds = resolvedLeaseMs;
        }
        const DWORD controlError = ExecuteRemoteControl(hProcess, dllPath, request);
        const DWORD resolvedError = (controlError == ERROR_MOD_NOT_FOUND && HasSignatureMitigationOptIn(hProcess))
            ? ERROR_INVALID_IMAGE_HASH
            : controlError;
        if (outWin32Error)
            *outWin32Error = resolvedError;
        return resolvedError == ERROR_SUCCESS;
    }

    static inline bool InjectViaHelper(
        LPCWSTR helperPath,
        DWORD pid,
        LPCWSTR dllPath,
        DWORD* outWin32Error = nullptr,
        PFN_CreateProcessW createProcessFn = nullptr,
        const SpoofConfig* configuration = nullptr,
        uint32_t leaseMilliseconds = 0u
    ) noexcept
    {
        if (outWin32Error)
            *outWin32Error = ERROR_SUCCESS;

        if (!helperPath || !*helperPath || !dllPath || !*dllPath || pid == 0u)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_INVALID_PARAMETER;
            return false;
        }

        struct LocalWideHeapBuffer {
            wchar_t* ptr;

            explicit LocalWideHeapBuffer(size_t count) noexcept
                : ptr(nullptr)
            {
                if (count > 0u && count <= (static_cast<size_t>(-1) / sizeof(wchar_t)))
                {
                    ptr = static_cast<wchar_t*>(HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, count * sizeof(wchar_t)));
                }
            }

            ~LocalWideHeapBuffer() noexcept
            {
                if (ptr)
                {
                    HeapFree(GetProcessHeap(), 0u, ptr);
                    ptr = nullptr;
                }
            }

            LocalWideHeapBuffer(const LocalWideHeapBuffer&) = delete;
            LocalWideHeapBuffer& operator=(const LocalWideHeapBuffer&) = delete;
        };

        static constexpr size_t kEncodedCap = sizeof(SpoofConfig) * 2u + 1u;
        static constexpr size_t kCmdLineCap = 16000u;
        LocalWideHeapBuffer encodedBuf(kEncodedCap);
        LocalWideHeapBuffer cmdLineBuf(kCmdLineCap);
        if (!encodedBuf.ptr || !cmdLineBuf.ptr)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_OUTOFMEMORY;
            return false;
        }

        if (configuration)
        {
            const auto* bytes = reinterpret_cast<const unsigned char*>(configuration);
            constexpr wchar_t digits[] = L"0123456789abcdef";
            for (size_t i = 0; i < sizeof(SpoofConfig); ++i)
            {
                encodedBuf.ptr[i * 2] = digits[bytes[i] >> 4];
                encodedBuf.ptr[i * 2 + 1] = digits[bytes[i] & 15];
            }
        }
        const int written = (leaseMilliseconds > 0u)
            ? swprintf(
                cmdLineBuf.ptr,
                kCmdLineCap,
                L"\"%ls\" --pid %lu --dll \"%ls\" --config \"%ls\" --lease %lu",
                helperPath,
                static_cast<unsigned long>(pid),
                dllPath,
                encodedBuf.ptr,
                static_cast<unsigned long>(leaseMilliseconds)
            )
            : swprintf(
                cmdLineBuf.ptr,
                kCmdLineCap,
                L"\"%ls\" --pid %lu --dll \"%ls\" --config \"%ls\"",
                helperPath,
                static_cast<unsigned long>(pid),
                dllPath,
                encodedBuf.ptr
            );
        if (written <= 0 || static_cast<size_t>(written) >= kCmdLineCap)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_INSUFFICIENT_BUFFER;
            return false;
        }

        STARTUPINFOW si = {};
        si.cb = sizeof(si);
        PROCESS_INFORMATION pi = {};

        PFN_CreateProcessW fn = createProcessFn ? createProcessFn : &CreateProcessW;
        if (!fn(
                helperPath,
                cmdLineBuf.ptr,
                nullptr,
                nullptr,
                FALSE,
                CREATE_NO_WINDOW,
                nullptr,
                nullptr,
                &si,
                &pi))
        {
            if (outWin32Error)
                *outWin32Error = GetLastError();
            return false;
        }

        CloseHandle(pi.hThread);
        const DWORD waitRes = WaitForSingleObject(pi.hProcess, 10000u);
        DWORD exitCode = 1u;
        if (waitRes == WAIT_OBJECT_0)
        {
            GetExitCodeProcess(pi.hProcess, &exitCode);
        }
        else
        {
            TerminateProcess(pi.hProcess, 1u);
            if (outWin32Error)
                *outWin32Error = (waitRes == WAIT_TIMEOUT) ? ERROR_TIMEOUT : GetLastError();
            CloseHandle(pi.hProcess);
            return false;
        }

        CloseHandle(pi.hProcess);
        if (exitCode != 0u)
        {
            if (outWin32Error)
                *outWin32Error = exitCode;
            return false;
        }

        return true;
    }

    static inline bool InjectIntoChildProcess(
        HANDLE hProcess,
        DWORD pid,
        const SpoofConfig& cfg,
        uint32_t* outTargetArch = nullptr,
        DWORD* outWin32Error = nullptr,
        PFN_CreateProcessW rawCreateProcessW = nullptr
    ) noexcept
    {
        DWORD mitigationErr = ERROR_SUCCESS;
        if (IsMitigationBlocked(hProcess, mitigationErr))
        {
            if (outWin32Error)
                *outWin32Error = mitigationErr;
            return false;
        }

        if (IsSandboxedProcess(hProcess))
        {
            if (outWin32Error)
                *outWin32Error = ERROR_ACCESS_DENIED;
            return false;
        }

        const uint32_t targetArch = DetectProcessArchitecture(hProcess);
        if (outTargetArch)
            *outTargetArch = targetArch;

        if (targetArch != 64u && targetArch != 32u)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_BAD_EXE_FORMAT;
            return false;
        }

        LPCWSTR dllPath = (targetArch == 64u) ? cfg.hook64Path : cfg.hook32Path;
        if (!dllPath || !*dllPath)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_FILE_NOT_FOUND;
            return false;
        }

        if (targetArch == CurrentArch())
        {
            return InjectDllSameArch(hProcess, dllPath, outWin32Error, &cfg);
        }

        LPCWSTR helperPath = (targetArch == 64u) ? cfg.helper64Path : cfg.helper32Path;
        return InjectViaHelper(helperPath, pid, dllPath, outWin32Error, rawCreateProcessW, &cfg);
    }

private:
    static inline uint32_t ResolveLeaseMilliseconds(uint32_t explicitLeaseMs) noexcept
    {
        if (explicitLeaseMs > 0u)
            return explicitLeaseMs;
        wchar_t lease[16] = {};
        const DWORD len = GetEnvironmentVariableW(L"VSPOOF_LEASE_MS", lease, ARRAYSIZE(lease));
        if (len == 0u || len >= ARRAYSIZE(lease))
            return 0u;
        return static_cast<uint32_t>(wcstoul(lease, nullptr, 10));
    }

    static inline DWORD RemainingMs(ULONGLONG deadline) noexcept
    {
        const ULONGLONG now = GetTickCount64();
        if (now >= deadline)
            return 0u;
        const ULONGLONG diff = deadline - now;
        return diff > 0xFFFFFFFFull ? 0xFFFFFFFFu : static_cast<DWORD>(diff);
    }

    static inline bool WriteExactOverlapped(
        HANDLE hPipe,
        HANDLE hEvent,
        const void* buffer,
        size_t size,
        ULONGLONG deadline,
        DWORD& outError
    ) noexcept
    {
        const auto* src = static_cast<const uint8_t*>(buffer);
        size_t offset = 0u;
        while (offset < size)
        {
            if (!ResetEvent(hEvent))
            {
                outError = GetLastError();
                return false;
            }
            OVERLAPPED ov = {};
            ov.hEvent = hEvent;
            DWORD transferred = 0u;
            const DWORD toWrite = static_cast<DWORD>(size - offset);
            if (!WriteFile(hPipe, src + offset, toWrite, &transferred, &ov))
            {
                const DWORD err = GetLastError();
                if (err != ERROR_IO_PENDING)
                {
                    outError = err ? err : ERROR_WRITE_FAULT;
                    return false;
                }
                const DWORD waitMs = RemainingMs(deadline);
                const DWORD waitRes = WaitForSingleObject(hEvent, waitMs);
                if (waitRes != WAIT_OBJECT_0)
                {
                    CancelIoEx(hPipe, &ov);
                    DWORD ignored = 0u;
                    GetOverlappedResult(hPipe, &ov, &ignored, TRUE);
                    outError = (waitRes == WAIT_TIMEOUT) ? ERROR_TIMEOUT : GetLastError();
                    return false;
                }
                if (!GetOverlappedResult(hPipe, &ov, &transferred, FALSE))
                {
                    outError = GetLastError();
                    return false;
                }
            }
            if (transferred == 0u)
            {
                outError = ERROR_BROKEN_PIPE;
                return false;
            }
            offset += transferred;
        }
        return true;
    }

    static inline bool ReadExactOverlapped(
        HANDLE hPipe,
        HANDLE hEvent,
        void* buffer,
        size_t size,
        ULONGLONG deadline,
        DWORD& outError
    ) noexcept
    {
        auto* dst = static_cast<uint8_t*>(buffer);
        size_t offset = 0u;
        while (offset < size)
        {
            if (!ResetEvent(hEvent))
            {
                outError = GetLastError();
                return false;
            }
            OVERLAPPED ov = {};
            ov.hEvent = hEvent;
            DWORD transferred = 0u;
            const DWORD toRead = static_cast<DWORD>(size - offset);
            if (!ReadFile(hPipe, dst + offset, toRead, &transferred, &ov))
            {
                const DWORD err = GetLastError();
                if (err != ERROR_IO_PENDING)
                {
                    outError = err ? err : ERROR_READ_FAULT;
                    return false;
                }
                const DWORD waitMs = RemainingMs(deadline);
                const DWORD waitRes = WaitForSingleObject(hEvent, waitMs);
                if (waitRes != WAIT_OBJECT_0)
                {
                    CancelIoEx(hPipe, &ov);
                    DWORD ignored = 0u;
                    GetOverlappedResult(hPipe, &ov, &ignored, TRUE);
                    outError = (waitRes == WAIT_TIMEOUT) ? ERROR_TIMEOUT : GetLastError();
                    return false;
                }
                if (!GetOverlappedResult(hPipe, &ov, &transferred, FALSE))
                {
                    outError = GetLastError();
                    return false;
                }
            }
            if (transferred == 0u)
            {
                outError = ERROR_BROKEN_PIPE;
                return false;
            }
            offset += transferred;
        }
        return true;
    }
};

}
