#pragma once

#include "SpoofConfig.hpp"
#include <winternl.h>
#include <MinHook.h>
#include <atomic>

namespace vspoof {

class OsVersionHooks {
public:
    static inline void Install(const SpoofConfig& cfg) noexcept
    {
        HMODULE hKernelBase = GetModuleHandleW(L"kernelbase.dll");
        HMODULE hKernel32   = GetModuleHandleW(L"kernel32.dll");
        HMODULE hNtDll      = GetModuleHandleW(L"ntdll.dll");

        HookProcPreferred(hKernelBase, hKernel32, "GetVersionExW",
            reinterpret_cast<LPVOID>(&GetVersionExW_hook),
            reinterpret_cast<LPVOID*>(&s_getVersionExWOrig));

        HookProcPreferred(hKernelBase, hKernel32, "GetVersionExA",
            reinterpret_cast<LPVOID>(&GetVersionExA_hook),
            reinterpret_cast<LPVOID*>(&s_getVersionExAOrig));

        HookProcPreferred(hKernelBase, hKernel32, "GetVersion",
            reinterpret_cast<LPVOID>(&GetVersion_hook),
            reinterpret_cast<LPVOID*>(&s_getVersionOrig));

        if (hNtDll)
        {
            HookProc(hNtDll, "RtlGetVersion",
                reinterpret_cast<LPVOID>(&RtlGetVersion_hook),
                reinterpret_cast<LPVOID*>(&s_rtlGetVersionOrig));

            HookProc(hNtDll, "RtlGetNtVersionNumbers",
                reinterpret_cast<LPVOID>(&RtlGetNtVersionNumbers_hook),
                reinterpret_cast<LPVOID*>(&s_rtlGetNtVersionNumbersOrig));

            HookProc(hNtDll, "RtlGetDeviceFamilyInfoEnum",
                reinterpret_cast<LPVOID>(&RtlGetDeviceFamilyInfoEnum_hook),
                reinterpret_cast<LPVOID*>(&s_rtlGetDeviceFamilyInfoEnumOrig));

            HookProc(hNtDll, "RtlVerifyVersionInfo",
                reinterpret_cast<LPVOID>(&RtlVerifyVersionInfo_hook),
                reinterpret_cast<LPVOID*>(&s_rtlVerifyVersionInfoOrig));
        }

        s_brandingEnabled.store(cfg.HasFlag(SpoofFlags::SpoofBranding), std::memory_order_release);
        if (cfg.HasFlag(SpoofFlags::SpoofBranding))
        {
            if (!GetModuleHandleW(L"winbrand.dll") && GetModuleHandleW(L"shell32.dll"))
            {
                LoadLibraryW(L"winbrand.dll");
            }
        }
        TryAttachBranding(false);
        TryAttachNetApi(false);
    }

    static inline void SetDynamicAttachAllowed(bool allowed) noexcept
    {
        s_dynamicAttachAllowed.store(allowed, std::memory_order_release);
        if (!allowed)
        {
            AcquireSRWLockExclusive(&s_attachLock);
            ReleaseSRWLockExclusive(&s_attachLock);
        }
    }

    static inline void TryAttachBranding(bool enableImmediately) noexcept
    {
        if (!s_brandingEnabled.load(std::memory_order_acquire))
            return;
        if (enableImmediately && !s_dynamicAttachAllowed.load(std::memory_order_acquire))
            return;

        HMODULE hWinBrand = GetModuleHandleW(L"winbrand.dll");
        if (!hWinBrand)
            return;

        if (s_brandingHooked.load(std::memory_order_acquire) &&
            s_brandingModule.load(std::memory_order_acquire) == hWinBrand)
            return;

        LPVOID target = reinterpret_cast<LPVOID>(GetProcAddress(hWinBrand, "BrandingFormatString"));
        if (!target || !PinModuleForAddress(target))
            return;

        AcquireSRWLockExclusive(&s_attachLock);
        if ((!enableImmediately || s_dynamicAttachAllowed.load(std::memory_order_acquire)) &&
            (!s_brandingHooked.load(std::memory_order_relaxed) ||
             s_brandingModule.load(std::memory_order_relaxed) != hWinBrand) &&
            s_brandingEnabled.load(std::memory_order_relaxed))
        {
            if (s_brandingHooked.load(std::memory_order_relaxed) && s_brandingTarget == target)
            {
                s_brandingModule.store(hWinBrand, std::memory_order_release);
            }
            else
            {
                if (s_brandingModule.load(std::memory_order_relaxed) != hWinBrand)
                {
                    s_brandingTarget = nullptr;
                    s_brandingHooked.store(false, std::memory_order_release);
                }
                if (MH_CreateHook(
                        target,
                        reinterpret_cast<LPVOID>(&BrandingFormatString_hook),
                        reinterpret_cast<LPVOID*>(&s_brandingFormatStringOrig)) == MH_OK)
                {
                    if (enableImmediately)
                        MH_EnableHook(target);
                    s_brandingTarget = target;
                    s_brandingModule.store(hWinBrand, std::memory_order_release);
                    s_brandingHooked.store(true, std::memory_order_release);
                }
            }
        }
        ReleaseSRWLockExclusive(&s_attachLock);
    }

