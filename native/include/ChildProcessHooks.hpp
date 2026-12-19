#pragma once

#include "SpoofConfig.hpp"
#include "ProcessInjector.hpp"
#include "GlobalPolicyShared.hpp"
#include <MinHook.h>
#include <atomic>

namespace vspoof {

class ChildProcessHooks {
public:
    static inline bool Install() noexcept
    {
        if (s_tlsSlot == TLS_OUT_OF_INDEXES)
        {
            s_tlsSlot = TlsAlloc();
            if (s_tlsSlot == TLS_OUT_OF_INDEXES)
                return false;
        }

        HMODULE hNtDll = GetModuleHandleW(L"ntdll.dll");
        LPVOID pNtResumeThread = hNtDll
            ? reinterpret_cast<LPVOID>(GetProcAddress(hNtDll, "NtResumeThread"))
            : nullptr;
        if (pNtResumeThread)
        {
            MH_CreateHook(
                pNtResumeThread,
                reinterpret_cast<LPVOID>(&NtResumeThread_hook),
                reinterpret_cast<LPVOID*>(&s_ntResumeThreadOrig)
            );
        }

        HMODULE hKernelBase = GetModuleHandleW(L"kernelbase.dll");
        LPVOID pKbCreateInternalW = hKernelBase
            ? reinterpret_cast<LPVOID>(GetProcAddress(hKernelBase, "CreateProcessInternalW"))
            : nullptr;

        if (pKbCreateInternalW)
        {
            if (MH_CreateHook(
                    pKbCreateInternalW,
                    reinterpret_cast<LPVOID>(&CreateProcessInternalW_hook),
                    reinterpret_cast<LPVOID*>(&s_kbCreateProcessInternalWOrig)) == MH_OK)
            {
                return true;
            }
        }

        HMODULE hKernel32 = GetModuleHandleW(L"kernel32.dll");

        LPVOID pKbCreateW = hKernelBase
            ? reinterpret_cast<LPVOID>(GetProcAddress(hKernelBase, "CreateProcessW"))
            : nullptr;
        LPVOID pKbCreateA = hKernelBase
            ? reinterpret_cast<LPVOID>(GetProcAddress(hKernelBase, "CreateProcessA"))
            : nullptr;
        LPVOID pK32CreateW = hKernel32
            ? reinterpret_cast<LPVOID>(GetProcAddress(hKernel32, "CreateProcessW"))
            : nullptr;
        LPVOID pK32CreateA = hKernel32
            ? reinterpret_cast<LPVOID>(GetProcAddress(hKernel32, "CreateProcessA"))
            : nullptr;

        if (pKbCreateW)
        {
            MH_CreateHook(
                pKbCreateW,
                reinterpret_cast<LPVOID>(&CreateProcessW_kb_hook),
                reinterpret_cast<LPVOID*>(&s_kbCreateProcessWOrig)
            );
        }

        if (pKbCreateA)
        {
            MH_CreateHook(
                pKbCreateA,
                reinterpret_cast<LPVOID>(&CreateProcessA_kb_hook),
                reinterpret_cast<LPVOID*>(&s_kbCreateProcessAOrig)
            );
        }

        if (pK32CreateW && pK32CreateW != pKbCreateW)
        {
            MH_CreateHook(
                pK32CreateW,
                reinterpret_cast<LPVOID>(&CreateProcessW_k32_hook),
                reinterpret_cast<LPVOID*>(&s_k32CreateProcessWOrig)
            );
        }

        if (pK32CreateA && pK32CreateA != pKbCreateA)
        {
            MH_CreateHook(
                pK32CreateA,
                reinterpret_cast<LPVOID>(&CreateProcessA_k32_hook),
                reinterpret_cast<LPVOID*>(&s_k32CreateProcessAOrig)
            );
        }

        return true;
    }

