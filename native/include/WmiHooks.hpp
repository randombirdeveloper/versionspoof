#pragma once

#include "SpoofConfig.hpp"
#include "OsVersionHooks.hpp"
#include <oleauto.h>
#include <MinHook.h>
#include <atomic>

namespace vspoof {

class WmiHooks {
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
        HMODULE hKernel32 = GetModuleHandleW(L"kernel32.dll");
        LPVOID pLoadLibExW = hKernelBase
            ? reinterpret_cast<LPVOID>(GetProcAddress(hKernelBase, "LoadLibraryExW"))
            : nullptr;
        if (!pLoadLibExW && hKernel32)
        {
            pLoadLibExW = reinterpret_cast<LPVOID>(GetProcAddress(hKernel32, "LoadLibraryExW"));
        }
        if (pLoadLibExW)
        {
            MH_CreateHook(
                pLoadLibExW,
                reinterpret_cast<LPVOID>(&LoadLibraryExW_hook),
                reinterpret_cast<LPVOID*>(&s_loadLibraryExWOrig)
            );
        }

        TryAttachLoadedFastprox(false);
        return true;
    }

    static inline void SetDynamicAttachAllowed(bool allowed) noexcept
    {
        s_dynamicAttachAllowed.store(allowed, std::memory_order_release);
        OsVersionHooks::SetDynamicAttachAllowed(allowed);
        if (!allowed)
        {
            AcquireSRWLockExclusive(&s_attachLock);
            ReleaseSRWLockExclusive(&s_attachLock);
        }
    }

    static inline void Cleanup() noexcept
    {
        s_dynamicAttachAllowed.store(false, std::memory_order_release);
        AcquireSRWLockExclusive(&s_attachLock);
        if (s_tlsSlot != TLS_OUT_OF_INDEXES)
        {
            TlsFree(s_tlsSlot);
            s_tlsSlot = TLS_OUT_OF_INDEXES;
        }
        s_fastproxHooked.store(false, std::memory_order_release);
        s_fastproxModule.store(nullptr, std::memory_order_release);
        s_fastproxGetTarget = nullptr;
        s_fastproxNextTarget = nullptr;
        s_loadLibraryExWOrig = nullptr;
        s_wbemGetOrig = nullptr;
        s_wbemNextOrig = nullptr;
        ReleaseSRWLockExclusive(&s_attachLock);
    }

private:
    static constexpr LONG kCimString = 8L;

    using PFN_LoadLibraryExW = HMODULE (WINAPI *)(LPCWSTR, HANDLE, DWORD);
    using PFN_WbemGet = HRESULT (STDMETHODCALLTYPE *)(void*, LPCWSTR, LONG, VARIANT*, LONG*, LONG*);
    using PFN_WbemNext = HRESULT (STDMETHODCALLTYPE *)(void*, LONG, BSTR*, VARIANT*, LONG*, LONG*);
    using PFN_SysAllocString = BSTR (WINAPI *)(const OLECHAR*);
    using PFN_VariantClear = HRESULT (WINAPI *)(VARIANT*);

#if defined(_WIN64)
    static constexpr LPCSTR kWbemGetSymbol  = "?Get@CWbemObject@@UEAAJPEBGJPEAUtagVARIANT@@PEAJ2@Z";
    static constexpr LPCSTR kWbemNextSymbol = "?Next@CWbemObject@@UEAAJJPEAPEAGPEAUtagVARIANT@@PEAJ2@Z";
#else
    static constexpr LPCSTR kWbemGetSymbol  = "?Get@CWbemObject@@UAGJPBGJPAUtagVARIANT@@PAJ2@Z";
    static constexpr LPCSTR kWbemNextSymbol = "?Next@CWbemObject@@UAGJJPAPAGPAUtagVARIANT@@PAJ2@Z";
#endif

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
    static inline std::atomic<bool> s_fastproxHooked{false};
    static inline std::atomic<HMODULE> s_fastproxModule{nullptr};
    static inline LPVOID s_fastproxGetTarget = nullptr;
    static inline LPVOID s_fastproxNextTarget = nullptr;
    static inline DWORD s_tlsSlot = TLS_OUT_OF_INDEXES;
    static inline PFN_LoadLibraryExW s_loadLibraryExWOrig = nullptr;
    static inline PFN_WbemGet s_wbemGetOrig = nullptr;
    static inline PFN_WbemNext s_wbemNextOrig = nullptr;

    struct RecursionGuard {
        bool active;

        RecursionGuard() noexcept : active(false)
        {
            if (s_tlsSlot != TLS_OUT_OF_INDEXES)
            {
                if (TlsGetValue(s_tlsSlot) != nullptr)
                    return;
                TlsSetValue(s_tlsSlot, reinterpret_cast<LPVOID>(1));
                active = true;
            }
        }