    static inline void TryAttachNetApi(bool enableImmediately) noexcept
    {
        if (enableImmediately && !s_dynamicAttachAllowed.load(std::memory_order_acquire))
            return;

        HMODULE hWksCli = GetModuleHandleW(L"wkscli.dll");
        HMODULE hSrvCli = GetModuleHandleW(L"srvcli.dll");
        HMODULE hNetApi = (!hWksCli || !hSrvCli)
            ? GetModuleHandleW(L"netapi32.dll")
            : nullptr;

        HMODULE wkstaMod = nullptr;
        LPVOID wkstaTarget = nullptr;
        if (hWksCli)
        {
            wkstaTarget = reinterpret_cast<LPVOID>(GetProcAddress(hWksCli, "NetWkstaGetInfo"));
            if (wkstaTarget)
                wkstaMod = hWksCli;
        }
        if (!wkstaTarget && hNetApi)
        {
            wkstaTarget = reinterpret_cast<LPVOID>(GetProcAddress(hNetApi, "NetWkstaGetInfo"));
            if (wkstaTarget)
                wkstaMod = hNetApi;
        }

        HMODULE serverMod = nullptr;
        LPVOID serverTarget = nullptr;
        if (hSrvCli)
        {
            serverTarget = reinterpret_cast<LPVOID>(GetProcAddress(hSrvCli, "NetServerGetInfo"));
            if (serverTarget)
                serverMod = hSrvCli;
        }
        if (!serverTarget && hNetApi)
        {
            serverTarget = reinterpret_cast<LPVOID>(GetProcAddress(hNetApi, "NetServerGetInfo"));
            if (serverTarget)
                serverMod = hNetApi;
        }

        const bool needWksta = wkstaMod && wkstaTarget &&
            (!s_wkstaHooked.load(std::memory_order_acquire) ||
             s_wkstaModule.load(std::memory_order_acquire) != wkstaMod);
        const bool needServer = serverMod && serverTarget &&
            (!s_serverHooked.load(std::memory_order_acquire) ||
             s_serverModule.load(std::memory_order_acquire) != serverMod);

        if (!needWksta && !needServer)
            return;

        if (!needWksta || !PinModuleForAddress(wkstaTarget))
        {
            wkstaMod = nullptr;
            wkstaTarget = nullptr;
        }
        if (!needServer || !PinModuleForAddress(serverTarget))
        {
            serverMod = nullptr;
            serverTarget = nullptr;
        }

        if (!wkstaMod && !serverMod)
            return;

        AcquireSRWLockExclusive(&s_attachLock);
        if (enableImmediately && !s_dynamicAttachAllowed.load(std::memory_order_acquire))
        {
            ReleaseSRWLockExclusive(&s_attachLock);
            return;
        }

        if (wkstaMod &&
            (!s_wkstaHooked.load(std::memory_order_relaxed) ||
             s_wkstaModule.load(std::memory_order_relaxed) != wkstaMod))
        {
            if (s_wkstaHooked.load(std::memory_order_relaxed) && s_wkstaTarget == wkstaTarget)
            {
                s_wkstaModule.store(wkstaMod, std::memory_order_release);
            }
            else
            {
                if (s_wkstaModule.load(std::memory_order_relaxed) != wkstaMod)
                {
                    s_wkstaTarget = nullptr;
                    s_wkstaHooked.store(false, std::memory_order_release);
                }
                if (MH_CreateHook(
                        wkstaTarget,
                        reinterpret_cast<LPVOID>(&NetWkstaGetInfo_hook),
                        reinterpret_cast<LPVOID*>(&s_netWkstaGetInfoOrig)) == MH_OK)
                {
                    if (enableImmediately)
                        MH_EnableHook(wkstaTarget);
                    s_wkstaTarget = wkstaTarget;
                    s_wkstaModule.store(wkstaMod, std::memory_order_release);
                    s_wkstaHooked.store(true, std::memory_order_release);
                }
            }
        }

        if (serverMod &&
            (!s_serverHooked.load(std::memory_order_relaxed) ||
             s_serverModule.load(std::memory_order_relaxed) != serverMod))
        {
            if (s_serverHooked.load(std::memory_order_relaxed) && s_serverTarget == serverTarget)
            {
                s_serverModule.store(serverMod, std::memory_order_release);
            }
            else
            {
                if (s_serverModule.load(std::memory_order_relaxed) != serverMod)
                {
                    s_serverTarget = nullptr;
                    s_serverHooked.store(false, std::memory_order_release);
                }
                if (MH_CreateHook(
                        serverTarget,
                        reinterpret_cast<LPVOID>(&NetServerGetInfo_hook),
                        reinterpret_cast<LPVOID*>(&s_netServerGetInfoOrig)) == MH_OK)
                {
                    if (enableImmediately)
                        MH_EnableHook(serverTarget);
                    s_serverTarget = serverTarget;
                    s_serverModule.store(serverMod, std::memory_order_release);
                    s_serverHooked.store(true, std::memory_order_release);
                }
            }
        }
        ReleaseSRWLockExclusive(&s_attachLock);
    }