    static inline void Cleanup() noexcept
    {
        if (s_tlsSlot != TLS_OUT_OF_INDEXES)
        {
            TlsFree(s_tlsSlot);
            s_tlsSlot = TLS_OUT_OF_INDEXES;
        }
        s_kbCreateProcessInternalWOrig = nullptr;
        s_kbCreateProcessWOrig = nullptr;
        s_kbCreateProcessAOrig = nullptr;
        s_k32CreateProcessWOrig = nullptr;
        s_k32CreateProcessAOrig = nullptr;
        s_ntResumeThreadOrig = nullptr;
        ClearPendingSuspended();
    }

private:
    using PFN_CreateProcessInternalW = BOOL (WINAPI *)(
        HANDLE,
        LPCWSTR,
        LPWSTR,
        LPSECURITY_ATTRIBUTES,
        LPSECURITY_ATTRIBUTES,
        BOOL,
        DWORD,
        LPVOID,
        LPCWSTR,
        LPSTARTUPINFOW,
        LPPROCESS_INFORMATION,
        PHANDLE
    );

    using PFN_CreateProcessW = ProcessInjector::PFN_CreateProcessW;
    using PFN_CreateProcessA = BOOL (WINAPI *)(
        LPCSTR,
        LPSTR,
        LPSECURITY_ATTRIBUTES,
        LPSECURITY_ATTRIBUTES,
        BOOL,
        DWORD,
        LPVOID,
        LPCSTR,
        LPSTARTUPINFOA,
        LPPROCESS_INFORMATION
    );

    using PFN_NtResumeThread = NTSTATUS (NTAPI *)(HANDLE, PULONG);

    struct PendingSuspendedChild {
        bool occupied;
        HANDLE threadHandle;
        DWORD processId;
        uint64_t createdFileTime;
        ULONGLONG addedTick;
    };

    static constexpr size_t kMaxPendingSuspended = 32u;
    static constexpr ULONGLONG kPendingExpiryMs = 30000ull;

    static inline PFN_CreateProcessInternalW s_kbCreateProcessInternalWOrig = nullptr;
    static inline PFN_CreateProcessW s_kbCreateProcessWOrig  = nullptr;
    static inline PFN_CreateProcessA s_kbCreateProcessAOrig  = nullptr;
    static inline PFN_CreateProcessW s_k32CreateProcessWOrig = nullptr;
    static inline PFN_CreateProcessA s_k32CreateProcessAOrig = nullptr;
    static inline PFN_NtResumeThread s_ntResumeThreadOrig = nullptr;
    static inline DWORD s_tlsSlot = TLS_OUT_OF_INDEXES;
    static inline SRWLOCK s_pendingLock = SRWLOCK_INIT;
    static inline PendingSuspendedChild s_pending[kMaxPendingSuspended] = {};
    static inline size_t s_pendingNextSlot = 0u;
    static inline std::atomic<uint32_t> s_pendingCount{0u};

    static inline void ClearPendingSuspended() noexcept
    {
        AcquireSRWLockExclusive(&s_pendingLock);
        for (size_t i = 0; i < kMaxPendingSuspended; ++i)
        {
            s_pending[i] = {};
        }
        s_pendingNextSlot = 0u;
        s_pendingCount.store(0u, std::memory_order_release);
        ReleaseSRWLockExclusive(&s_pendingLock);
    }

