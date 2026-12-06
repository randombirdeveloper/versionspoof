#pragma once

#include "SpoofConfig.hpp"
#include <MinHook.h>

namespace vspoof {

class FileVersionHooks {
public:
    static inline void Install() noexcept
    {
        HMODULE hKernelBase = GetModuleHandleW(L"kernelbase.dll");
        HMODULE hVersion    = GetModuleHandleW(L"version.dll");

        HookProcPreferred(hKernelBase, hVersion, "VerQueryValueW",
            reinterpret_cast<LPVOID>(&VerQueryValueW_hook),
            reinterpret_cast<LPVOID*>(&s_verQueryValueWOrig));

        HookProcPreferred(hKernelBase, hVersion, "VerQueryValueA",
            reinterpret_cast<LPVOID>(&VerQueryValueA_hook),
            reinterpret_cast<LPVOID*>(&s_verQueryValueAOrig));

        HookProcPreferred(hKernelBase, hVersion, "GetFileVersionInfoW",
            reinterpret_cast<LPVOID>(&GetFileVersionInfoW_hook),
            reinterpret_cast<LPVOID*>(&s_getFileVersionInfoWOrig));

        HookProcPreferred(hKernelBase, hVersion, "GetFileVersionInfoExW",
            reinterpret_cast<LPVOID>(&GetFileVersionInfoExW_hook),
            reinterpret_cast<LPVOID*>(&s_getFileVersionInfoExWOrig));

        HookProcPreferred(hKernelBase, hVersion, "GetFileVersionInfoA",
            reinterpret_cast<LPVOID>(&GetFileVersionInfoA_hook),
            reinterpret_cast<LPVOID*>(&s_getFileVersionInfoAOrig));

        HookProcPreferred(hKernelBase, hVersion, "GetFileVersionInfoExA",
            reinterpret_cast<LPVOID>(&GetFileVersionInfoExA_hook),
            reinterpret_cast<LPVOID*>(&s_getFileVersionInfoExAOrig));
    }

    static inline void ClearTrackedBlocks() noexcept
    {
        AcquireSRWLockExclusive(&s_blocksLock);
        for (size_t i = 0; i < kMaxTrackedBlocks; ++i)
        {
            s_trackedBlocks[i] = nullptr;
        }
        s_nextBlockSlot = 0;
        ReleaseSRWLockExclusive(&s_blocksLock);
    }

private:
    static constexpr size_t kMaxTrackedBlocks = 128;

    using PFN_VerQueryValueW        = BOOL (WINAPI *)(LPCVOID, LPCWSTR, LPVOID*, PUINT);
    using PFN_VerQueryValueA        = BOOL (WINAPI *)(LPCVOID, LPCSTR, LPVOID*, PUINT);
    using PFN_GetFileVersionInfoW   = BOOL (WINAPI *)(LPCWSTR, DWORD, DWORD, LPVOID);
    using PFN_GetFileVersionInfoExW = BOOL (WINAPI *)(DWORD, LPCWSTR, DWORD, DWORD, LPVOID);
    using PFN_GetFileVersionInfoA   = BOOL (WINAPI *)(LPCSTR, DWORD, DWORD, LPVOID);
    using PFN_GetFileVersionInfoExA = BOOL (WINAPI *)(DWORD, LPCSTR, DWORD, DWORD, LPVOID);

    static inline PFN_VerQueryValueW        s_verQueryValueWOrig        = nullptr;
    static inline PFN_VerQueryValueA        s_verQueryValueAOrig        = nullptr;
    static inline PFN_GetFileVersionInfoW   s_getFileVersionInfoWOrig   = nullptr;
    static inline PFN_GetFileVersionInfoExW s_getFileVersionInfoExWOrig = nullptr;
    static inline PFN_GetFileVersionInfoA   s_getFileVersionInfoAOrig   = nullptr;
    static inline PFN_GetFileVersionInfoExA s_getFileVersionInfoExAOrig = nullptr;

    static inline SRWLOCK s_blocksLock = SRWLOCK_INIT;
    static inline const void* s_trackedBlocks[kMaxTrackedBlocks] = {};
    static inline size_t s_nextBlockSlot = 0;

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

