#include "HookControl.hpp"
#include "GlobalPolicyShared.hpp"
#include "PebSpoofer.hpp"
#include "OsVersionHooks.hpp"
#include "RegistryHooks.hpp"
#include "FileVersionHooks.hpp"
#include "ChildProcessHooks.hpp"
#include "WmiHooks.hpp"
#include <MinHook.h>

BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpvReserved);

namespace vspoof {

class HookController {
public:
    static inline DWORD Control(HookControlRequest& request) noexcept
    {
        if (request.size != sizeof(request) || request.version != 1u)
            return ERROR_REVISION_MISMATCH;
        AcquireSRWLockExclusive(&s_controlLock);
        DWORD error = ERROR_SUCCESS;
        if (request.operation == HookOperation::ApplyEnvironment)
        {
            if (SpoofConfigLoader::LoadFromEnvironment(request.config))
                request.operation = HookOperation::Apply;
            else
            {
                ReleaseSRWLockExclusive(&s_controlLock);
                return ERROR_INVALID_DATA;
            }
        }
        if (request.leaseMilliseconds > 300000u)
        {
            ReleaseSRWLockExclusive(&s_controlLock);
            return ERROR_INVALID_PARAMETER;
        }
        if (request.operation == HookOperation::Apply)
        {
            if (!ValidateControlConfig(request.config))
                error = ERROR_INVALID_PARAMETER;
            else if (s_minHookInitialized && request.config.flags != s_installedFlags)
                error = ERROR_NOT_SUPPORTED;
            else
            {
                auto cfg = request.config;
                SpoofConfigLoader::FormatVersionStrings(cfg);
                if (!s_minHookInitialized)
                {
                    if (MH_Initialize() != MH_OK)
                        error = ERROR_DLL_INIT_FAILED;
                    else
                    {
                        HMODULE pinnedSelf = nullptr;
                        if (!GetModuleHandleExW(
                                GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
                                reinterpret_cast<LPCWSTR>(&DllMain),
                                &pinnedSelf))
                        {
                            const DWORD pinErr = GetLastError();
                            MH_Uninitialize();
                            error = pinErr ? pinErr : ERROR_DLL_INIT_FAILED;
                        }
                        else
                        {
                            s_minHookInitialized = true;
                            s_installedFlags = cfg.flags;
                            if (cfg.HasFlag(SpoofFlags::MonitorChildrenOnly))
                            {
                                if (!ChildProcessHooks::Install())
                                    error = ERROR_DLL_INIT_FAILED;
                            }
                            else
                            {
                                OsVersionHooks::Install(cfg);
                                if (!WmiHooks::Install())
                                    error = ERROR_DLL_INIT_FAILED;
                                if (error == ERROR_SUCCESS && cfg.HasFlag(SpoofFlags::SpoofRegistry) && !RegistryHooks::Install())
                                    error = ERROR_DLL_INIT_FAILED;
                                if (error == ERROR_SUCCESS && cfg.HasFlag(SpoofFlags::SpoofSystemFiles))
                                    FileVersionHooks::Install();
                                if (error == ERROR_SUCCESS && cfg.HasFlag(SpoofFlags::PropagateToChildren) && !ChildProcessHooks::Install())
                                    error = ERROR_DLL_INIT_FAILED;
                            }
                            if (error == ERROR_SUCCESS)
                            {
                                if (MH_EnableHook(MH_ALL_HOOKS) == MH_OK)
                                {
                                    s_hooksEnabled = true;
                                    if (!cfg.HasFlag(SpoofFlags::MonitorChildrenOnly))
                                        WmiHooks::SetDynamicAttachAllowed(true);
                                }
                                else
                                {
                                    error = ERROR_DLL_INIT_FAILED;
                                }
                            }
                            if (error != ERROR_SUCCESS)
                            {
                                WmiHooks::SetDynamicAttachAllowed(false);
                                MH_DisableHook(MH_ALL_HOOKS);
                                MH_Uninitialize();
                                FileVersionHooks::ClearTrackedBlocks();
                                OsVersionHooks::Cleanup();
                                RegistryHooks::Cleanup();
                                ChildProcessHooks::Cleanup();
                                WmiHooks::Cleanup();
                                s_hooksEnabled = false;
                                s_minHookInitialized = false;
                                s_installedFlags = 0u;
                            }
                        }
                    }
                }
                else if (!s_hooksEnabled)
                {
                    if (MH_EnableHook(MH_ALL_HOOKS) == MH_OK)
                    {
                        s_hooksEnabled = true;
                        if ((s_installedFlags & static_cast<uint32_t>(SpoofFlags::MonitorChildrenOnly)) == 0u)
                            WmiHooks::SetDynamicAttachAllowed(true);
                    }
                    else
                    {
                        error = ERROR_DLL_INIT_FAILED;
                    }
                }
                if (error == ERROR_SUCCESS)
                {
                    if (!cfg.HasFlag(SpoofFlags::MonitorChildrenOnly) &&
                        cfg.HasFlag(SpoofFlags::SpoofPeb) && !PebSpoofer::Apply(cfg))
                        error = ERROR_INVALID_DATA;
                    if (error == ERROR_SUCCESS && request.leaseMilliseconds && !s_leaseTimer)
                    {
                        HMODULE pinned = nullptr;
                        if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
                                reinterpret_cast<LPCWSTR>(&LeaseExpired), &pinned) ||
                            !CreateTimerQueueTimer(&s_leaseTimer, nullptr, &LeaseExpired, nullptr, 1000u, 1000u, WT_EXECUTEDEFAULT))
                            error = GetLastError();
                    }
                    if (error != ERROR_SUCCESS)
                        PebSpoofer::Restore();
                    if (error == ERROR_SUCCESS)
                    {
                        s_expiresAt = request.leaseMilliseconds ? GetTickCount64() + request.leaseMilliseconds : 0u;
                        const bool globalManaged = (request.leaseMilliseconds != 0u) || cfg.HasFlag(SpoofFlags::MonitorChildrenOnly);
                        if (!SpoofConfigStore::Set(cfg, globalManaged))
                        {
                            error = ERROR_NOT_ENOUGH_MEMORY;
                            SpoofConfigStore::Clear();
                            PebSpoofer::Restore();
                        }
                    }
                }
            }
        }
        else if (request.operation == HookOperation::Deactivate)
        {
            s_expiresAt = 0u;
            SpoofConfigStore::Clear();
            PebSpoofer::Restore();
            if (s_minHookInitialized && s_hooksEnabled)
            {
                WmiHooks::SetDynamicAttachAllowed(false);
                MH_DisableHook(MH_ALL_HOOKS);
                s_hooksEnabled = false;
            }
        }
        else if (request.operation != HookOperation::Query)
            error = ERROR_INVALID_FUNCTION;
        SpoofConfig snapshot = {};
        request.active = SpoofConfigStore::GetSnapshot(snapshot) ? 1u : 0u;
        if (request.active && error == ERROR_SUCCESS && !snapshot.HasFlag(SpoofFlags::MonitorChildrenOnly))
        {
            using ReadVersion = NTSTATUS (NTAPI *)(PRTL_OSVERSIONINFOW);
            const auto read = reinterpret_cast<ReadVersion>(GetProcAddress(GetModuleHandleW(L"ntdll.dll"), "RtlGetVersion"));
            RTL_OSVERSIONINFOW observed = {};
            observed.dwOSVersionInfoSize = sizeof(observed);
            if (!read || read(&observed) != 0 || observed.dwMajorVersion != snapshot.major ||
                observed.dwMinorVersion != snapshot.minor || observed.dwBuildNumber != snapshot.build)
                error = ERROR_INVALID_DATA;
        }
        request.configuredFlags = s_installedFlags;
        request.error = error;
        ReleaseSRWLockExclusive(&s_controlLock);
        return error;
    }

    static inline void Detach(bool processTerminating) noexcept
    {
        if (processTerminating)
            return;
        AcquireSRWLockExclusive(&s_controlLock);
        s_expiresAt = 0u;
        PebSpoofer::Restore();
        SpoofConfigStore::Clear();
        GlobalPolicyReader::Cleanup();

        if (s_minHookInitialized)
        {
            WmiHooks::SetDynamicAttachAllowed(false);
            MH_DisableHook(MH_ALL_HOOKS);
            MH_Uninitialize();
            FileVersionHooks::ClearTrackedBlocks();
            OsVersionHooks::Cleanup();
            RegistryHooks::Cleanup();
            ChildProcessHooks::Cleanup();
            WmiHooks::Cleanup();
            s_minHookInitialized = false;
            s_hooksEnabled = false;
            s_installedFlags = 0u;
        }
        ReleaseSRWLockExclusive(&s_controlLock);
    }