    static inline void Cleanup() noexcept
    {
        s_dynamicAttachAllowed.store(false, std::memory_order_release);
        AcquireSRWLockExclusive(&s_attachLock);
        s_brandingEnabled.store(false, std::memory_order_release);
        s_brandingHooked.store(false, std::memory_order_release);
        s_wkstaHooked.store(false, std::memory_order_release);
        s_serverHooked.store(false, std::memory_order_release);
        s_brandingModule.store(nullptr, std::memory_order_release);
        s_wkstaModule.store(nullptr, std::memory_order_release);
        s_serverModule.store(nullptr, std::memory_order_release);
        s_brandingTarget = nullptr;
        s_wkstaTarget = nullptr;
        s_serverTarget = nullptr;
        s_getVersionExWOrig = nullptr;
        s_getVersionExAOrig = nullptr;
        s_getVersionOrig = nullptr;
        s_rtlGetVersionOrig = nullptr;
        s_rtlGetNtVersionNumbersOrig = nullptr;
        s_rtlGetDeviceFamilyInfoEnumOrig = nullptr;
        s_rtlVerifyVersionInfoOrig = nullptr;
        s_brandingFormatStringOrig = nullptr;
        s_netWkstaGetInfoOrig = nullptr;
        s_netServerGetInfoOrig = nullptr;
        ReleaseSRWLockExclusive(&s_attachLock);
    }

private:
    static constexpr NTSTATUS kStatusSuccess          = static_cast<NTSTATUS>(0x00000000L);
    static constexpr NTSTATUS kStatusInvalidParameter = static_cast<NTSTATUS>(0xC000000DL);
    static constexpr NTSTATUS kStatusRevisionMismatch = static_cast<NTSTATUS>(0xC0000059L);

    struct WkstaInfo100 {
        DWORD platformId;
        LPWSTR computerName;
        LPWSTR lanGroup;
        DWORD verMajor;
        DWORD verMinor;
    };

    struct ServerInfo101 {
        DWORD platformId;
        LPWSTR name;
        DWORD versionMajor;
        DWORD versionMinor;
        DWORD type;
        LPWSTR comment;
    };

#if defined(_WIN64)
    static_assert(sizeof(WkstaInfo100) == 32u);
    static_assert(offsetof(WkstaInfo100, verMajor) == 24u);
    static_assert(offsetof(WkstaInfo100, verMinor) == 28u);
    static_assert(sizeof(ServerInfo101) == 40u);
    static_assert(offsetof(ServerInfo101, versionMajor) == 16u);
    static_assert(offsetof(ServerInfo101, versionMinor) == 20u);
#else
    static_assert(sizeof(WkstaInfo100) == 20u);
    static_assert(offsetof(WkstaInfo100, verMajor) == 12u);
    static_assert(offsetof(WkstaInfo100, verMinor) == 16u);
    static_assert(sizeof(ServerInfo101) == 24u);
    static_assert(offsetof(ServerInfo101, versionMajor) == 8u);
    static_assert(offsetof(ServerInfo101, versionMinor) == 12u);
#endif