        ~RecursionGuard() noexcept
        {
            if (active && s_tlsSlot != TLS_OUT_OF_INDEXES)
            {
                TlsSetValue(s_tlsSlot, nullptr);
            }
        }

        [[nodiscard]] bool IsReentering() const noexcept
        {
            return s_tlsSlot != TLS_OUT_OF_INDEXES && !active;
        }

        RecursionGuard(const RecursionGuard&) = delete;
        RecursionGuard& operator=(const RecursionGuard&) = delete;
    };

    enum class WmiPropertyKind : uint8_t {
        None = 0,
        Version,
        BuildNumber,
        Caption,
        Name,
        CsdVersion,
        ServicePackMajorVersion,
        ServicePackMinorVersion
    };

    static inline WmiPropertyKind ClassifyProperty(LPCWSTR name) noexcept
    {
        if (!name || !*name)
            return WmiPropertyKind::None;
        if (_wcsicmp(name, L"Version") == 0)
            return WmiPropertyKind::Version;
        if (_wcsicmp(name, L"BuildNumber") == 0)
            return WmiPropertyKind::BuildNumber;
        if (_wcsicmp(name, L"Caption") == 0)
            return WmiPropertyKind::Caption;
        if (_wcsicmp(name, L"Name") == 0)
            return WmiPropertyKind::Name;
        if (_wcsicmp(name, L"CSDVersion") == 0)
            return WmiPropertyKind::CsdVersion;
        if (_wcsicmp(name, L"ServicePackMajorVersion") == 0)
            return WmiPropertyKind::ServicePackMajorVersion;
        if (_wcsicmp(name, L"ServicePackMinorVersion") == 0)
            return WmiPropertyKind::ServicePackMinorVersion;
        return WmiPropertyKind::None;
    }

    static inline bool ResolveOleAut(PFN_SysAllocString& outAlloc, PFN_VariantClear& outClear) noexcept
    {
        HMODULE hOleAut = GetModuleHandleW(L"oleaut32.dll");
        if (!hOleAut)
            return false;
        outAlloc = reinterpret_cast<PFN_SysAllocString>(GetProcAddress(hOleAut, "SysAllocString"));
        outClear = reinterpret_cast<PFN_VariantClear>(GetProcAddress(hOleAut, "VariantClear"));
        return outAlloc != nullptr && outClear != nullptr;
    }

    static inline bool IsOperatingSystemInstance(void* wbemObj, PFN_VariantClear pVariantClear) noexcept
    {
        if (!wbemObj || !s_wbemGetOrig || !pVariantClear)
            return false;

        VARIANT classVar = {};
        classVar.vt = VT_EMPTY;
        const HRESULT hr = s_wbemGetOrig(wbemObj, L"__CLASS", 0L, &classVar, nullptr, nullptr);
        if (FAILED(hr))
            return false;

        const bool isOs = (classVar.vt == VT_BSTR) &&
            classVar.bstrVal != nullptr &&
            _wcsicmp(classVar.bstrVal, L"Win32_OperatingSystem") == 0;
        pVariantClear(&classVar);
        return isOs;
    }

    static inline void FormatMicrosoftCaption(const SpoofConfig& cfg, wchar_t* outBuf, size_t outCap) noexcept
    {
        if (!outBuf || outCap == 0u)
            return;
        outBuf[0] = L'\0';
        if (cfg.productName[0] == L'\0')
            return;

        static constexpr wchar_t kPrefix[] = L"Microsoft ";
        static constexpr size_t kPrefixLen = 10u;
        if (wcsnlen(cfg.productName, kPrefixLen + 1u) >= kPrefixLen &&
            StringUtils::AsciiEqualsIW(cfg.productName, kPrefix, kPrefixLen))
        {
            StringUtils::CopyWideTruncated(outBuf, outCap, cfg.productName);
        }
        else
        {
            swprintf(outBuf, outCap, L"Microsoft %ls", cfg.productName);
            outBuf[outCap - 1u] = L'\0';
        }
    }

    static inline void ReplaceVariantBstr(
        VARIANT* pVal,
        LONG* pType,
        LPCWSTR value,
        PFN_SysAllocString pSysAllocString,
        PFN_VariantClear pVariantClear
    ) noexcept
    {
        if (!pVal || !value || !pSysAllocString || !pVariantClear)
            return;
        BSTR allocated = pSysAllocString(value);
        if (!allocated)
            return;
        pVariantClear(pVal);
        pVal->vt = VT_BSTR;
        pVal->bstrVal = allocated;
        if (pType)
            *pType = kCimString;
    }

