#pragma once

#include "HookControl.hpp"
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <type_traits>

namespace vspoof {

static constexpr wchar_t kGlobalPolicyMappingName[]    = L"Global\\VersionSpoofPolicy_v1";
static constexpr wchar_t kGlobalBrokerPipeName[]       = L"\\\\.\\pipe\\VersionSpoof.Broker.v1";
static constexpr uint32_t kGlobalPolicyMagic           = 0x56535031u;
static constexpr uint32_t kGlobalPolicyVersion         = 2u;
static constexpr uint32_t kPolicyFlagOnlyMatchingRules = 1u << 31;
static constexpr uint32_t kBrokerProtocolVersion       = 1u;
static constexpr uint32_t kWorkerProtocolVersion       = 1u;
static constexpr size_t kMaxExcludedPaths              = 64u;
static constexpr size_t kExcludedPathChars             = 260u;
static constexpr size_t kMaxLauncherNames              = 16u;
static constexpr size_t kLauncherNameChars             = 64u;
static constexpr size_t kMaxAppRules                   = 16u;
static constexpr size_t kAppRuleTargetChars            = 260u;

enum class BrokerMode : uint32_t {
    Skip = 0u,
    FullSpoof = 1u,
    LauncherOnly = 2u,
    Auto = 3u
};

struct alignas(8) GlobalAppRuleEntry {
    wchar_t target[kAppRuleTargetChars];
    SpoofConfig config;
};

struct alignas(8) GlobalSharedPolicy {
    uint32_t magic;
    uint32_t version;
    uint32_t size;
    uint32_t enabled;
    uint64_t sequence;
    uint64_t heartbeatTickMs;
    uint32_t leaseMilliseconds;
    int32_t targetSessionId;
    uint32_t excludedCount;
    uint32_t launcherCount;
    uint32_t flagsMask;
    uint32_t appRuleCount;
    SpoofConfig config;
    wchar_t excludedPaths[kMaxExcludedPaths][kExcludedPathChars];
    wchar_t launcherNames[kMaxLauncherNames][kLauncherNameChars];
    GlobalAppRuleEntry appRules[kMaxAppRules];
};

struct alignas(8) BrokerInjectRequest {
    uint32_t size;
    uint32_t version;
    uint32_t processId;
    uint32_t parentProcessId;
    uint64_t createdFileTime;
    uint32_t desiredMode;
    uint32_t reserved;
};

struct alignas(8) BrokerInjectResponse {
    uint32_t size;
    uint32_t version;
    uint32_t win32Error;
    uint32_t appliedMode;
};

struct alignas(8) WorkerInjectRequest {
    uint32_t size;
    uint32_t version;
    uint32_t processId;
    uint32_t operation;
    uint64_t createdFileTime;
    uint32_t leaseMilliseconds;
    uint32_t reserved;
    wchar_t dllPath[520];
    SpoofConfig config;
};

struct alignas(8) WorkerInjectResponse {
    uint32_t size;
    uint32_t version;
    uint32_t win32Error;
    uint32_t active;
};

static_assert(sizeof(GlobalAppRuleEntry) == 6512u);
static_assert(offsetof(GlobalAppRuleEntry, config) == 520u);
static_assert(sizeof(GlobalSharedPolicy) == 145568u);
static_assert(offsetof(GlobalSharedPolicy, sequence) == 16u);
static_assert(offsetof(GlobalSharedPolicy, heartbeatTickMs) == 24u);
static_assert(offsetof(GlobalSharedPolicy, config) == 56u);
static_assert(offsetof(GlobalSharedPolicy, excludedPaths) == 6048u);
static_assert(offsetof(GlobalSharedPolicy, launcherNames) == 39328u);
static_assert(offsetof(GlobalSharedPolicy, appRules) == 41376u);
static_assert(std::is_trivially_copyable_v<GlobalSharedPolicy>);

static_assert(sizeof(BrokerInjectRequest) == 32u);
static_assert(sizeof(BrokerInjectResponse) == 16u);
static_assert(std::is_trivially_copyable_v<BrokerInjectRequest>);
static_assert(std::is_trivially_copyable_v<BrokerInjectResponse>);

static_assert(sizeof(WorkerInjectRequest) == 7064u);
static_assert(offsetof(WorkerInjectRequest, dllPath) == 32u);
static_assert(offsetof(WorkerInjectRequest, config) == 1072u);
static_assert(sizeof(WorkerInjectResponse) == 16u);
static_assert(std::is_trivially_copyable_v<WorkerInjectRequest>);
static_assert(std::is_trivially_copyable_v<WorkerInjectResponse>);

class GlobalPolicyReader {
public:
    static inline bool TryReadActive(GlobalSharedPolicy& out, LPCWSTR mappingName = kGlobalPolicyMappingName) noexcept
    {
        std::memset(&out, 0, sizeof(out));
        if (!AcquireViewShared(mappingName))
            return false;

        const GlobalSharedPolicy* view = s_view;
        bool readOk = false;
        for (int attempt = 0; attempt < 4; ++attempt)
        {
            const uint64_t seqBefore = ReadSequence(view);
            if ((seqBefore & 1ull) != 0ull)
            {
                YieldProcessor();
                continue;
            }

            std::memcpy(&out, view, sizeof(GlobalSharedPolicy));
            std::atomic_thread_fence(std::memory_order_acquire);
            const uint64_t seqAfter = ReadSequence(view);
            if (seqBefore != seqAfter)
            {
                YieldProcessor();
                continue;
            }

            readOk = true;
            break;
        }
        ReleaseSRWLockShared(&s_lock);

        if (!readOk)
        {
            std::memset(&out, 0, sizeof(out));
            return false;
        }

        if (out.magic != kGlobalPolicyMagic ||
            out.version != kGlobalPolicyVersion ||
            out.size != sizeof(GlobalSharedPolicy) ||
            out.enabled == 0u)
        {
            std::memset(&out, 0, sizeof(out));
            return false;
        }

        if (out.leaseMilliseconds > 0u)
        {
            const ULONGLONG now = GetTickCount64();
            if (now < out.heartbeatTickMs || (now - out.heartbeatTickMs) > static_cast<ULONGLONG>(out.leaseMilliseconds))
            {
                std::memset(&out, 0, sizeof(out));
                return false;
            }
        }

        if (out.excludedCount > kMaxExcludedPaths)
            out.excludedCount = static_cast<uint32_t>(kMaxExcludedPaths);
        if (out.launcherCount > kMaxLauncherNames)
            out.launcherCount = static_cast<uint32_t>(kMaxLauncherNames);
        if (out.appRuleCount > kMaxAppRules)
            out.appRuleCount = static_cast<uint32_t>(kMaxAppRules);

        for (uint32_t i = 0; i < out.excludedCount; ++i)
            out.excludedPaths[i][kExcludedPathChars - 1] = L'\0';
        for (uint32_t i = 0; i < out.launcherCount; ++i)
            out.launcherNames[i][kLauncherNameChars - 1] = L'\0';
        for (uint32_t i = 0; i < out.appRuleCount; ++i)
            out.appRules[i].target[kAppRuleTargetChars - 1] = L'\0';

        if (!ValidateControlConfig(out.config))
        {
            std::memset(&out, 0, sizeof(out));
            return false;
        }

        return true;
    }