    static inline void RecordPendingSuspended(HANDLE threadHandle, HANDLE processHandle, DWORD processId) noexcept
    {
        if (!threadHandle || !processHandle || processId == 0u)
            return;

        uint64_t createdTime = 0ull;
        ProcessInjector::QueryProcessCreatedTime(processHandle, createdTime);

        AcquireSRWLockExclusive(&s_pendingLock);
        const ULONGLONG now = GetTickCount64();
        size_t targetSlot = kMaxPendingSuspended;
        uint32_t activeCount = 0u;
        for (size_t i = 0; i < kMaxPendingSuspended; ++i)
        {
            if (s_pending[i].occupied && now >= s_pending[i].addedTick && (now - s_pending[i].addedTick) > kPendingExpiryMs)
            {
                s_pending[i] = {};
            }
            if (s_pending[i].occupied && s_pending[i].threadHandle == threadHandle)
            {
                targetSlot = i;
            }
            if (s_pending[i].occupied)
            {
                ++activeCount;
            }
            else if (targetSlot == kMaxPendingSuspended)
            {
                targetSlot = i;
            }
        }

        if (targetSlot == kMaxPendingSuspended)
        {
            targetSlot = s_pendingNextSlot;
            s_pendingNextSlot = (s_pendingNextSlot + 1u) % kMaxPendingSuspended;
        }
        else if (!s_pending[targetSlot].occupied)
        {
            ++activeCount;
        }

        s_pending[targetSlot].occupied = true;
        s_pending[targetSlot].threadHandle = threadHandle;
        s_pending[targetSlot].processId = processId;
        s_pending[targetSlot].createdFileTime = createdTime;
        s_pending[targetSlot].addedTick = now;
        s_pendingCount.store(activeCount, std::memory_order_release);
        ReleaseSRWLockExclusive(&s_pendingLock);
    }

    static inline bool TakePendingSuspended(HANDLE threadHandle, PendingSuspendedChild& outEntry) noexcept
    {
        std::memset(&outEntry, 0, sizeof(outEntry));
        if (!threadHandle)
            return false;

        bool found = false;

        AcquireSRWLockExclusive(&s_pendingLock);
        const ULONGLONG now = GetTickCount64();
        uint32_t activeCount = 0u;
        for (size_t i = 0; i < kMaxPendingSuspended; ++i)
        {
            if (!s_pending[i].occupied)
                continue;
            if (now >= s_pending[i].addedTick && (now - s_pending[i].addedTick) > kPendingExpiryMs)
            {
                s_pending[i] = {};
                continue;
            }
            if (!found && s_pending[i].threadHandle == threadHandle)
            {
                outEntry = s_pending[i];
                s_pending[i] = {};
                found = true;
                continue;
            }
            ++activeCount;
        }
        s_pendingCount.store(activeCount, std::memory_order_release);
        ReleaseSRWLockExclusive(&s_pendingLock);
        return found;
    }

    static NTSTATUS NTAPI NtResumeThread_hook(HANDLE threadHandle, PULONG previousSuspendCount)
    {
        if (s_pendingCount.load(std::memory_order_acquire) != 0u && threadHandle)
        {
            RecursionGuard guard;
            if (!guard.IsReentering())
            {
                PendingSuspendedChild pending = {};
                if (TakePendingSuspended(threadHandle, pending) && pending.processId != 0u)
                {
                    HANDLE hProcess = OpenProcess(
                        PROCESS_CREATE_THREAD |
                        PROCESS_QUERY_INFORMATION |
                        PROCESS_VM_OPERATION |
                        PROCESS_VM_WRITE |
                        PROCESS_VM_READ,
                        FALSE,
                        pending.processId
                    );
                    if (hProcess)
                    {
                        uint64_t actualCreated = 0ull;
                        const bool identityMatches = (pending.createdFileTime == 0ull) ||
                            (ProcessInjector::QueryProcessCreatedTime(hProcess, actualCreated) &&
                             actualCreated == pending.createdFileTime);
                        if (identityMatches)
                        {
                            InterceptionPlan plan;
                            if (plan.Prepare())
                            {
                                if (plan.useGlobalPolicy && plan.globalPolicy)
                                {
                                    HandleGlobalChild(hProcess, pending.processId, *plan.globalPolicy);
                                }
                                else
                                {
                                    ProcessInjector::InjectIntoChildProcess(
                                        hProcess,
                                        pending.processId,
                                        plan.localCfg,
                                        nullptr,
                                        nullptr,
                                        GetRawCreateProcessW()
                                    );
                                }
                            }
                        }
                        CloseHandle(hProcess);
                    }
                }
            }
        }

        return s_ntResumeThreadOrig
            ? s_ntResumeThreadOrig(threadHandle, previousSuspendCount)
            : static_cast<NTSTATUS>(0xC0000001L);
    }

    struct RecursionGuard {
        DWORD savedLastError;
        bool active;