    using PFN_GetVersionExW = BOOL (WINAPI *)(LPOSVERSIONINFOW);
    using PFN_GetVersionExA = BOOL (WINAPI *)(LPOSVERSIONINFOA);
    using PFN_GetVersion    = DWORD (WINAPI *)(void);
    using PFN_RtlGetVersion = NTSTATUS (NTAPI *)(PRTL_OSVERSIONINFOW);
    using PFN_RtlGetNtVersionNumbers = VOID (NTAPI *)(LPDWORD, LPDWORD, LPDWORD);
    using PFN_RtlGetDeviceFamilyInfoEnum = VOID (NTAPI *)(PULONGLONG, PULONG, PULONG);
    using PFN_RtlVerifyVersionInfo = NTSTATUS (NTAPI *)(PRTL_OSVERSIONINFOEXW, ULONG, ULONGLONG);
    using PFN_BrandingFormatString = PWSTR (WINAPI *)(PCWSTR);
    using PFN_NetWkstaGetInfo = DWORD (WINAPI *)(LPCWSTR, DWORD, LPBYTE*);
    using PFN_NetServerGetInfo = DWORD (WINAPI *)(LPCWSTR, DWORD, LPBYTE*);

    static inline bool PinModuleForAddress(LPVOID targetAddr) noexcept
    {
        if (!targetAddr)
            return false;
        HMODULE pinned = nullptr;
        return GetModuleHandleExW(
            GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
            reinterpret_cast<LPCWSTR>(targetAddr),
            &pinned
        ) != FALSE;
    }

    static inline SRWLOCK s_attachLock = SRWLOCK_INIT;
    static inline std::atomic<bool> s_dynamicAttachAllowed{false};
    static inline std::atomic<bool> s_brandingEnabled{false};
    static inline std::atomic<bool> s_brandingHooked{false};
    static inline std::atomic<bool> s_wkstaHooked{false};
    static inline std::atomic<bool> s_serverHooked{false};
    static inline std::atomic<HMODULE> s_brandingModule{nullptr};
    static inline std::atomic<HMODULE> s_wkstaModule{nullptr};
    static inline std::atomic<HMODULE> s_serverModule{nullptr};
    static inline LPVOID s_brandingTarget = nullptr;
    static inline LPVOID s_wkstaTarget = nullptr;
    static inline LPVOID s_serverTarget = nullptr;
    static inline PFN_GetVersionExW s_getVersionExWOrig = nullptr;
    static inline PFN_GetVersionExA s_getVersionExAOrig = nullptr;
    static inline PFN_GetVersion    s_getVersionOrig    = nullptr;
    static inline PFN_RtlGetVersion s_rtlGetVersionOrig = nullptr;
    static inline PFN_RtlGetNtVersionNumbers s_rtlGetNtVersionNumbersOrig = nullptr;
    static inline PFN_RtlGetDeviceFamilyInfoEnum s_rtlGetDeviceFamilyInfoEnumOrig = nullptr;
    static inline PFN_RtlVerifyVersionInfo s_rtlVerifyVersionInfoOrig = nullptr;
    static inline PFN_BrandingFormatString s_brandingFormatStringOrig = nullptr;
    static inline PFN_NetWkstaGetInfo s_netWkstaGetInfoOrig = nullptr;
    static inline PFN_NetServerGetInfo s_netServerGetInfoOrig = nullptr;

    static inline void HookProc(HMODULE hMod, LPCSTR name, LPVOID detour, LPVOID* orig) noexcept
    {
        if (!hMod)
            return;
        LPVOID target = reinterpret_cast<LPVOID>(GetProcAddress(hMod, name));
        if (!target)
            return;
        MH_CreateHook(target, detour, orig);
    }

    static inline void HookProcPreferred(
        HMODULE hPrimary,
        HMODULE hFallback,
        LPCSTR name,
        LPVOID detour,
        LPVOID* orig
    ) noexcept
    {
        LPVOID target = hPrimary ? reinterpret_cast<LPVOID>(GetProcAddress(hPrimary, name)) : nullptr;
        if (!target && hFallback)
        {
            target = reinterpret_cast<LPVOID>(GetProcAddress(hFallback, name));
        }
        if (target)
        {
            MH_CreateHook(target, detour, orig);
        }
    }

