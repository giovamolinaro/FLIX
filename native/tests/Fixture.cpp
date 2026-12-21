#include <windows.h>
#include <shellapi.h>
#include <shlwapi.h>
#include <strsafe.h>
#include <stdio.h>

#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "shlwapi.lib")

int wmain()
{
    wchar_t exePath[32768];
    DWORD n = GetModuleFileNameW(nullptr, exePath, 32768);
    if (n == 0 || n >= 32767)
        return 2;
    wchar_t directory[32768];
    if (FAILED(StringCchCopyW(directory, 32768, exePath)))
        return 2;
    PathRemoveFileSpecW(directory);
    wchar_t logPath[32768];
    if (FAILED(StringCchCopyW(logPath, 32768, directory)))
        return 2;
    if (!PathAppendW(logPath, L"invoke-log.txt"))
        return 2;

    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    HANDLE file = CreateFileW(logPath, GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE)
        return 3;
    DWORD written = 0;
    const wchar_t bom = 0xFEFF;
    if (GetFileSize(file, nullptr) == 0)
        WriteFile(file, &bom, sizeof(bom), &written, nullptr);
    wchar_t line[32768];
    StringCchPrintfW(line, 32768, L"CMDLINE=%s\r\nARGC=%d\r\n", GetCommandLineW(), argc);
    WriteFile(file, line, (DWORD)(wcslen(line) * sizeof(wchar_t)), &written, nullptr);
    for (int i = 0; argv != nullptr && i < argc; ++i)
    {
        StringCchPrintfW(line, 32768, L"ARG%d=%s\r\n", i, argv[i]);
        WriteFile(file, line, (DWORD)(wcslen(line) * sizeof(wchar_t)), &written, nullptr);
    }
    WriteFile(file, L"END\r\n", 5 * sizeof(wchar_t), &written, nullptr);
    CloseHandle(file);
    if (argv != nullptr)
        LocalFree(argv);
    return 0;
}
