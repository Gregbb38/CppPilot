#include "crashhandler.h"

#include <windows.h>
#include <dbghelp.h>
#include <cwchar>

namespace
{
    wchar_t g_dumpPath[MAX_PATH] = L"orders.dmp";

    LONG WINAPI WriteDump(EXCEPTION_POINTERS* exception)
    {
        HANDLE file = CreateFileW(g_dumpPath, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file != INVALID_HANDLE_VALUE)
        {
            MINIDUMP_EXCEPTION_INFORMATION information{ GetCurrentThreadId(), exception, FALSE };
            const auto type = static_cast<MINIDUMP_TYPE>(MiniDumpWithDataSegs | MiniDumpWithIndirectlyReferencedMemory
                | MiniDumpWithFullMemoryInfo | MiniDumpWithThreadInfo);
            MiniDumpWriteDump(GetCurrentProcess(), GetCurrentProcessId(), file, type, &information, nullptr, nullptr);
            CloseHandle(file);
        }
        return EXCEPTION_EXECUTE_HANDLER;
    }
}

void InstallCrashHandler(const wchar_t* dumpPath)
{
    wcsncpy_s(g_dumpPath, dumpPath, _TRUNCATE);
    SetUnhandledExceptionFilter(WriteDump);
}
