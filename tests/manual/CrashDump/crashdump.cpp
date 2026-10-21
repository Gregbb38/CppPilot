// Writes its own minidump on an intentional access violation, without administrator rights
// or Windows Error Reporting settings. Usage: CrashDump.exe <dump path>
// Expected analysis: null pointer read in ComputeTotal, called from RunOrders and wmain,
// with count=2 and total=5 before the crash.
#include <windows.h>
#include <dbghelp.h>
#include <cwchar>

#pragma comment(lib, "dbghelp.lib")

static wchar_t g_dumpPath[MAX_PATH] = L"crashdump.dmp";

static LONG WINAPI WriteDump(EXCEPTION_POINTERS* exception)
{
    HANDLE file = CreateFileW(g_dumpPath, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file != INVALID_HANDLE_VALUE)
    {
        MINIDUMP_EXCEPTION_INFORMATION information{ GetCurrentThreadId(), exception, FALSE };
        const auto type = static_cast<MINIDUMP_TYPE>(MiniDumpWithDataSegs | MiniDumpWithIndirectlyReferencedMemory
            | MiniDumpWithFullMemoryInfo | MiniDumpWithThreadInfo | MiniDumpWithUnloadedModules);
        MiniDumpWriteDump(GetCurrentProcess(), GetCurrentProcessId(), file, type, &information, nullptr, nullptr);
        CloseHandle(file);
    }
    return EXCEPTION_EXECUTE_HANDLER;
}

struct Order
{
    int id;
    int quantity;
};

static int ComputeTotal(const Order* orders, int count)
{
    const char* marker = "CPPPILOT_DUMP_FIXTURE";
    int total = 0;
    for (int index = 0; index < count; ++index)
    {
        total += orders[index].quantity;
    }

    const Order* volatile missing = nullptr;
    total += missing->quantity; // Intentional null pointer read: the dump records this access violation.
    return total + marker[0];
}

static int RunOrders()
{
    const Order orders[] = { { 101, 2 }, { 202, 3 } };
    return ComputeTotal(orders, 2);
}

int wmain(int argc, wchar_t** argv)
{
    if (argc > 1)
    {
        wcsncpy_s(g_dumpPath, argv[1], _TRUNCATE);
    }
    SetUnhandledExceptionFilter(WriteDump);
    return RunOrders();
}