    static inline bool ResolveProfileForPath(
        const GlobalSharedPolicy& policy,
        LPCWSTR fullPath,
        SpoofConfig& outConfig
    ) noexcept
    {
        if (!fullPath || !*fullPath)
            return false;

        LPCWSTR fileName = StringUtils::GetFileNameW(fullPath);
        const uint32_t count = policy.appRuleCount <= kMaxAppRules
            ? policy.appRuleCount
            : static_cast<uint32_t>(kMaxAppRules);

        for (uint32_t i = 0; i < count; ++i)
        {
            const auto& entry = policy.appRules[i];
            if (entry.target[0] == L'\0' || !ValidateControlConfig(entry.config))
                continue;

            const bool hasSeparator = (wcschr(entry.target, L'\\') != nullptr) || (wcschr(entry.target, L'/') != nullptr);
            const bool matched = hasSeparator
                ? (_wcsicmp(entry.target, fullPath) == 0)
                : (fileName && *fileName && _wcsicmp(entry.target, fileName) == 0);
            if (matched)
            {
                outConfig = entry.config;
                return true;
            }
        }

        if ((policy.flagsMask & kPolicyFlagOnlyMatchingRules) != 0u)
            return false;

        outConfig = policy.config;
        return true;
    }

    static inline bool IsExcludedPath(const GlobalSharedPolicy& policy, LPCWSTR fullPath) noexcept
    {
        if (!fullPath || !*fullPath)
            return true;

        const uint32_t count = policy.excludedCount <= kMaxExcludedPaths
            ? policy.excludedCount
            : static_cast<uint32_t>(kMaxExcludedPaths);
        for (uint32_t i = 0; i < count; ++i)
        {
            if (policy.excludedPaths[i][0] != L'\0' && _wcsicmp(policy.excludedPaths[i], fullPath) == 0)
                return true;
        }
        return false;
    }

