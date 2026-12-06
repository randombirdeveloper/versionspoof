#pragma once

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <cwchar>
#include <cwctype>

namespace vspoof {

enum SpoofFlags : uint32_t {
    SpoofNone           = 0u,
    SpoofPeb            = 1u << 0,
    SpoofSystemFiles    = 1u << 1,
    SpoofRegistry       = 1u << 2,
    SpoofBranding       = 1u << 3,
    PropagateToChildren = 1u << 4,
    MonitorChildrenOnly = 1u << 5,
};

struct SpoofConfig {
    bool active;
    uint32_t major;
    uint32_t minor;
    uint32_t build;
    uint32_t revision;
    uint32_t servicePack;
    uint32_t deviceFamily;
    uint32_t flags;
    wchar_t displayVersion[64];
    wchar_t releaseId[32];
    wchar_t productName[128];
    wchar_t editionId[64];
    wchar_t extraSystemFiles[512];
    wchar_t hook64Path[520];
    wchar_t hook32Path[520];
    wchar_t helper64Path[520];
    wchar_t helper32Path[520];
    wchar_t versionStringW[64];
    uint32_t versionStringWLen;
    char versionStringA[64];
    uint32_t versionStringALen;

    [[nodiscard]] bool HasFlag(SpoofFlags flag) const noexcept
    {
        return (flags & static_cast<uint32_t>(flag)) != 0u;
    }
};

class StringUtils {
public:
    static inline wchar_t AsciiToLowerW(wchar_t c) noexcept
    {
        return (c >= L'A' && c <= L'Z') ? static_cast<wchar_t>(c + (L'a' - L'A')) : c;
    }

    static inline bool AsciiEqualsIW(const wchar_t* a, const wchar_t* b, size_t cch) noexcept
    {
        if (!a || !b)
            return false;
        for (size_t i = 0; i < cch; ++i)
        {
            if (AsciiToLowerW(a[i]) != AsciiToLowerW(b[i]))
                return false;
        }
        return true;
    }

    static inline bool WildcardMatchI(LPCWSTR pattern, LPCWSTR text) noexcept
    {
        if (!pattern || !text)
            return false;

        LPCWSTR p = pattern;
        LPCWSTR t = text;
        LPCWSTR starP = nullptr;
        LPCWSTR starT = nullptr;

        while (*t)
        {
            if (*p == L'*')
            {
                starP = p++;
                starT = t;
            }
            else if (*p == L'?' || towlower(*p) == towlower(*t))
            {
                ++p;
                ++t;
            }
            else if (starP)
            {
                p = starP + 1;
                t = ++starT;
            }
            else
            {
                return false;
            }
        }

        while (*p == L'*')
        {
            ++p;
        }

        return *p == L'\0';
    }

    static inline void CopyWideTruncated(wchar_t* dst, size_t dstCap, LPCWSTR src) noexcept
    {
        if (!dst || dstCap == 0)
            return;

        if (!src || !*src)
        {
            dst[0] = L'\0';
            return;
        }

        const size_t len = wcsnlen(src, dstCap - 1);
        if (len > 0)
        {
            std::memcpy(dst, src, len * sizeof(wchar_t));
        }
        dst[len] = L'\0';
    }

    static inline bool EndsWithIW(LPCWSTR str, LPCWSTR suffix) noexcept
    {
        if (!str || !suffix)
            return false;
        const size_t strLen = wcslen(str);
        const size_t sufLen = wcslen(suffix);
        if (strLen < sufLen)
            return false;
        return _wcsicmp(str + (strLen - sufLen), suffix) == 0;
    }

    static inline bool EndsWithIA(LPCSTR str, LPCSTR suffix) noexcept
    {
        if (!str || !suffix)
            return false;
        const size_t strLen = strlen(str);
        const size_t sufLen = strlen(suffix);
        if (strLen < sufLen)
            return false;
        return _stricmp(str + (strLen - sufLen), suffix) == 0;
    }

    static inline LPCWSTR GetFileNameW(LPCWSTR path) noexcept
    {
        if (!path)
            return L"";
        LPCWSTR base = path;
        for (LPCWSTR p = path; *p; ++p)
        {
            if (*p == L'\\' || *p == L'/')
                base = p + 1;
        }
        return base;
    }

    static inline LPCSTR GetFileNameA(LPCSTR path) noexcept
    {
        if (!path)
            return "";
        LPCSTR base = path;
        for (LPCSTR p = path; *p; ++p)
        {
            if (*p == '\\' || *p == '/')
                base = p + 1;
        }
        return base;
    }