        RecursionGuard() noexcept
            : savedLastError(GetLastError()), active(false)
        {
            if (s_tlsSlot != TLS_OUT_OF_INDEXES)
            {
                if (TlsGetValue(s_tlsSlot) != nullptr)
                {
                    SetLastError(savedLastError);
                    return;
                }
                TlsSetValue(s_tlsSlot, reinterpret_cast<LPVOID>(1));
                active = true;
            }
            SetLastError(savedLastError);
        }

        ~RecursionGuard() noexcept
        {
            if (active && s_tlsSlot != TLS_OUT_OF_INDEXES)
            {
                const DWORD err = GetLastError();
                TlsSetValue(s_tlsSlot, nullptr);
                SetLastError(err);
            }
        }

        [[nodiscard]] bool IsReentering() const noexcept
        {
            return s_tlsSlot != TLS_OUT_OF_INDEXES && !active;
        }

        RecursionGuard(const RecursionGuard&) = delete;
        RecursionGuard& operator=(const RecursionGuard&) = delete;
    };

    struct InterceptionPlan {
        bool shouldIntercept;
        bool useGlobalPolicy;
        SpoofConfig localCfg;
        GlobalSharedPolicy* globalPolicy;

        InterceptionPlan() noexcept
            : shouldIntercept(false), useGlobalPolicy(false), localCfg{}, globalPolicy(nullptr)
        {
        }

        ~InterceptionPlan() noexcept
        {
            if (globalPolicy)
            {
                HeapFree(GetProcessHeap(), 0u, globalPolicy);
                globalPolicy = nullptr;
            }
        }

        bool Prepare() noexcept
        {
            if (!SpoofConfigStore::GetSnapshot(localCfg) || !localCfg.active)
                return false;

            const bool monitorOnly = localCfg.HasFlag(SpoofFlags::MonitorChildrenOnly);
            if (!monitorOnly && !localCfg.HasFlag(SpoofFlags::PropagateToChildren))
                return false;

            const bool globalManaged = monitorOnly || SpoofConfigStore::IsGlobalManaged();
            if (globalManaged)
            {
                globalPolicy = static_cast<GlobalSharedPolicy*>(
                    HeapAlloc(GetProcessHeap(), 0u, sizeof(GlobalSharedPolicy))
                );
                if (globalPolicy && GlobalPolicyReader::TryReadActive(*globalPolicy))
                {
                    useGlobalPolicy = true;
                    shouldIntercept = true;
                    return true;
                }

                if (globalPolicy)
                {
                    HeapFree(GetProcessHeap(), 0u, globalPolicy);
                    globalPolicy = nullptr;
                }

                if (monitorOnly)
                    return false;
            }

            useGlobalPolicy = false;
            shouldIntercept = true;
            return true;
        }

        InterceptionPlan(const InterceptionPlan&) = delete;
        InterceptionPlan& operator=(const InterceptionPlan&) = delete;
    };

    static inline bool IsHelperTargetW(LPCWSTR appName, LPCWSTR cmdLine) noexcept
    {
        const auto matches = [](LPCWSTR text) noexcept {
            if (!text || !*text)
                return false;
            return StringUtils::ContainsInsensitiveW(text, L"VersionSpoofHelper32.exe") ||
                StringUtils::ContainsInsensitiveW(text, L"VersionSpoofHelper64.exe") ||
                StringUtils::ContainsInsensitiveW(text, L"VersionSpoof.exe") ||
                StringUtils::ContainsInsensitiveW(text, L"VersionSpoof.Service.exe");
        };
        return matches(appName) || matches(cmdLine);
    }

    static inline bool IsHelperTargetA(LPCSTR appName, LPCSTR cmdLine) noexcept
    {
        const auto matches = [](LPCSTR text) noexcept {
            if (!text || !*text)
                return false;
            return StringUtils::ContainsInsensitiveA(text, "VersionSpoofHelper32.exe") ||
                StringUtils::ContainsInsensitiveA(text, "VersionSpoofHelper64.exe") ||
                StringUtils::ContainsInsensitiveA(text, "VersionSpoof.exe") ||
                StringUtils::ContainsInsensitiveA(text, "VersionSpoof.Service.exe");
        };
        return matches(appName) || matches(cmdLine);
    }

