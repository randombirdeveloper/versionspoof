#include "SpoofConfig.hpp"
#include "ProcessInjector.hpp"
#include <winternl.h>

#include <algorithm>
#include <string>
#include <vector>

namespace {

HMODULE g_bridgeModule = nullptr;

struct NativeLaunchConfig {
    uint32_t structSize;
    uint32_t major;
    uint32_t minor;
    uint32_t build;
    uint32_t revision;
    uint32_t servicePack;
    uint32_t deviceFamily;
    uint32_t flags;
    uint32_t waitForExit;
    wchar_t targetPath[520];
    wchar_t arguments[2048];
    wchar_t workingDirectory[520];
    wchar_t displayVersion[64];
    wchar_t releaseId[32];
    wchar_t productName[128];
    wchar_t editionId[64];
    wchar_t extraSystemFiles[512];
    wchar_t binDirectory[520];
};

struct NativeLaunchResult {
    int32_t success;
    uint32_t processId;
    uint32_t targetArch;
    uint32_t win32Error;
    int32_t processExitCode;
};

static_assert(sizeof(NativeLaunchConfig) == 8852);

constexpr uint32_t NewConsoleFlag = 1u << 31;
static_assert(sizeof(NativeLaunchResult) == 20);

std::wstring BoundedWideString(const wchar_t* src, size_t maxCap)
{
    if (!src || maxCap == 0u)
        return {};
    const size_t len = wcsnlen(src, maxCap);
    return std::wstring(src, len);
}

std::wstring ResolveBinDirectory(const wchar_t* overrideDir, size_t overrideCap)
{
    std::wstring dir;
    if (overrideDir && overrideCap > 0u && overrideDir[0] != L'\0')
    {
        dir = BoundedWideString(overrideDir, overrideCap);
    }
    else
    {
        wchar_t modPath[520] = {};
        const DWORD len = GetModuleFileNameW(g_bridgeModule, modPath, ARRAYSIZE(modPath));
        if (len > 0u && len < ARRAYSIZE(modPath))
        {
            dir.assign(modPath, len);
            const size_t slash = dir.find_last_of(L"\\/");
            if (slash != std::wstring::npos)
                dir.erase(slash);
        }
    }

    while (!dir.empty() && (dir.back() == L'\\' || dir.back() == L'/'))
    {
        dir.pop_back();
    }

    return dir;
}

bool StartsWithVSpoofPrefix(const std::wstring& entry)
{
    static constexpr wchar_t kPrefix[] = L"VSPOOF_";
    static constexpr size_t kPrefixLen = 7;
    if (entry.size() < kPrefixLen)
        return false;
    return vspoof::StringUtils::AsciiEqualsIW(entry.c_str(), kPrefix, kPrefixLen);
}

std::wstring EnvKeyOf(const std::wstring& entry)
{
    const size_t start = (!entry.empty() && entry[0] == L'=') ? 1u : 0u;
    const size_t eq = entry.find(L'=', start);
    if (eq == std::wstring::npos)
        return entry;
    return entry.substr(0, eq);
}

std::vector<wchar_t> BuildChildEnvironmentBlock(
    const NativeLaunchConfig& cfg,
    const std::wstring& hook64Path,
    const std::wstring& hook32Path,
    const std::wstring& helper64Path,
    const std::wstring& helper32Path
)
{
    std::vector<std::wstring> entries;

    LPWCH envStrings = GetEnvironmentStringsW();
    if (envStrings)
    {
        LPCWSTR p = envStrings;
        while (*p != L'\0')
        {
            const size_t len = wcslen(p);
            std::wstring item(p, len);
            if (!StartsWithVSpoofPrefix(item))
            {
                entries.push_back(std::move(item));
            }
            p += len + 1;
        }
        FreeEnvironmentStringsW(envStrings);
    }

    auto addUInt = [&](const wchar_t* name, uint32_t value) {
        wchar_t numBuf[32] = {};
        swprintf(numBuf, ARRAYSIZE(numBuf), L"%lu", static_cast<unsigned long>(value));
        std::wstring kv(name);
        kv.push_back(L'=');
        kv.append(numBuf);
        entries.push_back(std::move(kv));
    };

    auto addStr = [&](const wchar_t* name, const wchar_t* value, size_t maxCap) {
        if (!value || maxCap == 0u || value[0] == L'\0')
            return;
        const size_t len = wcsnlen(value, maxCap);
        if (len == 0u)
            return;
        std::wstring kv(name);
        kv.push_back(L'=');
        kv.append(value, len);
        entries.push_back(std::move(kv));
    };

    addUInt(L"VSPOOF_ACTIVE", 1u);
    addUInt(L"VSPOOF_MAJOR", cfg.major);
    addUInt(L"VSPOOF_MINOR", cfg.minor);
    addUInt(L"VSPOOF_BUILD", cfg.build);
    addUInt(L"VSPOOF_REVISION", cfg.revision);
    addUInt(L"VSPOOF_SP", cfg.servicePack);
    addUInt(L"VSPOOF_DEVICE_FAMILY", cfg.deviceFamily);
    addUInt(L"VSPOOF_FLAGS", cfg.flags & ~NewConsoleFlag);

    addStr(L"VSPOOF_DISPLAY_VERSION", cfg.displayVersion, ARRAYSIZE(cfg.displayVersion));
    addStr(L"VSPOOF_RELEASE_ID", cfg.releaseId, ARRAYSIZE(cfg.releaseId));
    addStr(L"VSPOOF_PRODUCT_NAME", cfg.productName, ARRAYSIZE(cfg.productName));
    addStr(L"VSPOOF_EDITION_ID", cfg.editionId, ARRAYSIZE(cfg.editionId));
    addStr(L"VSPOOF_EXTRA_FILES", cfg.extraSystemFiles, ARRAYSIZE(cfg.extraSystemFiles));
    addStr(L"VSPOOF_HOOK64", hook64Path.c_str(), hook64Path.size());
    addStr(L"VSPOOF_HOOK32", hook32Path.c_str(), hook32Path.size());
    addStr(L"VSPOOF_HELPER64", helper64Path.c_str(), helper64Path.size());
    addStr(L"VSPOOF_HELPER32", helper32Path.c_str(), helper32Path.size());

    std::sort(entries.begin(), entries.end(), [](const std::wstring& a, const std::wstring& b) {
        const std::wstring ka = EnvKeyOf(a);
        const std::wstring kb = EnvKeyOf(b);
        return _wcsicmp(ka.c_str(), kb.c_str()) < 0;
    });

    std::vector<wchar_t> block;
    for (const std::wstring& e : entries)
    {
        block.insert(block.end(), e.begin(), e.end());
        block.push_back(L'\0');
    }
    block.push_back(L'\0');
    return block;
}

}

BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpvReserved)
{
    (void)lpvReserved;
    if (fdwReason == DLL_PROCESS_ATTACH)
    {
        g_bridgeModule = hinstDLL;
        DisableThreadLibraryCalls(hinstDLL);
    }
    return TRUE;
}

extern "C" __declspec(dllexport) int32_t __stdcall VsDetectPeArchitecture(const wchar_t* exePath)
{
    return static_cast<int32_t>(vspoof::ProcessInjector::DetectPeArchitecture(exePath));
}

extern "C" __declspec(dllexport) int32_t __stdcall VsGetHostOsVersion(
    uint32_t* major,
    uint32_t* minor,
    uint32_t* build,
    uint32_t* ubr
)
{
    if (major) *major = 0u;
    if (minor) *minor = 0u;
    if (build) *build = 0u;
    if (ubr)   *ubr   = 0u;

    HMODULE hNtDll = GetModuleHandleW(L"ntdll.dll");
    if (!hNtDll)
        return 0;

    using PFN_RtlGetVersion = NTSTATUS (NTAPI *)(PRTL_OSVERSIONINFOW);
    auto pfnRtlGetVersion = reinterpret_cast<PFN_RtlGetVersion>(
        GetProcAddress(hNtDll, "RtlGetVersion")
    );
    if (!pfnRtlGetVersion)
        return 0;

    RTL_OSVERSIONINFOEXW info = {};
    info.dwOSVersionInfoSize = sizeof(info);
    if (!NT_SUCCESS(pfnRtlGetVersion(reinterpret_cast<PRTL_OSVERSIONINFOW>(&info))))
        return 0;

    if (major) *major = info.dwMajorVersion;
    if (minor) *minor = info.dwMinorVersion;
    if (build) *build = info.dwBuildNumber;

    if (ubr)
    {
        DWORD ubrVal = 0;
        DWORD ubrSize = sizeof(ubrVal);
        if (RegGetValueW(
                HKEY_LOCAL_MACHINE,
                L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
                L"UBR",
                RRF_RT_REG_DWORD,
                nullptr,
                &ubrVal,
                &ubrSize) == ERROR_SUCCESS)
        {
            *ubr = ubrVal;
        }
    }

    return 1;
}