    static inline void ApplyPropertySpoof(
        void* wbemObj,
        LPCWSTR propName,
        VARIANT* pVal,
        LONG* pType
    ) noexcept
    {
        if (!wbemObj || !propName || !pVal)
            return;

        const WmiPropertyKind kind = ClassifyProperty(propName);
        if (kind == WmiPropertyKind::None)
            return;

        SpoofConfig cfg = {};
        if (!SpoofConfigStore::GetSnapshot(cfg) || cfg.HasFlag(SpoofFlags::MonitorChildrenOnly))
            return;

        PFN_SysAllocString pSysAllocString = nullptr;
        PFN_VariantClear pVariantClear = nullptr;
        if (!ResolveOleAut(pSysAllocString, pVariantClear))
            return;

        if (!IsOperatingSystemInstance(wbemObj, pVariantClear))
            return;

        switch (kind)
        {
        case WmiPropertyKind::Version:
        {
            wchar_t verBuf[64] = {};
            if (swprintf(
                    verBuf,
                    ARRAYSIZE(verBuf),
                    L"%lu.%lu.%lu",
                    static_cast<unsigned long>(cfg.major),
                    static_cast<unsigned long>(cfg.minor),
                    static_cast<unsigned long>(cfg.build)) > 0)
            {
                ReplaceVariantBstr(pVal, pType, verBuf, pSysAllocString, pVariantClear);
            }
            break;
        }

        case WmiPropertyKind::BuildNumber:
        {
            wchar_t buildBuf[32] = {};
            if (swprintf(buildBuf, ARRAYSIZE(buildBuf), L"%lu", static_cast<unsigned long>(cfg.build)) > 0)
            {
                ReplaceVariantBstr(pVal, pType, buildBuf, pSysAllocString, pVariantClear);
            }
            break;
        }

        case WmiPropertyKind::Caption:
        {
            if (cfg.productName[0] != L'\0')
            {
                wchar_t captionBuf[160] = {};
                FormatMicrosoftCaption(cfg, captionBuf, ARRAYSIZE(captionBuf));
                if (captionBuf[0] != L'\0')
                {
                    ReplaceVariantBstr(pVal, pType, captionBuf, pSysAllocString, pVariantClear);
                }
            }
            break;
        }

        case WmiPropertyKind::Name:
        {
            if (cfg.productName[0] != L'\0')
            {
                wchar_t captionBuf[160] = {};
                FormatMicrosoftCaption(cfg, captionBuf, ARRAYSIZE(captionBuf));
                if (captionBuf[0] != L'\0')
                {
                    wchar_t nameBuf[512] = {};
                    const wchar_t* pipePos = (pVal->vt == VT_BSTR && pVal->bstrVal)
                        ? wcschr(pVal->bstrVal, L'|')
                        : nullptr;
                    if (pipePos)
                    {
                        swprintf(nameBuf, ARRAYSIZE(nameBuf), L"%ls%ls", captionBuf, pipePos);
                        nameBuf[ARRAYSIZE(nameBuf) - 1u] = L'\0';
                    }
                    else
                    {
                        StringUtils::CopyWideTruncated(nameBuf, ARRAYSIZE(nameBuf), captionBuf);
                    }
                    ReplaceVariantBstr(pVal, pType, nameBuf, pSysAllocString, pVariantClear);
                }
            }
            break;
        }

        case WmiPropertyKind::CsdVersion:
        {
            if (cfg.servicePack > 0u)
            {
                wchar_t spBuf[64] = {};
                if (swprintf(spBuf, ARRAYSIZE(spBuf), L"Service Pack %lu", static_cast<unsigned long>(cfg.servicePack)) > 0)
                {
                    ReplaceVariantBstr(pVal, pType, spBuf, pSysAllocString, pVariantClear);
                }
            }
            else
            {
                pVariantClear(pVal);
                pVal->vt = VT_NULL;
            }
            break;
        }

        case WmiPropertyKind::ServicePackMajorVersion:
        {
            if (pVal->vt == VT_I4)
                pVal->lVal = static_cast<LONG>(cfg.servicePack);
            else if (pVal->vt == VT_UI4)
                pVal->ulVal = static_cast<ULONG>(cfg.servicePack);
            else if (pVal->vt == VT_UI2)
                pVal->uiVal = static_cast<USHORT>(cfg.servicePack);
            else if (pVal->vt == VT_I2)
                pVal->iVal = static_cast<SHORT>(cfg.servicePack);
            break;
        }

        case WmiPropertyKind::ServicePackMinorVersion:
        {
            if (pVal->vt == VT_I4)
                pVal->lVal = 0;
            else if (pVal->vt == VT_UI4)
                pVal->ulVal = 0u;
            else if (pVal->vt == VT_UI2)
                pVal->uiVal = 0u;
            else if (pVal->vt == VT_I2)
                pVal->iVal = 0;
            break;
        }

        default:
            break;
        }
    }