    static inline void TrackBlock(const void* pBlock) noexcept
    {
        if (!pBlock)
            return;

        AcquireSRWLockExclusive(&s_blocksLock);
        for (size_t i = 0; i < kMaxTrackedBlocks; ++i)
        {
            if (s_trackedBlocks[i] == pBlock)
            {
                ReleaseSRWLockExclusive(&s_blocksLock);
                return;
            }
        }
        s_trackedBlocks[s_nextBlockSlot] = pBlock;
        s_nextBlockSlot = (s_nextBlockSlot + 1) % kMaxTrackedBlocks;
        ReleaseSRWLockExclusive(&s_blocksLock);
    }

    static inline void UntrackBlock(const void* pBlock) noexcept
    {
        if (!pBlock)
            return;

        AcquireSRWLockExclusive(&s_blocksLock);
        for (size_t i = 0; i < kMaxTrackedBlocks; ++i)
        {
            if (s_trackedBlocks[i] == pBlock)
            {
                s_trackedBlocks[i] = nullptr;
            }
        }
        ReleaseSRWLockExclusive(&s_blocksLock);
    }

    static inline bool IsTrackedBlock(const void* pBlock) noexcept
    {
        if (!pBlock)
            return false;

        bool found = false;
        AcquireSRWLockShared(&s_blocksLock);
        for (size_t i = 0; i < kMaxTrackedBlocks; ++i)
        {
            if (s_trackedBlocks[i] == pBlock)
            {
                found = true;
                break;
            }
        }
        ReleaseSRWLockShared(&s_blocksLock);
        return found;
    }

    static inline bool MatchesExtraFilesW(LPCWSTR baseName, LPCWSTR extraList) noexcept
    {
        if (!baseName || !*baseName || !extraList || !*extraList)
            return false;

        LPCWSTR p = extraList;
        while (*p)
        {
            while (*p == L';' || *p == L',' || *p == L' ' || *p == L'\t')
                ++p;
            if (!*p)
                break;

            LPCWSTR tokStart = p;
            while (*p && *p != L';' && *p != L',')
                ++p;

            LPCWSTR tokEnd = p;
            while (tokEnd > tokStart && (tokEnd[-1] == L' ' || tokEnd[-1] == L'\t'))
                --tokEnd;

            const size_t tokLen = static_cast<size_t>(tokEnd - tokStart);
            if (tokLen > 0)
            {
                WCHAR tokBuf[260] = {};
                const size_t copyLen = (tokLen < ARRAYSIZE(tokBuf) - 1) ? tokLen : (ARRAYSIZE(tokBuf) - 1);
                std::memcpy(tokBuf, tokStart, copyLen * sizeof(WCHAR));
                tokBuf[copyLen] = L'\0';
                if (StringUtils::WildcardMatchI(tokBuf, baseName))
                    return true;
            }
        }

        return false;
    }

    static inline bool IsTargetSystemFileW(LPCWSTR filename, const SpoofConfig& cfg) noexcept
    {
        if (!filename || !*filename)
            return false;

        LPCWSTR base = StringUtils::GetFileNameW(filename);

        static constexpr LPCWSTR kSystemFiles[] = {
            L"ntoskrnl.exe",
            L"ntoskrnl",
            L"ntkrnlmp.exe",
            L"ntkrnlmp",
            L"ntkrnlpa.exe",
            L"ntkrpamp.exe",
            L"kernel32.dll",
            L"kernel32",
            L"kernelbase.dll",
            L"kernelbase",
            L"ntdll.dll",
            L"ntdll",
            L"win32u.dll",
            L"win32u",
        };

        for (LPCWSTR target : kSystemFiles)
        {
            if (_wcsicmp(base, target) == 0)
                return true;
        }

        if (cfg.extraSystemFiles[0] != L'\0')
            return MatchesExtraFilesW(base, cfg.extraSystemFiles);

        return false;
    }

    static inline bool IsTargetSystemFileA(LPCSTR filename, const SpoofConfig& cfg) noexcept
    {
        if (!filename || !*filename)
            return false;

        LPCSTR base = StringUtils::GetFileNameA(filename);

        static constexpr LPCSTR kSystemFiles[] = {
            "ntoskrnl.exe",
            "ntoskrnl",
            "ntkrnlmp.exe",
            "ntkrnlmp",
            "ntkrnlpa.exe",
            "ntkrpamp.exe",
            "kernel32.dll",
            "kernel32",
            "kernelbase.dll",
            "kernelbase",
            "ntdll.dll",
            "ntdll",
            "win32u.dll",
            "win32u",
        };

        for (LPCSTR target : kSystemFiles)
        {
            if (_stricmp(base, target) == 0)
                return true;
        }

        if (cfg.extraSystemFiles[0] != L'\0')
        {
            WCHAR wBase[260] = {};
            if (MultiByteToWideChar(CP_ACP, 0, base, -1, wBase, ARRAYSIZE(wBase)) > 0)
            {
                return MatchesExtraFilesW(wBase, cfg.extraSystemFiles);
            }
        }

        return false;
    }