    static inline PFN_CreateProcessW GetRawCreateProcessW() noexcept
    {
        if (s_kbCreateProcessWOrig)
            return s_kbCreateProcessWOrig;
        if (s_k32CreateProcessWOrig)
            return s_k32CreateProcessWOrig;
        return &CreateProcessW;
    }

    static inline void HandleGlobalChild(
        HANDLE hProcess,
        DWORD pid,
        const GlobalSharedPolicy& policy
    ) noexcept
    {
        wchar_t childPath[1024] = {};
        if (!ProcessInjector::QueryProcessImagePath(hProcess, childPath, ARRAYSIZE(childPath)))
            return;

        if (GlobalPolicyReader::IsVersionSpoofBinary(policy, childPath) ||
            GlobalPolicyReader::IsExcludedPath(policy, childPath))
        {
            return;
        }

        DWORD childSession = 0u;
        if (!ProcessIdToSessionId(pid, &childSession) || childSession == 0u)
            return;
        if (policy.targetSessionId > 0 && static_cast<int32_t>(childSession) != policy.targetSessionId)
            return;

        BrokerMode targetMode = BrokerMode::Skip;
        SpoofConfig childCfg = {};
        if (GlobalPolicyReader::IsLauncherExecutable(policy, childPath))
        {
            childCfg = policy.config;
            childCfg.active = true;
            targetMode = BrokerMode::LauncherOnly;
            childCfg.flags = static_cast<uint32_t>(
                SpoofFlags::MonitorChildrenOnly | SpoofFlags::PropagateToChildren
            );
        }
        else if ((GlobalPolicyReader::IsInWindowsDirectory(childPath) &&
                  !GlobalPolicyReader::IsAllowedWindowsTool(childPath)) ||
                 GlobalPolicyReader::IsInWindowsAppsDirectory(childPath))
        {
            return;
        }
        else
        {
            if (!GlobalPolicyReader::ResolveProfileForPath(policy, childPath, childCfg))
                return;
            if (childCfg.hook64Path[0] == L'\0')
                StringUtils::CopyWideTruncated(childCfg.hook64Path, ARRAYSIZE(childCfg.hook64Path), policy.config.hook64Path);
            if (childCfg.hook32Path[0] == L'\0')
                StringUtils::CopyWideTruncated(childCfg.hook32Path, ARRAYSIZE(childCfg.hook32Path), policy.config.hook32Path);
            if (childCfg.helper64Path[0] == L'\0')
                StringUtils::CopyWideTruncated(childCfg.helper64Path, ARRAYSIZE(childCfg.helper64Path), policy.config.helper64Path);
            if (childCfg.helper32Path[0] == L'\0')
                StringUtils::CopyWideTruncated(childCfg.helper32Path, ARRAYSIZE(childCfg.helper32Path), policy.config.helper32Path);
            targetMode = BrokerMode::FullSpoof;
            childCfg.active = true;
            childCfg.flags = (childCfg.flags | static_cast<uint32_t>(SpoofFlags::PropagateToChildren))
                & ~static_cast<uint32_t>(SpoofFlags::MonitorChildrenOnly);
        }

        DWORD mitigationErr = ERROR_SUCCESS;
        if (ProcessInjector::IsMitigationBlocked(hProcess, mitigationErr) ||
            ProcessInjector::IsSandboxedProcess(hProcess))
            return;

        uint64_t createdTime = 0ull;
        ProcessInjector::QueryProcessCreatedTime(hProcess, createdTime);

        const uint32_t targetArch = ProcessInjector::DetectProcessArchitecture(hProcess);
        if (targetArch != 64u && targetArch != 32u)
            return;

        LPCWSTR dllPath = (targetArch == 64u) ? childCfg.hook64Path : childCfg.hook32Path;
        if (targetArch == ProcessInjector::CurrentArch())
        {
            DWORD brokerErr = ERROR_SUCCESS;
            if (ProcessInjector::SendBrokerInjectRequest(
                    pid,
                    GetCurrentProcessId(),
                    createdTime,
                    targetMode,
                    750u,
                    &brokerErr))
            {
                return;
            }

            if (dllPath && *dllPath)
            {
                DWORD injectErr = ERROR_SUCCESS;
                ProcessInjector::InjectDllSameArch(
                    hProcess,
                    dllPath,
                    &injectErr,
                    &childCfg,
                    policy.leaseMilliseconds
                );
            }
            return;
        }

        DWORD brokerErr = ERROR_SUCCESS;
        if (!ProcessInjector::SendBrokerInjectRequest(
                pid,
                GetCurrentProcessId(),
                createdTime,
                targetMode,
                1500u,
                &brokerErr))
        {
            LPCWSTR helperPath = (targetArch == 64u) ? childCfg.helper64Path : childCfg.helper32Path;
            if (helperPath && *helperPath && dllPath && *dllPath)
            {
                DWORD helperErr = ERROR_SUCCESS;
                ProcessInjector::InjectViaHelper(
                    helperPath,
                    pid,
                    dllPath,
                    &helperErr,
                    GetRawCreateProcessW(),
                    &childCfg,
                    policy.leaseMilliseconds
                );
            }
        }
    }