    static inline void TryAttachLoadedFastprox(bool enableImmediately) noexcept
    {
        if (enableImmediately && !s_dynamicAttachAllowed.load(std::memory_order_acquire))
            return;

        HMODULE hFastProx = GetModuleHandleW(L"fastprox.dll");
        if (!hFastProx)
            return;

        if (s_fastproxHooked.load(std::memory_order_acquire) &&
            s_fastproxModule.load(std::memory_order_acquire) == hFastProx)
            return;

        LPVOID pGet = reinterpret_cast<LPVOID>(GetProcAddress(hFastProx, kWbemGetSymbol));
        LPVOID pNext = reinterpret_cast<LPVOID>(GetProcAddress(hFastProx, kWbemNextSymbol));
        const bool canHookGet = pGet && PinModuleForAddress(pGet);
        const bool canHookNext = pNext && PinModuleForAddress(pNext);
        if (!canHookGet && !canHookNext)
            return;

        AcquireSRWLockExclusive(&s_attachLock);
        if ((!enableImmediately || s_dynamicAttachAllowed.load(std::memory_order_acquire)) &&
            (!s_fastproxHooked.load(std::memory_order_relaxed) ||
             s_fastproxModule.load(std::memory_order_relaxed) != hFastProx))
        {
            if (s_fastproxModule.load(std::memory_order_relaxed) != hFastProx)
            {
                s_fastproxGetTarget = nullptr;
                s_fastproxNextTarget = nullptr;
                s_fastproxHooked.store(false, std::memory_order_release);
            }

            bool hookedAny = false;

            if (canHookGet && MH_CreateHook(
                    pGet,
                    reinterpret_cast<LPVOID>(&WbemObjectGet_hook),
                    reinterpret_cast<LPVOID*>(&s_wbemGetOrig)) == MH_OK)
            {
                if (enableImmediately)
                    MH_EnableHook(pGet);
                s_fastproxGetTarget = pGet;
                hookedAny = true;
            }

            if (canHookNext && MH_CreateHook(
                    pNext,
                    reinterpret_cast<LPVOID>(&WbemObjectNext_hook),
                    reinterpret_cast<LPVOID*>(&s_wbemNextOrig)) == MH_OK)
            {
                if (enableImmediately)
                    MH_EnableHook(pNext);
                s_fastproxNextTarget = pNext;
                hookedAny = true;
            }

            if (hookedAny)
            {
                s_fastproxModule.store(hFastProx, std::memory_order_release);
                s_fastproxHooked.store(true, std::memory_order_release);
            }
        }
        ReleaseSRWLockExclusive(&s_attachLock);
    }

    static HMODULE WINAPI LoadLibraryExW_hook(LPCWSTR lpLibFileName, HANDLE hFile, DWORD dwFlags)
    {
        const HMODULE hMod = s_loadLibraryExWOrig
            ? s_loadLibraryExWOrig(lpLibFileName, hFile, dwFlags)
            : nullptr;
        const DWORD lastErr = GetLastError();
        if (hMod && s_dynamicAttachAllowed.load(std::memory_order_acquire))
        {
            TryAttachLoadedFastprox(true);
            OsVersionHooks::TryAttachBranding(true);
            OsVersionHooks::TryAttachNetApi(true);
        }
        SetLastError(lastErr);
        return hMod;
    }

    static HRESULT STDMETHODCALLTYPE WbemObjectGet_hook(
        void* thisPtr,
        LPCWSTR wszName,
        LONG lFlags,
        VARIANT* pVal,
        LONG* pType,
        LONG* plFlavor
    )
    {
        if (!s_wbemGetOrig)
            return E_FAIL;

        const HRESULT hr = s_wbemGetOrig(thisPtr, wszName, lFlags, pVal, pType, plFlavor);
        if (FAILED(hr) || !wszName || !pVal)
            return hr;

        RecursionGuard guard;
        if (guard.IsReentering())
            return hr;

        ApplyPropertySpoof(thisPtr, wszName, pVal, pType);
        return hr;
    }

    static HRESULT STDMETHODCALLTYPE WbemObjectNext_hook(
        void* thisPtr,
        LONG lFlags,
        BSTR* strName,
        VARIANT* pVal,
        LONG* pType,
        LONG* plFlavor
    )
    {
        if (!s_wbemNextOrig)
            return E_FAIL;

        const HRESULT hr = s_wbemNextOrig(thisPtr, lFlags, strName, pVal, pType, plFlavor);
        if (FAILED(hr) || hr != S_OK || !strName || !*strName || !pVal)
            return hr;

        RecursionGuard guard;
        if (guard.IsReentering())
            return hr;

        ApplyPropertySpoof(thisPtr, *strName, pVal, pType);
        return hr;
    }
};

}
