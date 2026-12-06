#include "ProcessInjector.hpp"
#include <winternl.h>
#include <cstdio>

int wmain(int argc, wchar_t** argv)
{
    if (argc != 3 && argc != 4)
        return ERROR_INVALID_PARAMETER;
    using ReadVersion = NTSTATUS (NTAPI *)(PRTL_OSVERSIONINFOW);
    const auto readVersion = reinterpret_cast<ReadVersion>(GetProcAddress(GetModuleHandleW(L"ntdll.dll"), "RtlGetVersion"));
    if (!readVersion)
        return ERROR_PROC_NOT_FOUND;
    RTL_OSVERSIONINFOW baseline = {};
    baseline.dwOSVersionInfoSize = sizeof(baseline);
    if (readVersion(&baseline) != 0)
        return ERROR_INVALID_DATA;
    vspoof::SpoofConfig cfg = {};
    cfg.active = true;
    cfg.major = 6;
    cfg.minor = 1;
    cfg.build = 7601;
    cfg.flags = vspoof::SpoofFlags::SpoofPeb;
    DWORD error = 0;
    if (argc == 4 && wcscmp(argv[3], L"--signature-blocked") == 0)
    {
        using SetMitigation = BOOL (WINAPI *)(PROCESS_MITIGATION_POLICY, PVOID, SIZE_T);
        const auto set = reinterpret_cast<SetMitigation>(GetProcAddress(GetModuleHandleW(L"kernel32.dll"), "SetProcessMitigationPolicy"));
        PROCESS_MITIGATION_BINARY_SIGNATURE_POLICY signature = {};
        signature.MicrosoftSignedOnly = 1;
        if (!set || !set(ProcessSignaturePolicy, &signature, sizeof(signature)))
            return 110;
        const bool applied = vspoof::ProcessInjector::InjectViaHelper(argv[2], GetCurrentProcessId(), argv[1], &error, nullptr, &cfg);
        if (applied || error != ERROR_INVALID_IMAGE_HASH)
            return 111;
        std::puts("Signature policy rejection correctly classified.");
        return 0;
    }
    if (!vspoof::ProcessInjector::InjectViaHelper(argv[2], GetCurrentProcessId(), argv[1], &error, nullptr, &cfg))
        return static_cast<int>(error);
    RTL_OSVERSIONINFOW observed = {};
    observed.dwOSVersionInfoSize = sizeof(observed);
    readVersion(&observed);
    if (observed.dwMajorVersion != 6 || observed.dwMinorVersion != 1 || observed.dwBuildNumber != 7601)
        return 101;
    cfg.major = 10;
    cfg.minor = 0;
    cfg.build = 19045;
    if (!vspoof::ProcessInjector::InjectViaHelper(argv[2], GetCurrentProcessId(), argv[1], &error, nullptr, &cfg))
        return static_cast<int>(error);
    readVersion(&observed);
    if (observed.dwBuildNumber != 19045)
        return 102;
    vspoof::HookControlRequest request = {};
    request.size = sizeof(request);
    request.version = 1;
    request.operation = vspoof::HookOperation::Query;
    if (vspoof::ExecuteRemoteControl(GetCurrentProcess(), argv[1], request) != 0 || !request.active)
        return 103;
    request.operation = vspoof::HookOperation::Deactivate;
    if (vspoof::ExecuteRemoteControl(GetCurrentProcess(), argv[1], request) != 0 || request.active)
        return 104;
    readVersion(&observed);
    if (observed.dwMajorVersion != baseline.dwMajorVersion || observed.dwMinorVersion != baseline.dwMinorVersion || observed.dwBuildNumber != baseline.dwBuildNumber)
        return 105;
    request.operation = vspoof::HookOperation::Apply;
    request.config = cfg;
    request.version = 99;
    if (vspoof::ExecuteRemoteControl(GetCurrentProcess(), argv[1], request) != ERROR_REVISION_MISMATCH)
        return 106;
    request.version = 1;
    request.config.build = 0;
    if (vspoof::ExecuteRemoteControl(GetCurrentProcess(), argv[1], request) != ERROR_INVALID_PARAMETER)
        return 107;
    SetEnvironmentVariableW(L"VSPOOF_LEASE_MS", L"200");
    if (!vspoof::ProcessInjector::InjectViaHelper(argv[2], GetCurrentProcessId(), argv[1], &error, nullptr, &cfg))
        return 108;
    SetEnvironmentVariableW(L"VSPOOF_LEASE_MS", nullptr);
    Sleep(1600);
    readVersion(&observed);
    if (observed.dwBuildNumber != baseline.dwBuildNumber)
        return 109;
    std::puts("Native control: apply, update, query, deactivate and validation passed.");
    return 0;
}