    static inline void HandleInjectCreatedChild(
        const InterceptionPlan& plan,
        LPPROCESS_INFORMATION lpProcessInformation,
        bool callerWantedSuspended
    ) noexcept
    {
        if (!lpProcessInformation || !lpProcessInformation->hProcess)
            return;

        if (callerWantedSuspended)
        {
            if (lpProcessInformation->hThread)
            {
                RecordPendingSuspended(
                    lpProcessInformation->hThread,
                    lpProcessInformation->hProcess,
                    lpProcessInformation->dwProcessId
                );
            }
            return;
        }

        if (plan.useGlobalPolicy && plan.globalPolicy)
        {
            HandleGlobalChild(
                lpProcessInformation->hProcess,
                lpProcessInformation->dwProcessId,
                *plan.globalPolicy
            );
        }
        else
        {
            ProcessInjector::InjectIntoChildProcess(
                lpProcessInformation->hProcess,
                lpProcessInformation->dwProcessId,
                plan.localCfg,
                nullptr,
                nullptr,
                GetRawCreateProcessW()
            );
        }

        if (!callerWantedSuspended && lpProcessInformation->hThread)
        {
            ResumeThread(lpProcessInformation->hThread);
        }
    }

    static inline BOOL HandleCreateProcessInternalW(
        HANDLE hUserToken,
        LPCWSTR lpApplicationName,
        LPWSTR lpCommandLine,
        LPSECURITY_ATTRIBUTES lpProcessAttributes,
        LPSECURITY_ATTRIBUTES lpThreadAttributes,
        BOOL bInheritHandles,
        DWORD dwCreationFlags,
        LPVOID lpEnvironment,
        LPCWSTR lpCurrentDirectory,
        LPSTARTUPINFOW lpStartupInfo,
        LPPROCESS_INFORMATION lpProcessInformation,
        PHANDLE hNewToken
    ) noexcept
    {
        RecursionGuard guard;
        if (guard.IsReentering() || !lpProcessInformation || IsHelperTargetW(lpApplicationName, lpCommandLine))
        {
            return s_kbCreateProcessInternalWOrig(
                hUserToken, lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
                bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
                lpStartupInfo, lpProcessInformation, hNewToken
            );
        }

        InterceptionPlan plan;
        if (!plan.Prepare())
        {
            SetLastError(guard.savedLastError);
            return s_kbCreateProcessInternalWOrig(
                hUserToken, lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
                bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
                lpStartupInfo, lpProcessInformation, hNewToken
            );
        }

        const bool callerWantedSuspended = (dwCreationFlags & CREATE_SUSPENDED) != 0u;
        const DWORD modifiedFlags = dwCreationFlags | CREATE_SUSPENDED;

        const BOOL ok = s_kbCreateProcessInternalWOrig(
            hUserToken, lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
            bInheritHandles, modifiedFlags, lpEnvironment, lpCurrentDirectory,
            lpStartupInfo, lpProcessInformation, hNewToken
        );
        const DWORD createErr = GetLastError();

        if (ok && lpProcessInformation && lpProcessInformation->hProcess)
        {
            HandleInjectCreatedChild(plan, lpProcessInformation, callerWantedSuspended);
        }

        SetLastError(createErr);
        return ok;
    }

