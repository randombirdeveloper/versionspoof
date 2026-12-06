#pragma once

#include "SpoofConfig.hpp"

namespace vspoof {

class ProcessInjector {
public:
    using PFN_CreateProcessW = BOOL (WINAPI *)(
        LPCWSTR,
        LPWSTR,
        LPSECURITY_ATTRIBUTES,
        LPSECURITY_ATTRIBUTES,
        BOOL,
        DWORD,
        LPVOID,
        LPCWSTR,
        LPSTARTUPINFOW,
        LPPROCESS_INFORMATION
    );

    static constexpr uint32_t CurrentArch() noexcept
    {
#if defined(_WIN64)
        return 64u;
#else
        return 32u;
#endif
    }

    static inline uint32_t DetectPeArchitecture(LPCWSTR exePath) noexcept
    {
        if (!exePath || !*exePath)
            return 0u;

        HANDLE hFile = CreateFileW(
            exePath,
            GENERIC_READ,
            FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
            nullptr,
            OPEN_EXISTING,
            FILE_ATTRIBUTE_NORMAL,
            nullptr
        );
        if (hFile == INVALID_HANDLE_VALUE)
            return 0u;

        LARGE_INTEGER fileSize = {};
        if (!GetFileSizeEx(hFile, &fileSize) || fileSize.QuadPart < static_cast<LONGLONG>(sizeof(IMAGE_DOS_HEADER)))
        {
            CloseHandle(hFile);
            return 0u;
        }

        IMAGE_DOS_HEADER dosHeader = {};
        DWORD bytesRead = 0;
        if (!ReadFile(hFile, &dosHeader, sizeof(dosHeader), &bytesRead, nullptr) ||
            bytesRead != sizeof(dosHeader) ||
            dosHeader.e_magic != IMAGE_DOS_SIGNATURE ||
            dosHeader.e_lfanew < static_cast<LONG>(sizeof(IMAGE_DOS_HEADER)))
        {
            CloseHandle(hFile);
            return 0u;
        }

        const LONGLONG minNtTail = static_cast<LONGLONG>(sizeof(DWORD) + sizeof(IMAGE_FILE_HEADER));
        if (static_cast<LONGLONG>(dosHeader.e_lfanew) > fileSize.QuadPart - minNtTail)
        {
            CloseHandle(hFile);
            return 0u;
        }

        LARGE_INTEGER offset = {};
        offset.QuadPart = dosHeader.e_lfanew;
        if (!SetFilePointerEx(hFile, offset, nullptr, FILE_BEGIN))
        {
            CloseHandle(hFile);
            return 0u;
        }

        DWORD ntSignature = 0;
        IMAGE_FILE_HEADER fileHeader = {};
        if (!ReadFile(hFile, &ntSignature, sizeof(ntSignature), &bytesRead, nullptr) ||
            bytesRead != sizeof(ntSignature) ||
            ntSignature != IMAGE_NT_SIGNATURE ||
            !ReadFile(hFile, &fileHeader, sizeof(fileHeader), &bytesRead, nullptr) ||
            bytesRead != sizeof(fileHeader))
        {
            CloseHandle(hFile);
            return 0u;
        }

        CloseHandle(hFile);

        if (fileHeader.Machine == IMAGE_FILE_MACHINE_AMD64)
            return 64u;
        if (fileHeader.Machine == IMAGE_FILE_MACHINE_I386)
            return 32u;
        return 0u;
    }