    static inline bool ContainsInsensitiveW(LPCWSTR haystack, LPCWSTR needle) noexcept
    {
        if (!haystack || !needle || !*needle)
            return false;
        const size_t needleLen = wcslen(needle);
        for (LPCWSTR p = haystack; *p; ++p)
        {
            size_t matched = 0;
            while (matched < needleLen && p[matched] != L'\0' &&
                   AsciiToLowerW(p[matched]) == AsciiToLowerW(needle[matched]))
            {
                ++matched;
            }
            if (matched == needleLen)
                return true;
        }
        return false;
    }

    static inline bool ContainsInsensitiveA(LPCSTR haystack, LPCSTR needle) noexcept
    {
        if (!haystack || !needle || !*needle)
            return false;
        const size_t needleLen = strlen(needle);
        for (LPCSTR p = haystack; *p; ++p)
        {
            size_t matched = 0;
            while (matched < needleLen && p[matched] != '\0')
            {
                const char c1 = (p[matched] >= 'A' && p[matched] <= 'Z')
                    ? static_cast<char>(p[matched] + ('a' - 'A')) : p[matched];
                const char c2 = (needle[matched] >= 'A' && needle[matched] <= 'Z')
                    ? static_cast<char>(needle[matched] + ('a' - 'A')) : needle[matched];
                if (c1 != c2)
                    break;
                ++matched;
            }
            if (matched == needleLen)
                return true;
        }
        return false;
    }
};

class SpoofConfigLoader {
public:
    static inline void FormatVersionStrings(SpoofConfig& cfg) noexcept
    {
        const int wLen = swprintf(
            cfg.versionStringW,
            ARRAYSIZE(cfg.versionStringW),
            L"%lu.%lu.%lu.%lu",
            static_cast<unsigned long>(cfg.major),
            static_cast<unsigned long>(cfg.minor),
            static_cast<unsigned long>(cfg.build),
            static_cast<unsigned long>(cfg.revision)
        );
        cfg.versionStringWLen = (wLen > 0) ? static_cast<uint32_t>(wLen + 1) : 0u;

        const int aLen = snprintf(
            cfg.versionStringA,
            ARRAYSIZE(cfg.versionStringA),
            "%lu.%lu.%lu.%lu",
            static_cast<unsigned long>(cfg.major),
            static_cast<unsigned long>(cfg.minor),
            static_cast<unsigned long>(cfg.build),
            static_cast<unsigned long>(cfg.revision)
        );
        cfg.versionStringALen = (aLen > 0) ? static_cast<uint32_t>(aLen + 1) : 0u;
    }

    static inline bool LoadFromEnvironment(SpoofConfig& out) noexcept
    {
        std::memset(&out, 0, sizeof(out));

        wchar_t activeBuf[16] = {};
        if (!ReadEnvString(L"VSPOOF_ACTIVE", activeBuf, ARRAYSIZE(activeBuf)))
            return false;

        if (wcscmp(activeBuf, L"1") != 0)
            return false;

        out.active       = true;
        out.major        = ReadEnvUInt32(L"VSPOOF_MAJOR", 10u);
        out.minor        = ReadEnvUInt32(L"VSPOOF_MINOR", 0u);
        out.build        = ReadEnvUInt32(L"VSPOOF_BUILD", 19045u);
        out.revision     = ReadEnvUInt32(L"VSPOOF_REVISION", 0u);
        out.servicePack  = ReadEnvUInt32(L"VSPOOF_SP", 0u);
        out.deviceFamily = ReadEnvUInt32(L"VSPOOF_DEVICE_FAMILY", 0u);
        out.flags        = ReadEnvUInt32(L"VSPOOF_FLAGS", 0u);

        ReadEnvString(L"VSPOOF_DISPLAY_VERSION", out.displayVersion, ARRAYSIZE(out.displayVersion));
        ReadEnvString(L"VSPOOF_RELEASE_ID", out.releaseId, ARRAYSIZE(out.releaseId));
        ReadEnvString(L"VSPOOF_PRODUCT_NAME", out.productName, ARRAYSIZE(out.productName));
        ReadEnvString(L"VSPOOF_EDITION_ID", out.editionId, ARRAYSIZE(out.editionId));
        ReadEnvString(L"VSPOOF_EXTRA_FILES", out.extraSystemFiles, ARRAYSIZE(out.extraSystemFiles));
        ReadEnvString(L"VSPOOF_HOOK64", out.hook64Path, ARRAYSIZE(out.hook64Path));
        ReadEnvString(L"VSPOOF_HOOK32", out.hook32Path, ARRAYSIZE(out.hook32Path));
        ReadEnvString(L"VSPOOF_HELPER64", out.helper64Path, ARRAYSIZE(out.helper64Path));
        ReadEnvString(L"VSPOOF_HELPER32", out.helper32Path, ARRAYSIZE(out.helper32Path));

        FormatVersionStrings(out);
        return true;
    }

private:
    static inline bool ReadEnvString(LPCWSTR name, wchar_t* dst, size_t dstCap) noexcept
    {
        if (!name || !dst || dstCap == 0)
            return false;
        dst[0] = L'\0';
        const DWORD res = GetEnvironmentVariableW(name, dst, static_cast<DWORD>(dstCap));
        if (res == 0 || res >= dstCap)
        {
            dst[0] = L'\0';
            return false;
        }
        return true;
    }