    static inline BOOL HandleCreateProcessW(
        PFN_CreateProcessW origFn,
        LPCWSTR lpApplicationName,
        LPWSTR lpCommandLine,
        LPSECURITY_ATTRIBUTES lpProcessAttributes,
        LPSECURITY_ATTRIBUTES lpThreadAttributes,
        BOOL bInheritHandles,
        DWORD dwCreationFlags,
        LPVOID lpEnvironment,
        LPCWSTR lpCurrentDirectory,
        LPSTARTUPINFOW lpStartupInfo,
        LPPROCESS_INFORMATION lpProcessInformation
    ) noexcept
    {
        RecursionGuard guard;
        if (guard.IsReentering() || !lpProcessInformation || IsHelperTargetW(lpApplicationName, lpCommandLine))
        {
            return origFn(
                lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
                bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
                lpStartupInfo, lpProcessInformation
            );
        }

        InterceptionPlan plan;
        if (!plan.Prepare())
        {
            SetLastError(guard.savedLastError);
            return origFn(
                lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
                bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
                lpStartupInfo, lpProcessInformation
            );
        }

        const bool callerWantedSuspended = (dwCreationFlags & CREATE_SUSPENDED) != 0u;
        const DWORD modifiedFlags = dwCreationFlags | CREATE_SUSPENDED;

        const BOOL ok = origFn(
            lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
            bInheritHandles, modifiedFlags, lpEnvironment, lpCurrentDirectory,
            lpStartupInfo, lpProcessInformation
        );
        const DWORD createErr = GetLastError();

        if (ok && lpProcessInformation && lpProcessInformation->hProcess)
        {
            HandleInjectCreatedChild(plan, lpProcessInformation, callerWantedSuspended);
        }

        SetLastError(createErr);
        return ok;
    }

    static inline BOOL HandleCreateProcessA(
        PFN_CreateProcessA origFn,
        LPCSTR lpApplicationName,
        LPSTR lpCommandLine,
        LPSECURITY_ATTRIBUTES lpProcessAttributes,
        LPSECURITY_ATTRIBUTES lpThreadAttributes,
        BOOL bInheritHandles,
        DWORD dwCreationFlags,
        LPVOID lpEnvironment,
        LPCSTR lpCurrentDirectory,
        LPSTARTUPINFOA lpStartupInfo,
        LPPROCESS_INFORMATION lpProcessInformation
    ) noexcept
    {
        RecursionGuard guard;
        if (guard.IsReentering() || !lpProcessInformation || IsHelperTargetA(lpApplicationName, lpCommandLine))
        {
            return origFn(
                lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
                bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
                lpStartupInfo, lpProcessInformation
            );
        }

        InterceptionPlan plan;
        if (!plan.Prepare())
        {
            SetLastError(guard.savedLastError);
            return origFn(
                lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
                bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
                lpStartupInfo, lpProcessInformation
            );
        }

        const bool callerWantedSuspended = (dwCreationFlags & CREATE_SUSPENDED) != 0u;
        const DWORD modifiedFlags = dwCreationFlags | CREATE_SUSPENDED;

        const BOOL ok = origFn(
            lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
            bInheritHandles, modifiedFlags, lpEnvironment, lpCurrentDirectory,
            lpStartupInfo, lpProcessInformation
        );
        const DWORD createErr = GetLastError();

        if (ok && lpProcessInformation && lpProcessInformation->hProcess)
        {
            HandleInjectCreatedChild(plan, lpProcessInformation, callerWantedSuspended);
        }

        SetLastError(createErr);
        return ok;
    }