    static inline uint32_t DetectProcessArchitecture(HANDLE hProcess) noexcept
    {
        if (!hProcess)
            return 0u;

        using PFN_IsWow64Process2 = BOOL (WINAPI *)(HANDLE, PUSHORT, PUSHORT);
        HMODULE hKernel32 = GetModuleHandleW(L"kernel32.dll");
        if (hKernel32)
        {
            auto pfnIsWow64Process2 = reinterpret_cast<PFN_IsWow64Process2>(
                GetProcAddress(hKernel32, "IsWow64Process2")
            );
            if (pfnIsWow64Process2)
            {
                USHORT processMachine = 0;
                USHORT nativeMachine = 0;
                if (pfnIsWow64Process2(hProcess, &processMachine, &nativeMachine))
                {
                    if (processMachine == IMAGE_FILE_MACHINE_UNKNOWN)
                    {
                        if (nativeMachine == IMAGE_FILE_MACHINE_AMD64)
                            return 64u;
                        if (nativeMachine == IMAGE_FILE_MACHINE_I386)
                            return 32u;
                        return 0u;
                    }
                    if (processMachine == IMAGE_FILE_MACHINE_I386)
                        return 32u;
                    if (processMachine == IMAGE_FILE_MACHINE_AMD64)
                        return 64u;
                    return 0u;
                }
            }
        }

        BOOL isWow64 = FALSE;
        if (IsWow64Process(hProcess, &isWow64))
        {
            if (isWow64)
                return 32u;

            SYSTEM_INFO si = {};
            GetNativeSystemInfo(&si);
            if (si.wProcessorArchitecture == PROCESSOR_ARCHITECTURE_AMD64)
                return 64u;
            if (si.wProcessorArchitecture == PROCESSOR_ARCHITECTURE_INTEL)
                return 32u;
        }

        return 0u;
    }

    static inline bool InjectDllSameArch(
        HANDLE hProcess,
        LPCWSTR dllPath,
        DWORD* outWin32Error = nullptr
    ) noexcept
    {
        if (outWin32Error)
            *outWin32Error = ERROR_SUCCESS;

        if (!hProcess || !dllPath || !*dllPath)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_INVALID_PARAMETER;
            return false;
        }

        static constexpr size_t kMaxDllPathCch = 32767u;
        const size_t pathLen = wcsnlen(dllPath, kMaxDllPathCch + 1u);
        if (pathLen == 0u || pathLen > kMaxDllPathCch)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_FILENAME_EXCED_RANGE;
            return false;
        }

        const size_t pathBytes = (pathLen + 1u) * sizeof(wchar_t);
        LPVOID remoteMem = VirtualAllocEx(
            hProcess,
            nullptr,
            pathBytes,
            MEM_COMMIT | MEM_RESERVE,
            PAGE_READWRITE
        );
        if (!remoteMem)
        {
            if (outWin32Error)
                *outWin32Error = GetLastError();
            return false;
        }

        SIZE_T written = 0;
        if (!WriteProcessMemory(hProcess, remoteMem, dllPath, pathBytes, &written) ||
            written != pathBytes)
        {
            const DWORD err = GetLastError();
            VirtualFreeEx(hProcess, remoteMem, 0, MEM_RELEASE);
            if (outWin32Error)
                *outWin32Error = err;
            return false;
        }

        HMODULE hKernel32 = GetModuleHandleW(L"kernel32.dll");
        auto pLoadLibraryW = hKernel32
            ? reinterpret_cast<LPTHREAD_START_ROUTINE>(GetProcAddress(hKernel32, "LoadLibraryW"))
            : nullptr;
        if (!pLoadLibraryW)
        {
            const DWORD err = GetLastError();
            VirtualFreeEx(hProcess, remoteMem, 0, MEM_RELEASE);
            if (outWin32Error)
                *outWin32Error = err ? err : ERROR_PROC_NOT_FOUND;
            return false;
        }

        HANDLE hRemoteThread = CreateRemoteThread(
            hProcess,
            nullptr,
            0,
            pLoadLibraryW,
            remoteMem,
            0,
            nullptr
        );
        if (!hRemoteThread)
        {
            const DWORD err = GetLastError();
            VirtualFreeEx(hProcess, remoteMem, 0, MEM_RELEASE);
            if (outWin32Error)
                *outWin32Error = err;
            return false;
        }

        const DWORD waitRes = WaitForSingleObject(hRemoteThread, 5000u);
        DWORD exitCode = 0;
        const BOOL gotExit = GetExitCodeThread(hRemoteThread, &exitCode);
        CloseHandle(hRemoteThread);