    static inline bool IsVersionStringSubBlockW(LPCWSTR subBlock) noexcept
    {
        if (!subBlock)
            return false;
        return StringUtils::EndsWithIW(subBlock, L"\\FileVersion") ||
               StringUtils::EndsWithIW(subBlock, L"\\ProductVersion");
    }

    static inline bool IsVersionStringSubBlockA(LPCSTR subBlock) noexcept
    {
        if (!subBlock)
            return false;
        return StringUtils::EndsWithIA(subBlock, "\\FileVersion") ||
               StringUtils::EndsWithIA(subBlock, "\\ProductVersion");
    }

    static inline void PatchVersionInfoBlock(LPVOID lpData, DWORD dwLen, bool isAnsi, const SpoofConfig& cfg) noexcept
    {
        if (!lpData || dwLen < sizeof(VS_FIXEDFILEINFO))
            return;

        VS_FIXEDFILEINFO* pFixed = nullptr;
        UINT uLen = 0;
        BOOL bFound = FALSE;

        if (!isAnsi && s_verQueryValueWOrig)
        {
            bFound = s_verQueryValueWOrig(lpData, L"\\", reinterpret_cast<LPVOID*>(&pFixed), &uLen);
        }
        if (!bFound && s_verQueryValueAOrig)
        {
            bFound = s_verQueryValueAOrig(lpData, "\\", reinterpret_cast<LPVOID*>(&pFixed), &uLen);
        }
        if (!bFound && isAnsi && s_verQueryValueWOrig)
        {
            bFound = s_verQueryValueWOrig(lpData, L"\\", reinterpret_cast<LPVOID*>(&pFixed), &uLen);
        }

        const auto* baseBytes = static_cast<const BYTE*>(lpData);
        const auto* fixedBytes = reinterpret_cast<const BYTE*>(pFixed);
        const bool withinBounds =
            fixedBytes >= baseBytes &&
            static_cast<size_t>(fixedBytes - baseBytes) <= static_cast<size_t>(dwLen) &&
            (static_cast<size_t>(dwLen) - static_cast<size_t>(fixedBytes - baseBytes)) >= sizeof(VS_FIXEDFILEINFO);

        if (bFound && pFixed && withinBounds && uLen >= sizeof(VS_FIXEDFILEINFO) &&
            pFixed->dwSignature == VS_FFI_SIGNATURE)
        {
            const DWORD verMS = MAKELONG(cfg.minor, cfg.major);
            const DWORD verLS = MAKELONG(cfg.revision, cfg.build);

            pFixed->dwFileVersionMS    = verMS;
            pFixed->dwFileVersionLS    = verLS;
            pFixed->dwProductVersionMS = verMS;
            pFixed->dwProductVersionLS = verLS;
        }

        TrackBlock(lpData);
    }

    static BOOL WINAPI GetFileVersionInfoW_hook(
        LPCWSTR lptstrFilename,
        DWORD dwHandle,
        DWORD dwLen,
        LPVOID lpData
    )
    {
        if (!s_getFileVersionInfoWOrig)
            return FALSE;
        const BOOL bResult = s_getFileVersionInfoWOrig(lptstrFilename, dwHandle, dwLen, lpData);
        if (bResult && lpData)
        {
            SpoofConfig cfg = {};
            if (SpoofConfigStore::GetSnapshot(cfg) &&
                cfg.HasFlag(SpoofFlags::SpoofSystemFiles) &&
                IsTargetSystemFileW(lptstrFilename, cfg))
            {
                PatchVersionInfoBlock(lpData, dwLen, false, cfg);
            }
            else
            {
                UntrackBlock(lpData);
            }
        }
        return bResult;
    }