    static BOOL WINAPI CreateProcessInternalW_hook(
        HANDLE hUserToken,
        LPCWSTR lpApplicationName,
        LPWSTR lpCommandLine,
        LPSECURITY_ATTRIBUTES lpProcessAttributes,
        LPSECURITY_ATTRIBUTES lpThreadAttributes,
        BOOL bInheritHandles,
        DWORD dwCreationFlags,
        LPVOID lpEnvironment,
        LPCWSTR lpCurrentDirectory,
        LPSTARTUPINFOW lpStartupInfo,
        LPPROCESS_INFORMATION lpProcessInformation,
        PHANDLE hNewToken
    )
    {
        return HandleCreateProcessInternalW(
            hUserToken, lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
            bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
            lpStartupInfo, lpProcessInformation, hNewToken
        );
    }

    static BOOL WINAPI CreateProcessW_kb_hook(
        LPCWSTR lpApplicationName,
        LPWSTR lpCommandLine,
        LPSECURITY_ATTRIBUTES lpProcessAttributes,
        LPSECURITY_ATTRIBUTES lpThreadAttributes,
        BOOL bInheritHandles,
        DWORD dwCreationFlags,
        LPVOID lpEnvironment,
        LPCWSTR lpCurrentDirectory,
        LPSTARTUPINFOW lpStartupInfo,
        LPPROCESS_INFORMATION lpProcessInformation
    )
    {
        return HandleCreateProcessW(
            s_kbCreateProcessWOrig,
            lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
            bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
            lpStartupInfo, lpProcessInformation
        );
    }

    static BOOL WINAPI CreateProcessA_kb_hook(
        LPCSTR lpApplicationName,
        LPSTR lpCommandLine,
        LPSECURITY_ATTRIBUTES lpProcessAttributes,
        LPSECURITY_ATTRIBUTES lpThreadAttributes,
        BOOL bInheritHandles,
        DWORD dwCreationFlags,
        LPVOID lpEnvironment,
        LPCSTR lpCurrentDirectory,
        LPSTARTUPINFOA lpStartupInfo,
        LPPROCESS_INFORMATION lpProcessInformation
    )
    {
        return HandleCreateProcessA(
            s_kbCreateProcessAOrig,
            lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
            bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
            lpStartupInfo, lpProcessInformation
        );
    }

    static BOOL WINAPI CreateProcessW_k32_hook(
        LPCWSTR lpApplicationName,
        LPWSTR lpCommandLine,
        LPSECURITY_ATTRIBUTES lpProcessAttributes,
        LPSECURITY_ATTRIBUTES lpThreadAttributes,
        BOOL bInheritHandles,
        DWORD dwCreationFlags,
        LPVOID lpEnvironment,
        LPCWSTR lpCurrentDirectory,
        LPSTARTUPINFOW lpStartupInfo,
        LPPROCESS_INFORMATION lpProcessInformation
    )
    {
        return HandleCreateProcessW(
            s_k32CreateProcessWOrig,
            lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
            bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
            lpStartupInfo, lpProcessInformation
        );
    }

    static BOOL WINAPI CreateProcessA_k32_hook(
        LPCSTR lpApplicationName,
        LPSTR lpCommandLine,
        LPSECURITY_ATTRIBUTES lpProcessAttributes,
        LPSECURITY_ATTRIBUTES lpThreadAttributes,
        BOOL bInheritHandles,
        DWORD dwCreationFlags,
        LPVOID lpEnvironment,
        LPCSTR lpCurrentDirectory,
        LPSTARTUPINFOA lpStartupInfo,
        LPPROCESS_INFORMATION lpProcessInformation
    )
    {
        return HandleCreateProcessA(
            s_k32CreateProcessAOrig,
            lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
            bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
            lpStartupInfo, lpProcessInformation
        );
    }
};

}
