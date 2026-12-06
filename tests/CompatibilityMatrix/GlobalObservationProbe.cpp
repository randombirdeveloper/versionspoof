#include <windows.h>
#include <winternl.h>
#include <cstdio>

int wmain()
{
    using ReadVersion = NTSTATUS (NTAPI *)(PRTL_OSVERSIONINFOW);
    const auto read = reinterpret_cast<ReadVersion>(GetProcAddress(GetModuleHandleW(L"ntdll.dll"), "RtlGetVersion"));
    if (!read)
        return ERROR_PROC_NOT_FOUND;
    for (int i = 0; i < 12; ++i)
    {
        RTL_OSVERSIONINFOW observed = {};
        observed.dwOSVersionInfoSize = sizeof(observed);
        if (read(&observed) != 0)
            return ERROR_INVALID_DATA;
        std::printf("%d %lu.%lu.%lu\n", i, observed.dwMajorVersion, observed.dwMinorVersion, observed.dwBuildNumber);
        std::fflush(stdout);
        Sleep(500);
    }
    return 0;
}