        if (waitRes != WAIT_OBJECT_0)
        {
            if (outWin32Error)
                *outWin32Error = (waitRes == WAIT_TIMEOUT) ? ERROR_TIMEOUT : GetLastError();
            return false;
        }

        VirtualFreeEx(hProcess, remoteMem, 0, MEM_RELEASE);

#if !defined(_WIN64)
        if (gotExit && exitCode == 0u)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_MOD_NOT_FOUND;
            return false;
        }
#else
        (void)gotExit;
        (void)exitCode;
#endif

        return true;
    }

    static inline bool InjectViaHelper(
        LPCWSTR helperPath,
        DWORD pid,
        LPCWSTR dllPath,
        DWORD* outWin32Error = nullptr,
        PFN_CreateProcessW createProcessFn = nullptr
    ) noexcept
    {
        if (outWin32Error)
            *outWin32Error = ERROR_SUCCESS;

        if (!helperPath || !*helperPath || !dllPath || !*dllPath || pid == 0u)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_INVALID_PARAMETER;
            return false;
        }

        wchar_t cmdLine[1280] = {};
        const int written = swprintf(
            cmdLine,
            ARRAYSIZE(cmdLine),
            L"\"%ls\" --pid %lu --dll \"%ls\"",
            helperPath,
            static_cast<unsigned long>(pid),
            dllPath
        );
        if (written <= 0 || static_cast<size_t>(written) >= ARRAYSIZE(cmdLine))
        {
            if (outWin32Error)
                *outWin32Error = ERROR_INSUFFICIENT_BUFFER;
            return false;
        }

        STARTUPINFOW si = {};
        si.cb = sizeof(si);
        PROCESS_INFORMATION pi = {};

        PFN_CreateProcessW fn = createProcessFn ? createProcessFn : &CreateProcessW;
        if (!fn(
                helperPath,
                cmdLine,
                nullptr,
                nullptr,
                FALSE,
                CREATE_NO_WINDOW,
                nullptr,
                nullptr,
                &si,
                &pi))
        {
            if (outWin32Error)
                *outWin32Error = GetLastError();
            return false;
        }

        CloseHandle(pi.hThread);
        const DWORD waitRes = WaitForSingleObject(pi.hProcess, 10000u);
        DWORD exitCode = 1u;
        if (waitRes == WAIT_OBJECT_0)
        {
            GetExitCodeProcess(pi.hProcess, &exitCode);
        }
        else
        {
            TerminateProcess(pi.hProcess, 1u);
            if (outWin32Error)
                *outWin32Error = (waitRes == WAIT_TIMEOUT) ? ERROR_TIMEOUT : GetLastError();
            CloseHandle(pi.hProcess);
            return false;
        }

        CloseHandle(pi.hProcess);
        if (exitCode != 0u)
        {
            if (outWin32Error)
                *outWin32Error = exitCode;
            return false;
        }

        return true;
    }

    static inline bool InjectIntoChildProcess(
        HANDLE hProcess,
        DWORD pid,
        const SpoofConfig& cfg,
        uint32_t* outTargetArch = nullptr,
        DWORD* outWin32Error = nullptr,
        PFN_CreateProcessW rawCreateProcessW = nullptr
    ) noexcept
    {
        const uint32_t targetArch = DetectProcessArchitecture(hProcess);
        if (outTargetArch)
            *outTargetArch = targetArch;

        if (targetArch != 64u && targetArch != 32u)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_BAD_EXE_FORMAT;
            return false;
        }

        LPCWSTR dllPath = (targetArch == 64u) ? cfg.hook64Path : cfg.hook32Path;
        if (!dllPath || !*dllPath)
        {
            if (outWin32Error)
                *outWin32Error = ERROR_FILE_NOT_FOUND;
            return false;
        }

        if (targetArch == CurrentArch())
        {
            return InjectDllSameArch(hProcess, dllPath, outWin32Error);
        }

        LPCWSTR helperPath = (targetArch == 64u) ? cfg.helper64Path : cfg.helper32Path;
        return InjectViaHelper(helperPath, pid, dllPath, outWin32Error, rawCreateProcessW);
    }
};

}