    static inline void ApplySpoofToOsVersionInfoW(LPOSVERSIONINFOW pInfo, const SpoofConfig& cfg) noexcept
    {
        if (!pInfo || pInfo->dwOSVersionInfoSize < sizeof(OSVERSIONINFOW))
            return;

        pInfo->dwMajorVersion = cfg.major;
        pInfo->dwMinorVersion = cfg.minor;
        pInfo->dwBuildNumber  = cfg.build;

        if (cfg.servicePack > 0u)
        {
            swprintf(
                pInfo->szCSDVersion,
                ARRAYSIZE(pInfo->szCSDVersion),
                L"Service Pack %lu",
                static_cast<unsigned long>(cfg.servicePack)
            );
        }
        else
        {
            pInfo->szCSDVersion[0] = L'\0';
        }

        if (pInfo->dwOSVersionInfoSize >= sizeof(OSVERSIONINFOEXW))
        {
            auto* pEx = reinterpret_cast<LPOSVERSIONINFOEXW>(pInfo);
            pEx->wServicePackMajor = static_cast<WORD>(cfg.servicePack);
            pEx->wServicePackMinor = 0;
        }
    }

    static inline void ApplySpoofToOsVersionInfoA(LPOSVERSIONINFOA pInfo, const SpoofConfig& cfg) noexcept
    {
        if (!pInfo || pInfo->dwOSVersionInfoSize < sizeof(OSVERSIONINFOA))
            return;

        pInfo->dwMajorVersion = cfg.major;
        pInfo->dwMinorVersion = cfg.minor;
        pInfo->dwBuildNumber  = cfg.build;

        if (cfg.servicePack > 0u)
        {
            snprintf(
                pInfo->szCSDVersion,
                ARRAYSIZE(pInfo->szCSDVersion),
                "Service Pack %lu",
                static_cast<unsigned long>(cfg.servicePack)
            );
        }
        else
        {
            pInfo->szCSDVersion[0] = '\0';
        }

        if (pInfo->dwOSVersionInfoSize >= sizeof(OSVERSIONINFOEXA))
        {
            auto* pEx = reinterpret_cast<LPOSVERSIONINFOEXA>(pInfo);
            pEx->wServicePackMajor = static_cast<WORD>(cfg.servicePack);
            pEx->wServicePackMinor = 0;
        }
    }

    static constexpr BYTE ExtractCondition(ULONGLONG conditionMask, ULONG typeBit) noexcept
    {
        unsigned shift = 0;
        switch (typeBit)
        {
        case VER_MINORVERSION:     shift = 0;  break;
        case VER_MAJORVERSION:     shift = 3;  break;
        case VER_BUILDNUMBER:      shift = 6;  break;
        case VER_PLATFORMID:       shift = 9;  break;
        case VER_SERVICEPACKMINOR: shift = 12; break;
        case VER_SERVICEPACKMAJOR: shift = 15; break;
        case VER_SUITENAME:        shift = 18; break;
        case VER_PRODUCT_TYPE:     shift = 21; break;
        default:                   return 0;
        }
        return static_cast<BYTE>((conditionMask >> shift) & VER_CONDITION_MASK);
    }

    static constexpr bool IsValidNumericCondition(BYTE cond) noexcept
    {
        return cond == 0 || (cond >= VER_EQUAL && cond <= VER_LESS_EQUAL);
    }

    static constexpr bool IsValidSuiteCondition(BYTE cond) noexcept
    {
        return cond == 0 || cond == VER_AND || cond == VER_OR;
    }

    static constexpr bool CompareNumeric(ULONG actual, ULONG expected, BYTE cond) noexcept
    {
        switch (cond)
        {
        case 0:                 return true;
        case VER_EQUAL:         return actual == expected;
        case VER_GREATER:       return actual >  expected;
        case VER_GREATER_EQUAL: return actual >= expected;
        case VER_LESS:          return actual <  expected;
        case VER_LESS_EQUAL:    return actual <= expected;
        default:                return false;
        }
    }

    static inline void BuildSpoofedOsVersionInfoEx(
        RTL_OSVERSIONINFOEXW& out,
        const SpoofConfig& cfg
    ) noexcept
    {
        std::memset(&out, 0, sizeof(out));
        out.dwOSVersionInfoSize = sizeof(out);
        out.dwPlatformId        = VER_PLATFORM_WIN32_NT;
        out.wProductType        = VER_NT_WORKSTATION;

        if (s_rtlGetVersionOrig)
        {
            s_rtlGetVersionOrig(reinterpret_cast<PRTL_OSVERSIONINFOW>(&out));
        }

        ApplySpoofToOsVersionInfoW(reinterpret_cast<LPOSVERSIONINFOW>(&out), cfg);
    }