    static inline bool IsLauncherExecutable(const GlobalSharedPolicy& policy, LPCWSTR fullPath) noexcept
    {
        if (!fullPath || !*fullPath)
            return false;

        LPCWSTR fileName = StringUtils::GetFileNameW(fullPath);
        if (!fileName || !*fileName)
            return false;

        const uint32_t count = policy.launcherCount <= kMaxLauncherNames
            ? policy.launcherCount
            : static_cast<uint32_t>(kMaxLauncherNames);
        for (uint32_t i = 0; i < count; ++i)
        {
            if (policy.launcherNames[i][0] != L'\0' && _wcsicmp(policy.launcherNames[i], fileName) == 0)
                return true;
        }
        return false;
    }

    static inline bool IsAllowedWindowsTool(LPCWSTR fullPath) noexcept
    {
        if (!fullPath || !*fullPath)
            return false;

        LPCWSTR fileName = StringUtils::GetFileNameW(fullPath);
        if (!fileName || !*fileName)
            return false;

        static constexpr LPCWSTR kAllowedTools[] = {
            L"cmd.exe",
            L"powershell.exe",
            L"pwsh.exe",
            L"systeminfo.exe",
            L"winver.exe",
            L"wmic.exe",
            L"reg.exe",
            L"msinfo32.exe",
            L"dxdiag.exe",
            L"cscript.exe",
            L"wscript.exe",
            L"msiexec.exe"
        };

        for (LPCWSTR allowed : kAllowedTools)
        {
            if (_wcsicmp(fileName, allowed) == 0)
                return true;
        }
        return false;
    }

    static inline bool IsInWindowsDirectory(LPCWSTR fullPath) noexcept
    {
        if (!fullPath || !*fullPath)
            return false;

        wchar_t winDir[MAX_PATH] = {};
        const UINT len = GetWindowsDirectoryW(winDir, ARRAYSIZE(winDir));
        if (len == 0u || len + 1u >= ARRAYSIZE(winDir))
            return false;

        if (winDir[len - 1u] != L'\\')
        {
            winDir[len] = L'\\';
            winDir[len + 1u] = L'\0';
        }
        const size_t prefixLen = wcslen(winDir);
        if (wcsnlen(fullPath, prefixLen + 1u) < prefixLen)
            return false;
        return StringUtils::AsciiEqualsIW(fullPath, winDir, prefixLen);
    }

    static inline bool IsInWindowsAppsDirectory(LPCWSTR fullPath) noexcept
    {
        if (!fullPath || !*fullPath)
            return false;

        wchar_t baseDir[MAX_PATH] = {};
        DWORD baseLen = GetEnvironmentVariableW(L"ProgramW6432", baseDir, ARRAYSIZE(baseDir));
        if (baseLen == 0u || baseLen >= ARRAYSIZE(baseDir))
            baseLen = GetEnvironmentVariableW(L"ProgramFiles", baseDir, ARRAYSIZE(baseDir));
        if (baseLen == 0u || baseLen >= ARRAYSIZE(baseDir))
            return false;

        static constexpr wchar_t kSuffix[] = L"WindowsApps\\";
        static constexpr size_t kSuffixLen = ARRAYSIZE(kSuffix) - 1u;
        const bool needsSlash = baseDir[baseLen - 1u] != L'\\';
        const size_t totalLen = static_cast<size_t>(baseLen) + (needsSlash ? 1u : 0u) + kSuffixLen;
        wchar_t windowsAppsDir[MAX_PATH] = {};
        if (totalLen >= ARRAYSIZE(windowsAppsDir))
            return false;

        std::memcpy(windowsAppsDir, baseDir, static_cast<size_t>(baseLen) * sizeof(wchar_t));
        size_t pos = static_cast<size_t>(baseLen);
        if (needsSlash)
            windowsAppsDir[pos++] = L'\\';
        std::memcpy(windowsAppsDir + pos, kSuffix, (kSuffixLen + 1u) * sizeof(wchar_t));

        const size_t prefixLen = wcslen(windowsAppsDir);
        if (wcsnlen(fullPath, prefixLen + 1u) < prefixLen)
            return false;
        return StringUtils::AsciiEqualsIW(fullPath, windowsAppsDir, prefixLen);
    }

