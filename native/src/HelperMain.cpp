#include "ProcessInjector.hpp"

namespace {

struct HelperArgs {
    DWORD pid;
    wchar_t dllPath[520];
};

bool NextToken(LPCWSTR& cursor, wchar_t* outBuf, size_t outCap) noexcept
{
    if (!cursor || !outBuf || outCap == 0)
        return false;

    while (*cursor == L' ' || *cursor == L'\t')
        ++cursor;

    if (*cursor == L'\0')
        return false;

    size_t len = 0;
    bool inQuotes = false;

    while (*cursor != L'\0')
    {
        if (*cursor == L'"')
        {
            inQuotes = !inQuotes;
            ++cursor;
            continue;
        }
        if (!inQuotes && (*cursor == L' ' || *cursor == L'\t'))
            break;

        if (len + 1 < outCap)
            outBuf[len++] = *cursor;
        ++cursor;
    }

    outBuf[len] = L'\0';
    return true;
}

bool ParseArgs(LPCWSTR cmdLine, HelperArgs& args) noexcept
{
    std::memset(&args, 0, sizeof(args));
    if (!cmdLine)
        return false;

    LPCWSTR cursor = cmdLine;
    wchar_t tok[520] = {};

    if (!NextToken(cursor, tok, ARRAYSIZE(tok)))
        return false;

    while (NextToken(cursor, tok, ARRAYSIZE(tok)))
    {
        if (_wcsicmp(tok, L"--pid") == 0)
        {
            wchar_t val[64] = {};
            if (!NextToken(cursor, val, ARRAYSIZE(val)))
                return false;
            wchar_t* endPtr = nullptr;
            const unsigned long parsed = wcstoul(val, &endPtr, 10);
            if (endPtr == val || parsed == 0ul)
                return false;
            args.pid = static_cast<DWORD>(parsed);
        }
        else if (_wcsicmp(tok, L"--dll") == 0)
        {
            if (!NextToken(cursor, args.dllPath, ARRAYSIZE(args.dllPath)))
                return false;
        }
    }

    return args.pid != 0u && args.dllPath[0] != L'\0';
}

}

int WINAPI wWinMain(HINSTANCE hInstance, HINSTANCE hPrevInstance, PWSTR lpCmdLine, int nShowCmd)
{
    (void)hInstance;
    (void)hPrevInstance;
    (void)lpCmdLine;
    (void)nShowCmd;

    HelperArgs args = {};
    if (!ParseArgs(GetCommandLineW(), args))
        return ERROR_INVALID_PARAMETER;

    HANDLE hProcess = OpenProcess(
        PROCESS_CREATE_THREAD |
        PROCESS_QUERY_INFORMATION |
        PROCESS_VM_OPERATION |
        PROCESS_VM_WRITE |
        PROCESS_VM_READ,
        FALSE,
        args.pid
    );
    if (!hProcess)
    {
        const DWORD err = GetLastError();
        return err ? static_cast<int>(err) : ERROR_ACCESS_DENIED;
    }

    DWORD injectErr = ERROR_SUCCESS;
    const bool ok = vspoof::ProcessInjector::InjectDllSameArch(hProcess, args.dllPath, &injectErr);
    CloseHandle(hProcess);

    if (!ok)
        return injectErr ? static_cast<int>(injectErr) : 1;

    return 0;
}