    static inline NTSTATUS EvaluateVerifyVersionInfo(
        const RTL_OSVERSIONINFOEXW& actual,
        const RTL_OSVERSIONINFOEXW* pRequested,
        ULONG typeMask,
        ULONGLONG conditionMask
    ) noexcept
    {
        if (!pRequested || typeMask == 0u)
            return kStatusInvalidParameter;

        static constexpr ULONG kNumericTypeBits[] = {
            VER_MAJORVERSION,
            VER_MINORVERSION,
            VER_BUILDNUMBER,
            VER_SERVICEPACKMAJOR,
            VER_SERVICEPACKMINOR,
            VER_PLATFORMID,
            VER_PRODUCT_TYPE,
        };

        for (ULONG bit : kNumericTypeBits)
        {
            if (typeMask & bit)
            {
                const BYTE cond = ExtractCondition(conditionMask, bit);
                if (!IsValidNumericCondition(cond))
                    return kStatusInvalidParameter;
            }
        }

        if (typeMask & VER_SUITENAME)
        {
            const BYTE cond = ExtractCondition(conditionMask, VER_SUITENAME);
            if (!IsValidSuiteCondition(cond))
                return kStatusInvalidParameter;
        }

        struct VersionField {
            ULONG actualVal;
            ULONG expectedVal;
            BYTE cond;
        };

        VersionField fields[5] = {};
        size_t fieldCount = 0;

        auto pushField = [&](ULONG bit, ULONG actualVal, ULONG expectedVal) {
            if ((typeMask & bit) && fieldCount < ARRAYSIZE(fields))
            {
                const BYTE cond = ExtractCondition(conditionMask, bit);
                if (cond != 0)
                {
                    fields[fieldCount++] = { actualVal, expectedVal, cond };
                }
            }
        };

        pushField(VER_MAJORVERSION,     actual.dwMajorVersion,    pRequested->dwMajorVersion);
        pushField(VER_MINORVERSION,     actual.dwMinorVersion,    pRequested->dwMinorVersion);
        pushField(VER_BUILDNUMBER,      actual.dwBuildNumber,     pRequested->dwBuildNumber);
        pushField(VER_SERVICEPACKMAJOR, actual.wServicePackMajor, pRequested->wServicePackMajor);
        pushField(VER_SERVICEPACKMINOR, actual.wServicePackMinor, pRequested->wServicePackMinor);

        size_t idx = 0;

        while (idx < fieldCount && fields[idx].cond == VER_EQUAL)
        {
            if (fields[idx].actualVal != fields[idx].expectedVal)
                return kStatusRevisionMismatch;
            ++idx;
        }

        if (idx < fieldCount)
        {
            bool allGreaterFamily = true;
            bool allLessFamily = true;
            for (size_t k = idx; k < fieldCount; ++k)
            {
                const BYTE c = fields[k].cond;
                if (c != VER_GREATER && c != VER_GREATER_EQUAL)
                    allGreaterFamily = false;
                if (c != VER_LESS && c != VER_LESS_EQUAL)
                    allLessFamily = false;
            }

            if (allGreaterFamily)
            {
                bool requireStrict = false;
                int cmp = 0;
                for (size_t k = idx; k < fieldCount; ++k)
                {
                    if (fields[k].cond == VER_GREATER)
                        requireStrict = true;
                    if (cmp == 0 && fields[k].actualVal != fields[k].expectedVal)
                    {
                        cmp = (fields[k].actualVal > fields[k].expectedVal) ? 1 : -1;
                    }
                }
                const bool matched = (cmp > 0) || (cmp == 0 && !requireStrict);
                if (!matched)
                    return kStatusRevisionMismatch;
            }
            else if (allLessFamily)
            {
                bool requireStrict = false;
                int cmp = 0;
                for (size_t k = idx; k < fieldCount; ++k)
                {
                    if (fields[k].cond == VER_LESS)
                        requireStrict = true;
                    if (cmp == 0 && fields[k].actualVal != fields[k].expectedVal)
                    {
                        cmp = (fields[k].actualVal < fields[k].expectedVal) ? -1 : 1;
                    }
                }
                const bool matched = (cmp < 0) || (cmp == 0 && !requireStrict);
                if (!matched)
                    return kStatusRevisionMismatch;
            }
            else
            {
                for (size_t k = idx; k < fieldCount; ++k)
                {
                    if (!CompareNumeric(fields[k].actualVal, fields[k].expectedVal, fields[k].cond))
                        return kStatusRevisionMismatch;
                }
            }
        }

        if (typeMask & VER_PLATFORMID)
        {
            const BYTE cond = ExtractCondition(conditionMask, VER_PLATFORMID);
            if (!CompareNumeric(actual.dwPlatformId, pRequested->dwPlatformId, cond))
                return kStatusRevisionMismatch;
        }

        if (typeMask & VER_PRODUCT_TYPE)
        {
            const BYTE cond = ExtractCondition(conditionMask, VER_PRODUCT_TYPE);
            if (!CompareNumeric(actual.wProductType, pRequested->wProductType, cond))
                return kStatusRevisionMismatch;
        }

        if (typeMask & VER_SUITENAME)
        {
            const BYTE cond = ExtractCondition(conditionMask, VER_SUITENAME);
            const WORD actualSuite = actual.wSuiteMask;
            const WORD reqSuite    = pRequested->wSuiteMask;
            if (cond == VER_AND)
            {
                if ((actualSuite & reqSuite) != reqSuite)
                    return kStatusRevisionMismatch;
            }
            else if (cond == VER_OR)
            {
                if (reqSuite != 0 && (actualSuite & reqSuite) == 0)
                    return kStatusRevisionMismatch;
            }
        }

        return kStatusSuccess;
    }

