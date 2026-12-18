#pragma once

#include "HookControl.hpp"
#include <tlhelp32.h>
#include <limits>

namespace vspoof {

inline HANDLE CreateModuleSnapshotWithRetry(DWORD pid) noexcept
{
    HANDLE snapshot = INVALID_HANDLE_VALUE;
    for (int attempt = 0; attempt < 8; ++attempt)
    {
        snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, pid);
        if (snapshot == INVALID_HANDLE_VALUE && GetLastError() == ERROR_BAD_LENGTH)
        {
            if (attempt + 1 < 8)
                Sleep(10u);
            continue;
        }
        break;
    }
    return snapshot;
}

inline DWORD ExecuteRemoteControl(HANDLE process, LPCWSTR dllPath, HookControlRequest& request) noexcept
{
    if (!process || !dllPath || !*dllPath)
        return ERROR_INVALID_PARAMETER;
    HMODULE local = LoadLibraryExW(dllPath, nullptr, DONT_RESOLVE_DLL_REFERENCES);
    if (!local)
        return GetLastError();
    auto entry = GetProcAddress(local, "VsControl");
    if (!entry)
        entry = GetProcAddress(local, "VsControl@4");
    const uintptr_t offset = entry ? reinterpret_cast<uintptr_t>(entry) - reinterpret_cast<uintptr_t>(local) : 0u;
    FreeLibrary(local);
    if (!offset)
        return ERROR_PROC_NOT_FOUND;
    const DWORD pid = GetProcessId(process);
    if (pid == 0u)
        return ERROR_INVALID_HANDLE;
    HANDLE snapshot = CreateModuleSnapshotWithRetry(pid);
    if (snapshot == INVALID_HANDLE_VALUE)
        return GetLastError();
    MODULEENTRY32W module = {};
    module.dwSize = sizeof(module);
    uintptr_t remoteEntry = 0u;
    if (Module32FirstW(snapshot, &module))
    {
        do
        {
            if (_wcsicmp(module.szExePath, dllPath) == 0 && offset < module.modBaseSize)
            {
                const uintptr_t base = reinterpret_cast<uintptr_t>(module.modBaseAddr);
                if (base <= std::numeric_limits<uintptr_t>::max() - offset)
                    remoteEntry = base + offset;
                break;
            }
        } while (Module32NextW(snapshot, &module));
    }
    CloseHandle(snapshot);
    if (!remoteEntry)
        return ERROR_MOD_NOT_FOUND;
    void* remote = VirtualAllocEx(process, nullptr, sizeof(request), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!remote)
        return GetLastError();
    SIZE_T transferred = 0;
    if (!WriteProcessMemory(process, remote, &request, sizeof(request), &transferred) || transferred != sizeof(request))
    {
        const DWORD error = GetLastError();
        VirtualFreeEx(process, remote, 0, MEM_RELEASE);
        return error ? error : ERROR_PARTIAL_COPY;
    }
    HANDLE thread = CreateRemoteThread(process, nullptr, 0,
        reinterpret_cast<LPTHREAD_START_ROUTINE>(remoteEntry), remote, 0, nullptr);
    if (!thread)
    {
        const DWORD error = GetLastError();
        VirtualFreeEx(process, remote, 0, MEM_RELEASE);
        return error;
    }
    const DWORD waited = WaitForSingleObject(thread, 5000u);
    DWORD error = ERROR_SUCCESS;
    if (waited == WAIT_OBJECT_0)
    {
        DWORD result = ERROR_GEN_FAILURE;
        if (!GetExitCodeThread(thread, &result))
            error = GetLastError();
        else if (!ReadProcessMemory(process, remote, &request, sizeof(request), &transferred) || transferred != sizeof(request))
            error = ERROR_PARTIAL_COPY;
        else
            error = result;
        VirtualFreeEx(process, remote, 0, MEM_RELEASE);
    }
    else
        error = waited == WAIT_TIMEOUT ? ERROR_TIMEOUT : GetLastError();
    CloseHandle(thread);
    return error;
}

inline void DeactivateStaleHookModules(HANDLE process, LPCWSTR currentDllPath) noexcept
{
    if (!process || !currentDllPath || !*currentDllPath)
        return;

    LPCWSTR currentFileName = StringUtils::GetFileNameW(currentDllPath);
    if (!currentFileName || !*currentFileName)
        return;

    const DWORD pid = GetProcessId(process);
    if (pid == 0u)
        return;
    HANDLE snapshot = CreateModuleSnapshotWithRetry(pid);
    if (snapshot == INVALID_HANDLE_VALUE)
        return;

    wchar_t stalePaths[8][MAX_PATH] = {};
    size_t staleCount = 0u;

    MODULEENTRY32W module = {};
    module.dwSize = sizeof(module);
    if (Module32FirstW(snapshot, &module))
    {
        do
        {
            if (_wcsicmp(module.szModule, currentFileName) == 0 &&
                _wcsicmp(module.szExePath, currentDllPath) != 0 &&
                staleCount < ARRAYSIZE(stalePaths))
            {
                StringUtils::CopyWideTruncated(stalePaths[staleCount], ARRAYSIZE(stalePaths[staleCount]), module.szExePath);
                ++staleCount;
            }
        } while (Module32NextW(snapshot, &module));
    }
    CloseHandle(snapshot);

    for (size_t i = 0; i < staleCount; ++i)
    {
        HookControlRequest deactivate = {};
        deactivate.size = sizeof(deactivate);
        deactivate.version = 1u;
        deactivate.operation = HookOperation::Deactivate;
        ExecuteRemoteControl(process, stalePaths[i], deactivate);
    }
}

}