    static inline bool IsVersionSpoofBinary(const GlobalSharedPolicy& policy, LPCWSTR fullPath) noexcept
    {
        if (!fullPath || !*fullPath)
            return false;

        LPCWSTR fileName = StringUtils::GetFileNameW(fullPath);
        if (fileName &&
            (_wcsicmp(fileName, L"VersionSpoof.exe") == 0 ||
             _wcsicmp(fileName, L"VersionSpoof.Service.exe") == 0 ||
             _wcsicmp(fileName, L"VersionSpoofHelper64.exe") == 0 ||
             _wcsicmp(fileName, L"VersionSpoofHelper32.exe") == 0))
        {
            return true;
        }

        if (policy.config.hook64Path[0] != L'\0')
        {
            const wchar_t* lastSlash = wcsrchr(policy.config.hook64Path, L'\\');
            if (lastSlash)
            {
                const size_t dirLen = static_cast<size_t>((lastSlash - policy.config.hook64Path) + 1);
                if (wcsnlen(fullPath, dirLen + 1u) >= dirLen &&
                    StringUtils::AsciiEqualsIW(fullPath, policy.config.hook64Path, dirLen))
                {
                    return true;
                }
            }
        }

        return false;
    }

    static inline void Cleanup() noexcept
    {
        AcquireSRWLockExclusive(&s_lock);
        if (s_view)
        {
            UnmapViewOfFile(s_view);
            s_view = nullptr;
        }
        if (s_mapping)
        {
            CloseHandle(s_mapping);
            s_mapping = nullptr;
        }
        s_lastOpenAttemptTick = 0ull;
        ReleaseSRWLockExclusive(&s_lock);
    }

private:
    static inline uint64_t ReadSequence(const GlobalSharedPolicy* view) noexcept
    {
#if defined(_WIN64)
        return __atomic_load_n(&view->sequence, __ATOMIC_ACQUIRE);
#else
        const auto* words = reinterpret_cast<const volatile uint32_t*>(&view->sequence);
        for (;;)
        {
            const uint32_t hi1 = __atomic_load_n(&words[1], __ATOMIC_ACQUIRE);
            const uint32_t lo  = __atomic_load_n(&words[0], __ATOMIC_ACQUIRE);
            const uint32_t hi2 = __atomic_load_n(&words[1], __ATOMIC_ACQUIRE);
            if (hi1 == hi2)
                return (static_cast<uint64_t>(hi1) << 32) | static_cast<uint64_t>(lo);
            YieldProcessor();
        }
#endif
    }

    static inline bool AcquireViewShared(LPCWSTR mappingName) noexcept
    {
        AcquireSRWLockShared(&s_lock);
        if (s_view)
            return true;
        const ULONGLONG lastAttempt = s_lastOpenAttemptTick;
        ReleaseSRWLockShared(&s_lock);

        const ULONGLONG now = GetTickCount64();
        if (lastAttempt != 0ull && now >= lastAttempt && (now - lastAttempt) < 250ull)
            return false;

        AcquireSRWLockExclusive(&s_lock);
        if (!s_view)
        {
            s_lastOpenAttemptTick = now;
            HANDLE mapping = OpenFileMappingW(FILE_MAP_READ, FALSE, mappingName ? mappingName : kGlobalPolicyMappingName);
            if (mapping)
            {
                void* mapped = MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, sizeof(GlobalSharedPolicy));
                if (mapped)
                {
                    s_mapping = mapping;
                    s_view = static_cast<const GlobalSharedPolicy*>(mapped);
                }
                else
                {
                    CloseHandle(mapping);
                }
            }
        }
        ReleaseSRWLockExclusive(&s_lock);

        AcquireSRWLockShared(&s_lock);
        if (s_view)
            return true;
        ReleaseSRWLockShared(&s_lock);
        return false;
    }

    static inline SRWLOCK s_lock = SRWLOCK_INIT;
    static inline HANDLE s_mapping = nullptr;
    static inline const GlobalSharedPolicy* s_view = nullptr;
    static inline ULONGLONG s_lastOpenAttemptTick = 0ull;
};

}