    static BOOL WINAPI GetVersionExW_hook(LPOSVERSIONINFOW lpVersionInformation)
    {
        if (!s_getVersionExWOrig)
            return FALSE;
        const BOOL bResult = s_getVersionExWOrig(lpVersionInformation);
        SpoofConfig cfg = {};
        if (bResult && lpVersionInformation && SpoofConfigStore::GetSnapshot(cfg))
        {
            ApplySpoofToOsVersionInfoW(lpVersionInformation, cfg);
        }
        return bResult;
    }

    static BOOL WINAPI GetVersionExA_hook(LPOSVERSIONINFOA lpVersionInformation)
    {
        if (!s_getVersionExAOrig)
            return FALSE;
        const BOOL bResult = s_getVersionExAOrig(lpVersionInformation);
        SpoofConfig cfg = {};
        if (bResult && lpVersionInformation && SpoofConfigStore::GetSnapshot(cfg))
        {
            ApplySpoofToOsVersionInfoA(lpVersionInformation, cfg);
        }
        return bResult;
    }

    static DWORD WINAPI GetVersion_hook(void)
    {
        if (!s_getVersionOrig)
            return 0u;
        DWORD dwVersion = s_getVersionOrig();
        SpoofConfig cfg = {};
        if (dwVersion && SpoofConfigStore::GetSnapshot(cfg))
        {
            dwVersion = MAKELONG(
                MAKEWORD(cfg.major, cfg.minor),
                cfg.build & 0x7FFFu
            );
        }
        return dwVersion;
    }

    static NTSTATUS NTAPI RtlGetVersion_hook(PRTL_OSVERSIONINFOW lpVersionInformation)
    {
        if (!s_rtlGetVersionOrig)
            return kStatusInvalidParameter;
        const NTSTATUS status = s_rtlGetVersionOrig(lpVersionInformation);
        SpoofConfig cfg = {};
        if (NT_SUCCESS(status) && lpVersionInformation && SpoofConfigStore::GetSnapshot(cfg))
        {
            ApplySpoofToOsVersionInfoW(reinterpret_cast<LPOSVERSIONINFOW>(lpVersionInformation), cfg);
        }
        return status;
    }

    static VOID NTAPI RtlGetNtVersionNumbers_hook(LPDWORD pMajor, LPDWORD pMinor, LPDWORD pBuild)
    {
        if (s_rtlGetNtVersionNumbersOrig)
        {
            s_rtlGetNtVersionNumbersOrig(pMajor, pMinor, pBuild);
        }
        SpoofConfig cfg = {};
        if (SpoofConfigStore::GetSnapshot(cfg))
        {
            if (pMajor)
                *pMajor = cfg.major;
            if (pMinor)
                *pMinor = cfg.minor;
            if (pBuild)
                *pBuild = (*pBuild & 0xF0000000u) | (cfg.build & 0x0FFFFFFFu);
        }
    }