    static BOOL WINAPI GetFileVersionInfoExW_hook(
        DWORD dwFlags,
        LPCWSTR lpwstrFilename,
        DWORD dwHandle,
        DWORD dwLen,
        LPVOID lpData
    )
    {
        if (!s_getFileVersionInfoExWOrig)
            return FALSE;
        const BOOL bResult = s_getFileVersionInfoExWOrig(dwFlags, lpwstrFilename, dwHandle, dwLen, lpData);
        if (bResult && lpData)
        {
            SpoofConfig cfg = {};
            if (SpoofConfigStore::GetSnapshot(cfg) &&
                cfg.HasFlag(SpoofFlags::SpoofSystemFiles) &&
                IsTargetSystemFileW(lpwstrFilename, cfg))
            {
                PatchVersionInfoBlock(lpData, dwLen, false, cfg);
            }
            else
            {
                UntrackBlock(lpData);
            }
        }
        return bResult;
    }

    static BOOL WINAPI GetFileVersionInfoA_hook(
        LPCSTR lptstrFilename,
        DWORD dwHandle,
        DWORD dwLen,
        LPVOID lpData
    )
    {
        if (!s_getFileVersionInfoAOrig)
            return FALSE;
        const BOOL bResult = s_getFileVersionInfoAOrig(lptstrFilename, dwHandle, dwLen, lpData);
        if (bResult && lpData)
        {
            SpoofConfig cfg = {};
            if (SpoofConfigStore::GetSnapshot(cfg) &&
                cfg.HasFlag(SpoofFlags::SpoofSystemFiles) &&
                IsTargetSystemFileA(lptstrFilename, cfg))
            {
                PatchVersionInfoBlock(lpData, dwLen, true, cfg);
            }
            else
            {
                UntrackBlock(lpData);
            }
        }
        return bResult;
    }

    static BOOL WINAPI GetFileVersionInfoExA_hook(
        DWORD dwFlags,
        LPCSTR lpwstrFilename,
        DWORD dwHandle,
        DWORD dwLen,
        LPVOID lpData
    )
    {
        if (!s_getFileVersionInfoExAOrig)
            return FALSE;
        const BOOL bResult = s_getFileVersionInfoExAOrig(dwFlags, lpwstrFilename, dwHandle, dwLen, lpData);
        if (bResult && lpData)
        {
            SpoofConfig cfg = {};
            if (SpoofConfigStore::GetSnapshot(cfg) &&
                cfg.HasFlag(SpoofFlags::SpoofSystemFiles) &&
                IsTargetSystemFileA(lpwstrFilename, cfg))
            {
                PatchVersionInfoBlock(lpData, dwLen, true, cfg);
            }
            else
            {
                UntrackBlock(lpData);
            }
        }
        return bResult;
    }

    static BOOL WINAPI VerQueryValueW_hook(
        LPCVOID pBlock,
        LPCWSTR lpSubBlock,
        LPVOID* lplpBuffer,
        PUINT puLen
    )
    {
        if (!s_verQueryValueWOrig)
            return FALSE;
        const BOOL bResult = s_verQueryValueWOrig(pBlock, lpSubBlock, lplpBuffer, puLen);
        if (bResult && IsTrackedBlock(pBlock) && IsVersionStringSubBlockW(lpSubBlock))
        {
            LPCWSTR verStr = nullptr;
            UINT verLen = 0;
            if (SpoofConfigStore::GetVersionStringW(&verStr, &verLen))
            {
                if (lplpBuffer)
                    *lplpBuffer = const_cast<LPVOID>(static_cast<LPCVOID>(verStr));
                if (puLen)
                    *puLen = verLen;
            }
        }
        return bResult;
    }

    static BOOL WINAPI VerQueryValueA_hook(
        LPCVOID pBlock,
        LPCSTR lpSubBlock,
        LPVOID* lplpBuffer,
        PUINT puLen
    )
    {
        if (!s_verQueryValueAOrig)
            return FALSE;
        const BOOL bResult = s_verQueryValueAOrig(pBlock, lpSubBlock, lplpBuffer, puLen);
        if (bResult && IsTrackedBlock(pBlock) && IsVersionStringSubBlockA(lpSubBlock))
        {
            LPCSTR verStr = nullptr;
            UINT verLen = 0;
            if (SpoofConfigStore::GetVersionStringA(&verStr, &verLen))
            {
                if (lplpBuffer)
                    *lplpBuffer = const_cast<LPVOID>(static_cast<LPCVOID>(verStr));
                if (puLen)
                    *puLen = verLen;
            }
        }
        return bResult;
    }
};

}