private:
    static void CALLBACK LeaseExpired(void*, BOOLEAN) noexcept
    {
        AcquireSRWLockExclusive(&s_controlLock);
        if (s_expiresAt && GetTickCount64() >= s_expiresAt)
        {
            s_expiresAt = 0u;
            SpoofConfigStore::Clear();
            PebSpoofer::Restore();
        }
        ReleaseSRWLockExclusive(&s_controlLock);
    }

    static inline HANDLE s_leaseTimer = nullptr;
    static inline ULONGLONG s_expiresAt = 0u;
    static inline bool s_minHookInitialized = false;
    static inline bool s_hooksEnabled = false;
    static inline uint32_t s_installedFlags = 0u;
    static inline SRWLOCK s_controlLock = SRWLOCK_INIT;
};

}

extern "C" __declspec(dllexport) DWORD WINAPI VsControl(void* parameter)
{
    if (!parameter)
        return ERROR_INVALID_PARAMETER;
    auto& request = *static_cast<vspoof::HookControlRequest*>(parameter);
    return vspoof::HookController::Control(request);
}

BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpvReserved)
{
    switch (fdwReason)
    {
    case DLL_PROCESS_ATTACH:
        DisableThreadLibraryCalls(hinstDLL);

        break;

    case DLL_PROCESS_DETACH:
        vspoof::HookController::Detach(lpvReserved != nullptr);
        break;

    default:
        break;
    }

    return TRUE;
}