    static inline uint32_t ReadEnvUInt32(LPCWSTR name, uint32_t defaultValue) noexcept
    {
        wchar_t buf[32] = {};
        if (!ReadEnvString(name, buf, ARRAYSIZE(buf)))
            return defaultValue;
        wchar_t* endPtr = nullptr;
        const unsigned long parsed = wcstoul(buf, &endPtr, 10);
        if (endPtr == buf)
            return defaultValue;
        return static_cast<uint32_t>(parsed);
    }
};

class SpoofConfigStore {
public:
    static inline bool Set(const SpoofConfig& cfg, bool globalManaged = false) noexcept
    {
        AcquireSRWLockExclusive(&s_lock);
        size_t slot = 0;
        for (; slot < s_versionCount; ++slot)
        {
            if (wcscmp(s_versions[slot].wide, cfg.versionStringW) == 0)
                break;
        }
        if (slot == s_versionCount)
        {
            if (s_versionCount == ARRAYSIZE(s_versions))
            {
                ReleaseSRWLockExclusive(&s_lock);
                return false;
            }
            std::memcpy(s_versions[slot].wide, cfg.versionStringW, sizeof(cfg.versionStringW));
            std::memcpy(s_versions[slot].ansi, cfg.versionStringA, sizeof(cfg.versionStringA));
            s_versions[slot].wideLength = cfg.versionStringWLen;
            s_versions[slot].ansiLength = cfg.versionStringALen;
            ++s_versionCount;
        }
        s_published = &s_versions[slot];
        s_config = cfg;
        s_globalManaged = globalManaged;
        ReleaseSRWLockExclusive(&s_lock);
        return true;
    }

    static inline void Clear() noexcept
    {
        AcquireSRWLockExclusive(&s_lock);
        std::memset(&s_config, 0, sizeof(s_config));
        s_globalManaged = false;
        ReleaseSRWLockExclusive(&s_lock);
    }

    static inline bool IsGlobalManaged() noexcept
    {
        AcquireSRWLockShared(&s_lock);
        const bool managed = s_config.active && s_globalManaged;
        ReleaseSRWLockShared(&s_lock);
        return managed;
    }

    static inline bool GetSnapshot(SpoofConfig& out) noexcept
    {
        AcquireSRWLockShared(&s_lock);
        const bool active = s_config.active;
        if (active)
        {
            out = s_config;
        }
        ReleaseSRWLockShared(&s_lock);
        return active;
    }

    static inline bool GetVersionStringW(LPCWSTR* outStr, UINT* outLen) noexcept
    {
        AcquireSRWLockShared(&s_lock);
        const auto* published = s_published;
        const bool ok = s_config.active && s_config.HasFlag(SpoofFlags::SpoofSystemFiles) && published;
        ReleaseSRWLockShared(&s_lock);
        if (ok)
        {
            if (outStr)
                *outStr = published->wide;
            if (outLen)
                *outLen = published->wideLength;
        }
        return ok;
    }

    static inline bool GetVersionStringA(LPCSTR* outStr, UINT* outLen) noexcept
    {
        AcquireSRWLockShared(&s_lock);
        const auto* published = s_published;
        const bool ok = s_config.active && s_config.HasFlag(SpoofFlags::SpoofSystemFiles) && published;
        ReleaseSRWLockShared(&s_lock);
        if (ok)
        {
            if (outStr)
                *outStr = published->ansi;
            if (outLen)
                *outLen = published->ansiLength;
        }
        return ok;
    }

private:
    struct PublishedVersion {
        wchar_t wide[64];
        char ansi[64];
        UINT wideLength;
        UINT ansiLength;
    };
    static inline SRWLOCK s_lock = SRWLOCK_INIT;
    static inline SpoofConfig s_config = {};
    static inline PublishedVersion s_versions[128] = {};
    static inline size_t s_versionCount = 0u;
    static inline const PublishedVersion* s_published = nullptr;
    static inline bool s_globalManaged = false;
};

}
