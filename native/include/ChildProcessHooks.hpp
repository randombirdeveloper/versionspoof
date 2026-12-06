#pragma once

#include "SpoofConfig.hpp"
#include "ProcessInjector.hpp"
#include <MinHook.h>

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

        HMODULE hKernelBase = GetModuleHandleW(L"kernelbase.dll");
        HMODULE hKernel32   = GetModuleHandleW(L"kernel32.dll");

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
    }

private:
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

    static inline PFN_CreateProcessW s_kbCreateProcessWOrig  = nullptr;
    static inline PFN_CreateProcessA s_kbCreateProcessAOrig  = nullptr;
    static inline PFN_CreateProcessW s_k32CreateProcessWOrig = nullptr;
    static inline PFN_CreateProcessA s_k32CreateProcessAOrig = nullptr;
    static inline DWORD s_tlsSlot = TLS_OUT_OF_INDEXES;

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

    static inline bool IsHelperTargetW(LPCWSTR appName, LPCWSTR cmdLine) noexcept
    {
        if (appName &&
            (StringUtils::ContainsInsensitiveW(appName, L"VersionSpoofHelper32.exe") ||
             StringUtils::ContainsInsensitiveW(appName, L"VersionSpoofHelper64.exe")))
        {
            return true;
        }
        if (cmdLine &&
            (StringUtils::ContainsInsensitiveW(cmdLine, L"VersionSpoofHelper32.exe") ||
             StringUtils::ContainsInsensitiveW(cmdLine, L"VersionSpoofHelper64.exe")))
        {
            return true;
        }
        return false;
    }

    static inline bool IsHelperTargetA(LPCSTR appName, LPCSTR cmdLine) noexcept
    {
        if (appName &&
            (StringUtils::ContainsInsensitiveA(appName, "VersionSpoofHelper32.exe") ||
             StringUtils::ContainsInsensitiveA(appName, "VersionSpoofHelper64.exe")))
        {
            return true;
        }
        if (cmdLine &&
            (StringUtils::ContainsInsensitiveA(cmdLine, "VersionSpoofHelper32.exe") ||
             StringUtils::ContainsInsensitiveA(cmdLine, "VersionSpoofHelper64.exe")))
        {
            return true;
        }
        return false;
    }

    static inline PFN_CreateProcessW GetRawCreateProcessW() noexcept
    {
        if (s_kbCreateProcessWOrig)
            return s_kbCreateProcessWOrig;
        if (s_k32CreateProcessWOrig)
            return s_k32CreateProcessWOrig;
        return &CreateProcessW;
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
        if (guard.IsReentering() || IsHelperTargetW(lpApplicationName, lpCommandLine))
        {
            return origFn(
                lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
                bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
                lpStartupInfo, lpProcessInformation
            );
        }

        SpoofConfig cfg = {};
        if (!SpoofConfigStore::GetSnapshot(cfg) || !cfg.HasFlag(SpoofFlags::PropagateToChildren))
        {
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
            ProcessInjector::InjectIntoChildProcess(
                lpProcessInformation->hProcess,
                lpProcessInformation->dwProcessId,
                cfg,
                nullptr,
                nullptr,
                GetRawCreateProcessW()
            );

            if (!callerWantedSuspended && lpProcessInformation->hThread)
            {
                ResumeThread(lpProcessInformation->hThread);
            }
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
        if (guard.IsReentering() || IsHelperTargetA(lpApplicationName, lpCommandLine))
        {
            return origFn(
                lpApplicationName, lpCommandLine, lpProcessAttributes, lpThreadAttributes,
                bInheritHandles, dwCreationFlags, lpEnvironment, lpCurrentDirectory,
                lpStartupInfo, lpProcessInformation
            );
        }

        SpoofConfig cfg = {};
        if (!SpoofConfigStore::GetSnapshot(cfg) || !cfg.HasFlag(SpoofFlags::PropagateToChildren))
        {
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
            ProcessInjector::InjectIntoChildProcess(
                lpProcessInformation->hProcess,
                lpProcessInformation->dwProcessId,
                cfg,
                nullptr,
                nullptr,
                GetRawCreateProcessW()
            );

            if (!callerWantedSuspended && lpProcessInformation->hThread)
            {
                ResumeThread(lpProcessInformation->hThread);
            }
        }

        SetLastError(createErr);
        return ok;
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