extern "C" __declspec(dllexport) int32_t __stdcall VsLaunchProcess(
    const NativeLaunchConfig* config,
    NativeLaunchResult* result
)
{
    try
    {
        if (result)
        {
            std::memset(result, 0, sizeof(*result));
        }

    if (!config || !result || config->structSize != sizeof(NativeLaunchConfig) ||
        config->targetPath[0] == L'\0')
    {
        if (result)
            result->win32Error = ERROR_INVALID_PARAMETER;
        return 0;
    }

    const std::wstring targetPathStr = BoundedWideString(config->targetPath, ARRAYSIZE(config->targetPath));
    if (targetPathStr.empty())
    {
        result->win32Error = ERROR_INVALID_PARAMETER;
        return 0;
    }

    const std::wstring binDir = ResolveBinDirectory(config->binDirectory, ARRAYSIZE(config->binDirectory));
    if (binDir.empty())
    {
        result->win32Error = ERROR_PATH_NOT_FOUND;
        return 0;
    }

    const std::wstring hook64Path   = binDir + L"\\VersionSpoofHook64.dll";
    const std::wstring hook32Path   = binDir + L"\\VersionSpoofHook32.dll";
    const std::wstring helper64Path = binDir + L"\\VersionSpoofHelper64.exe";
    const std::wstring helper32Path = binDir + L"\\VersionSpoofHelper32.exe";

    vspoof::SpoofConfig injectCfg = {};
    injectCfg.active       = true;
    injectCfg.major        = config->major;
    injectCfg.minor        = config->minor;
    injectCfg.build        = config->build;
    injectCfg.revision     = config->revision;
    injectCfg.servicePack  = config->servicePack;
    injectCfg.deviceFamily = config->deviceFamily;
    injectCfg.flags        = config->flags & ~NewConsoleFlag;
    vspoof::StringUtils::CopyWideTruncated(injectCfg.displayVersion, ARRAYSIZE(injectCfg.displayVersion), config->displayVersion);
    vspoof::StringUtils::CopyWideTruncated(injectCfg.releaseId, ARRAYSIZE(injectCfg.releaseId), config->releaseId);
    vspoof::StringUtils::CopyWideTruncated(injectCfg.productName, ARRAYSIZE(injectCfg.productName), config->productName);
    vspoof::StringUtils::CopyWideTruncated(injectCfg.editionId, ARRAYSIZE(injectCfg.editionId), config->editionId);
    vspoof::StringUtils::CopyWideTruncated(injectCfg.extraSystemFiles, ARRAYSIZE(injectCfg.extraSystemFiles), config->extraSystemFiles);
    vspoof::StringUtils::CopyWideTruncated(injectCfg.hook64Path, ARRAYSIZE(injectCfg.hook64Path), hook64Path.c_str());
    vspoof::StringUtils::CopyWideTruncated(injectCfg.hook32Path, ARRAYSIZE(injectCfg.hook32Path), hook32Path.c_str());
    vspoof::StringUtils::CopyWideTruncated(injectCfg.helper64Path, ARRAYSIZE(injectCfg.helper64Path), helper64Path.c_str());
    vspoof::StringUtils::CopyWideTruncated(injectCfg.helper32Path, ARRAYSIZE(injectCfg.helper32Path), helper32Path.c_str());

    std::vector<wchar_t> envBlock = BuildChildEnvironmentBlock(
        *config,
        hook64Path,
        hook32Path,
        helper64Path,
        helper32Path
    );

    const std::wstring argsStr = BoundedWideString(config->arguments, ARRAYSIZE(config->arguments));
    const std::wstring workDirStr = BoundedWideString(config->workingDirectory, ARRAYSIZE(config->workingDirectory));

    std::wstring cmdLineStr;
    cmdLineStr.push_back(L'"');
    cmdLineStr.append(targetPathStr);
    cmdLineStr.push_back(L'"');
    if (!argsStr.empty())
    {
        cmdLineStr.push_back(L' ');
        cmdLineStr.append(argsStr);
    }

    std::vector<wchar_t> cmdLineBuf(cmdLineStr.begin(), cmdLineStr.end());
    cmdLineBuf.push_back(L'\0');

    LPCWSTR workDir = !workDirStr.empty() ? workDirStr.c_str() : nullptr;

    STARTUPINFOW si = {};
    si.cb = sizeof(si);
    PROCESS_INFORMATION pi = {};
    const DWORD creationFlags = CREATE_SUSPENDED | CREATE_UNICODE_ENVIRONMENT |
        ((config->flags & NewConsoleFlag) != 0u ? CREATE_NEW_CONSOLE : 0u);

    if (!CreateProcessW(
            targetPathStr.c_str(),
            cmdLineBuf.data(),
            nullptr,
            nullptr,
            FALSE,
            creationFlags,
            envBlock.data(),
            workDir,
            &si,
            &pi))
    {
        result->win32Error = GetLastError();
        return 0;
    }

    result->processId = pi.dwProcessId;

    uint32_t targetArch = 0u;
    DWORD injectErr = ERROR_SUCCESS;
    const bool injected = vspoof::ProcessInjector::InjectIntoChildProcess(
        pi.hProcess,
        pi.dwProcessId,
        injectCfg,
        &targetArch,
        &injectErr
    );
    result->targetArch = targetArch;

    if (!injected)
    {
        TerminateProcess(pi.hProcess, 1u);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        result->win32Error = injectErr ? injectErr : ERROR_GEN_FAILURE;
        return 0;
    }

    ResumeThread(pi.hThread);
    CloseHandle(pi.hThread);

    if (config->waitForExit != 0u)
    {
        WaitForSingleObject(pi.hProcess, INFINITE);
        DWORD exitCode = 0u;
        GetExitCodeProcess(pi.hProcess, &exitCode);
        result->processExitCode = static_cast<int32_t>(exitCode);
    }

    CloseHandle(pi.hProcess);
    result->success = 1;
    result->win32Error = ERROR_SUCCESS;
    return 1;
    }
    catch (...)
    {
        if (result)
        {
            result->win32Error = ERROR_OUTOFMEMORY;
        }
        return 0;
    }
}