    static VOID NTAPI RtlGetDeviceFamilyInfoEnum_hook(
        PULONGLONG pullUAPInfo,
        PULONG pulDeviceFamily,
        PULONG pulDeviceForm
    )
    {
        if (s_rtlGetDeviceFamilyInfoEnumOrig)
        {
            s_rtlGetDeviceFamilyInfoEnumOrig(pullUAPInfo, pulDeviceFamily, pulDeviceForm);
        }

        SpoofConfig cfg = {};
        if (SpoofConfigStore::GetSnapshot(cfg))
        {
            if (pullUAPInfo)
            {
                *pullUAPInfo =
                    (static_cast<ULONGLONG>(cfg.major    & 0xFFFFu) << 48) |
                    (static_cast<ULONGLONG>(cfg.minor    & 0xFFFFu) << 32) |
                    (static_cast<ULONGLONG>(cfg.build    & 0xFFFFu) << 16) |
                    (static_cast<ULONGLONG>(cfg.revision & 0xFFFFu));
            }
            if (pulDeviceFamily && cfg.deviceFamily != 0u)
            {
                *pulDeviceFamily = cfg.deviceFamily;
            }
        }
    }

    static NTSTATUS NTAPI RtlVerifyVersionInfo_hook(
        PRTL_OSVERSIONINFOEXW versionInfo,
        ULONG typeMask,
        ULONGLONG conditionMask
    )
    {
        SpoofConfig cfg = {};
        if (!SpoofConfigStore::GetSnapshot(cfg))
        {
            return s_rtlVerifyVersionInfoOrig
                ? s_rtlVerifyVersionInfoOrig(versionInfo, typeMask, conditionMask)
                : kStatusInvalidParameter;
        }

        RTL_OSVERSIONINFOEXW current = {};
        BuildSpoofedOsVersionInfoEx(current, cfg);
        return EvaluateVerifyVersionInfo(current, versionInfo, typeMask, conditionMask);
    }

    static PWSTR WINAPI BrandingFormatString_hook(PCWSTR pstrFormat)
    {
        if (pstrFormat &&
            (_wcsicmp(pstrFormat, L"%WINDOWS_LONG%") == 0 ||
             _wcsicmp(pstrFormat, L"%WINDOWS_SHORT%") == 0))
        {
            SpoofConfig cfg = {};
            if (SpoofConfigStore::GetSnapshot(cfg) &&
                cfg.HasFlag(SpoofFlags::SpoofBranding) &&
                cfg.productName[0] != L'\0')
            {
                const size_t cch = wcsnlen(cfg.productName, ARRAYSIZE(cfg.productName));
                if (cch > 0)
                {
                    const SIZE_T cb = (cch + 1) * sizeof(wchar_t);
                    PWSTR pCopy = static_cast<PWSTR>(GlobalAlloc(GPTR, cb));
                    if (pCopy)
                    {
                        std::memcpy(pCopy, cfg.productName, cch * sizeof(wchar_t));
                        pCopy[cch] = L'\0';
                        return pCopy;
                    }
                }
            }
        }

        return s_brandingFormatStringOrig ? s_brandingFormatStringOrig(pstrFormat) : nullptr;
    }

    static DWORD WINAPI NetWkstaGetInfo_hook(LPCWSTR servername, DWORD level, LPBYTE* bufptr)
    {
        if (!s_netWkstaGetInfoOrig)
            return ERROR_INVALID_FUNCTION;
        const DWORD status = s_netWkstaGetInfoOrig(servername, level, bufptr);
        if (status == 0u &&
            (!servername || *servername == L'\0') &&
            bufptr && *bufptr &&
            (level == 100u || level == 101u || level == 102u))
        {
            SpoofConfig cfg = {};
            if (SpoofConfigStore::GetSnapshot(cfg) && !cfg.HasFlag(SpoofFlags::MonitorChildrenOnly))
            {
                auto* info = reinterpret_cast<WkstaInfo100*>(*bufptr);
                info->verMajor = cfg.major;
                info->verMinor = cfg.minor;
            }
        }
        return status;
    }

    static DWORD WINAPI NetServerGetInfo_hook(LPCWSTR servername, DWORD level, LPBYTE* bufptr)
    {
        if (!s_netServerGetInfoOrig)
            return ERROR_INVALID_FUNCTION;
        const DWORD status = s_netServerGetInfoOrig(servername, level, bufptr);
        if (status == 0u &&
            (!servername || *servername == L'\0') &&
            bufptr && *bufptr &&
            (level == 101u || level == 102u))
        {
            SpoofConfig cfg = {};
            if (SpoofConfigStore::GetSnapshot(cfg) && !cfg.HasFlag(SpoofFlags::MonitorChildrenOnly))
            {
                auto* info = reinterpret_cast<ServerInfo101*>(*bufptr);
                info->versionMajor = (info->versionMajor & 0xF0000000u) | (cfg.major & 0x0FFFFFFFu);
                info->versionMinor = cfg.minor;
            }
        }
        return status;
    }
};

}
