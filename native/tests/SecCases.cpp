// Casi A-F del laboratorio SEC-HF01. Non registra classi e non scrive nel Registro.
#include <windows.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <shobjidl.h>
#include <strsafe.h>
#include <stdio.h>
#include <string>

#include "..\\FlixShellModern06A\\Catalog.generated.h"

#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "uuid.lib")

static FILE* g_out = nullptr;

static void Line(const wchar_t* text)
{
    fwprintf(g_out, L"%s\n", text);
    fflush(g_out);
    wprintf(L"%s\n", text);
}

static std::wstring Hr(HRESULT hr)
{
    wchar_t buffer[32];
    StringCchPrintfW(buffer, 32, L"0x%08X", static_cast<unsigned>(hr));
    return buffer;
}

static bool WriteBytes(const wchar_t* path, const void* data, DWORD size)
{
    HANDLE file = CreateFileW(path, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE)
        return false;
    DWORD written = 0;
    BOOL ok = WriteFile(file, data, size, &written, nullptr);
    CloseHandle(file);
    return ok == TRUE && written == size;
}

static IExplorerCommand* FirstChild(IExplorerCommand* parent)
{
    IEnumExplorerCommand* enumerator = nullptr;
    if (FAILED(parent->EnumSubCommands(&enumerator)) || enumerator == nullptr)
        return nullptr;
    IExplorerCommand* child = nullptr;
    ULONG fetched = 0;
    HRESULT hr = enumerator->Next(1, &child, &fetched);
    enumerator->Release();
    if (hr != S_OK || fetched != 1)
        return nullptr;
    return child;
}

static void Probe(HMODULE module, const wchar_t* name, const wchar_t* path, const wchar_t* logPath)
{
    using GetClass = HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**);
    auto getClass = reinterpret_cast<GetClass>(GetProcAddress(module, "DllGetClassObject"));
    wchar_t line[1024];
    if (getClass == nullptr)
    {
        StringCchPrintfW(line, 1024, L"%s\tBLOCKED\tDllGetClassObject assente", name);
        Line(line);
        return;
    }
    DeleteFileW(logPath);
    IClassFactory* factory = nullptr;
    HRESULT hr = getClass(kPngClsid, IID_IClassFactory, reinterpret_cast<void**>(&factory));
    if (FAILED(hr) || factory == nullptr)
    {
        StringCchPrintfW(line, 1024, L"%s\tFAIL\tclass factory %s", name, Hr(hr).c_str());
        Line(line);
        return;
    }
    IExplorerCommand* parent = nullptr;
    hr = factory->CreateInstance(nullptr, IID_PPV_ARGS(&parent));
    factory->Release();
    if (FAILED(hr) || parent == nullptr)
    {
        StringCchPrintfW(line, 1024, L"%s\tFAIL\tparent %s", name, Hr(hr).c_str());
        Line(line);
        return;
    }
    IExplorerCommand* child = FirstChild(parent);
    parent->Release();
    if (child == nullptr)
    {
        StringCchPrintfW(line, 1024, L"%s\tFAIL\tniente figlio", name);
        Line(line);
        return;
    }
    IShellItem* item = nullptr;
    hr = SHCreateItemFromParsingName(path, nullptr, IID_PPV_ARGS(&item));
    if (FAILED(hr) || item == nullptr)
    {
        child->Release();
        StringCchPrintfW(line, 1024, L"%s\tFAIL\tshell item %s", name, Hr(hr).c_str());
        Line(line);
        return;
    }
    IShellItemArray* array = nullptr;
    hr = SHCreateShellItemArrayFromShellItem(item, IID_PPV_ARGS(&array));
    PWSTR display = nullptr;
    item->GetDisplayName(SIGDN_FILESYSPATH, &display);
    item->Release();
    if (FAILED(hr) || array == nullptr)
    {
        CoTaskMemFree(display);
        child->Release();
        StringCchPrintfW(line, 1024, L"%s\tFAIL\tarray %s", name, Hr(hr).c_str());
        Line(line);
        return;
    }
    LARGE_INTEGER frequency, start, stop;
    QueryPerformanceFrequency(&frequency);
    EXPCMDSTATE state = ECS_HIDDEN;
    QueryPerformanceCounter(&start);
    HRESULT stateHr = child->GetState(array, FALSE, &state);
    QueryPerformanceCounter(&stop);
    double stateMs = (stop.QuadPart - start.QuadPart) * 1000.0 / frequency.QuadPart;
    QueryPerformanceCounter(&start);
    HRESULT invokeHr = child->Invoke(array, nullptr);
    QueryPerformanceCounter(&stop);
    double invokeMs = (stop.QuadPart - start.QuadPart) * 1000.0 / frequency.QuadPart;
    array->Release();
    child->Release();
    bool log = GetFileAttributesW(logPath) != INVALID_FILE_ATTRIBUTES;
    StringCchPrintfW(line, 1024, L"%s\tstate=%s/%d\tinvoke=%s\tlog=%d\tstateMs=%.3f\tinvokeMs=%.3f\tdisplay=%s",
        name, Hr(stateHr).c_str(), static_cast<int>(state), Hr(invokeHr).c_str(), log ? 1 : 0, stateMs, invokeMs,
        display == nullptr ? L"" : display);
    CoTaskMemFree(display);
    Line(line);
}

static bool Run(const wchar_t* command)
{
    wchar_t mutableCommand[1024];
    StringCchCopyW(mutableCommand, 1024, command);
    STARTUPINFOW si = {};
    si.cb = sizeof(si);
    PROCESS_INFORMATION pi = {};
    if (!CreateProcessW(nullptr, mutableCommand, nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi))
        return false;
    WaitForSingleObject(pi.hProcess, 15000);
    DWORD code = 1;
    GetExitCodeProcess(pi.hProcess, &code);
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    return code == 0;
}

int wmain(int argc, wchar_t** argv)
{
    if (argc < 4)
    {
        wprintf(L"uso: SecCases.exe <dll> <workdir> <fixture.exe>\n");
        return 2;
    }
    wchar_t outPath[MAX_PATH];
    StringCchCopyW(outPath, MAX_PATH, argv[2]);
    StringCchCatW(outPath, MAX_PATH, L"\\sec-cases.txt");
    if (_wfopen_s(&g_out, outPath, L"w, ccs=UTF-8") != 0 || g_out == nullptr)
        return 3;
    CreateDirectoryW(argv[2], nullptr);
    const unsigned char png[] = {
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53,
        0xDE, 0x00, 0x00, 0x00, 0x0C, 0x49, 0x44, 0x41, 0x54, 0x08, 0xD7, 0x63, 0xF8, 0xCF, 0xC0, 0x50,
        0x0F, 0x00, 0x04, 0x85, 0x01, 0x80, 0x84, 0xA9, 0x8C, 0x21, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45,
        0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82
    };
    wchar_t realDir[MAX_PATH], nested[MAX_PATH], photo[MAX_PATH], linkDir[MAX_PATH], via[MAX_PATH];
    StringCchPrintfW(realDir, MAX_PATH, L"%s\\reale", argv[2]);
    StringCchPrintfW(nested, MAX_PATH, L"%s\\reale\\livello", argv[2]);
    StringCchPrintfW(photo, MAX_PATH, L"%s\\reale\\livello\\sorgente.png", argv[2]);
    StringCchPrintfW(linkDir, MAX_PATH, L"%s\\junction", argv[2]);
    StringCchPrintfW(via, MAX_PATH, L"%s\\junction\\livello\\sorgente.png", argv[2]);
    CreateDirectoryW(realDir, nullptr);
    CreateDirectoryW(nested, nullptr);
    WriteBytes(photo, png, sizeof(png));
    wchar_t keep[MAX_PATH];
    StringCchPrintfW(keep, MAX_PATH, L"%s\\KEEP.txt", realDir);
    WriteBytes(keep, "KEEP", 4);
    wchar_t linkCmd[1024];
    StringCchPrintfW(linkCmd, 1024, L"cmd.exe /c mklink /J \"%s\" \"%s\"", linkDir, realDir);
    bool junction = Run(linkCmd);
    Line(junction ? L"SETUP\tjunction\tOK" : L"SETUP\tjunction\tFAIL");

    wchar_t symlink[MAX_PATH];
    StringCchPrintfW(symlink, MAX_PATH, L"%s\\reale\\livello\\sorgente-link.png", argv[2]);
    StringCchPrintfW(linkCmd, 1024, L"cmd.exe /c mklink \"%s\" \"%s\"", symlink, photo);
    bool symlinkOk = Run(linkCmd);
    Line(symlinkOk ? L"SETUP\tsymlink-file\tOK" : L"SETUP\tsymlink-file\tBLOCKED");

    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    HMODULE module = LoadLibraryW(argv[1]);
    if (module == nullptr)
    {
        Line(L"LOAD\tFAIL");
        fclose(g_out);
        return 4;
    }
    wchar_t loaded[32768];
    DWORD n = GetModuleFileNameW(module, loaded, 32768);
    wchar_t line[1024];
    StringCchPrintfW(line, 1024, L"LOAD\tOK\trequested=%s\tmodule=%s", argv[1], n == 0 ? L"" : loaded);
    Line(line);
    wchar_t layout[MAX_PATH], exePath[MAX_PATH], dllPath[MAX_PATH], logPath[MAX_PATH];
    StringCchCopyW(layout, MAX_PATH, argv[1]);
    PathRemoveFileSpecW(layout);
    StringCchPrintfW(exePath, MAX_PATH, L"%s\\Flix.exe", layout);
    StringCchPrintfW(dllPath, MAX_PATH, L"%s\\Flix.dll", layout);
    StringCchPrintfW(logPath, MAX_PATH, L"%s\\invoke-log.txt", layout);
    CopyFileW(argv[3], exePath, FALSE);
    WriteBytes(dllPath, "core", 4);
    Probe(module, L"POSITIVE", photo, logPath);
    if (junction)
        Probe(module, L"CASE_B_ANCESTOR", via, logPath);
    else
        Line(L"CASE_B_ANCESTOR\tBLOCKED\tjunction non creata");
    if (symlinkOk)
        Probe(module, L"CASE_A_FILE", symlink, logPath);
    else
        Line(L"CASE_A_FILE\tBLOCKED\tsymlink non creato");
    FreeLibrary(module);

    auto layoutProbe = [&](const wchar_t* name, const wchar_t* dllToLoad)
    {
        wchar_t dir[MAX_PATH];
        StringCchCopyW(dir, MAX_PATH, dllToLoad);
        PathRemoveFileSpecW(dir);
        wchar_t localLog[MAX_PATH];
        StringCchPrintfW(localLog, MAX_PATH, L"%s\\invoke-log.txt", dir);
        DeleteFileW(localLog);
        HMODULE loadedModule = LoadLibraryW(dllToLoad);
        wchar_t seen[32768];
        DWORD got = loadedModule == nullptr ? 0 : GetModuleFileNameW(loadedModule, seen, 32768);
        wchar_t info[1024];
        StringCchPrintfW(info, 1024, L"%s_LOADER\tload=%d\trequested=%s\tmodule=%s", name, loadedModule != nullptr ? 1 : 0, dllToLoad, got == 0 ? L"" : seen);
        Line(info);
        if (loadedModule == nullptr)
        {
            StringCchPrintfW(info, 1024, L"%s\tBLOCKED\tLoadLibrary %lu", name, GetLastError());
            Line(info);
            return;
        }
        Probe(loadedModule, name, photo, localLog);
        FreeLibrary(loadedModule);
    };

    wchar_t caseDir[MAX_PATH];
    StringCchPrintfW(caseDir, MAX_PATH, L"%s\\case-c", argv[2]);
    CreateDirectoryW(caseDir, nullptr);
    wchar_t caseDll[MAX_PATH];
    StringCchPrintfW(caseDll, MAX_PATH, L"%s\\FlixShellModern06A.dll", caseDir);
    StringCchPrintfW(linkCmd, 1024, L"cmd.exe /c mklink \"%s\" \"%s\"", caseDll, argv[1]);
    if (Run(linkCmd))
    {
        CopyFileW(argv[3], (std::wstring(caseDir) + L"\\Flix.exe").c_str(), FALSE);
        WriteBytes((std::wstring(caseDir) + L"\\Flix.dll").c_str(), "core", 4);
        layoutProbe(L"CASE_C_DLL", caseDll);
    }
    else
        Line(L"CASE_C_DLL\tBLOCKED\tsymlink dll non creato");

    StringCchPrintfW(caseDir, MAX_PATH, L"%s\\case-d-target", argv[2]);
    CreateDirectoryW(caseDir, nullptr);
    wchar_t caseLink[MAX_PATH];
    StringCchPrintfW(caseLink, MAX_PATH, L"%s\\case-d-link", argv[2]);
    CopyFileW(argv[1], (std::wstring(caseDir) + L"\\FlixShellModern06A.dll").c_str(), FALSE);
    CopyFileW(argv[3], (std::wstring(caseDir) + L"\\Flix.exe").c_str(), FALSE);
    WriteBytes((std::wstring(caseDir) + L"\\Flix.dll").c_str(), "core", 4);
    StringCchPrintfW(linkCmd, 1024, L"cmd.exe /c mklink /J \"%s\" \"%s\"", caseLink, caseDir);
    if (Run(linkCmd))
        layoutProbe(L"CASE_D_DLL_ANCESTOR", (std::wstring(caseLink) + L"\\FlixShellModern06A.dll").c_str());
    else
        Line(L"CASE_D_DLL_ANCESTOR\tBLOCKED\tjunction non creata");

    StringCchPrintfW(caseDir, MAX_PATH, L"%s\\case-e", argv[2]);
    CreateDirectoryW(caseDir, nullptr);
    CopyFileW(argv[1], (std::wstring(caseDir) + L"\\FlixShellModern06A.dll").c_str(), FALSE);
    WriteBytes((std::wstring(caseDir) + L"\\Flix.dll").c_str(), "core", 4);
    StringCchPrintfW(linkCmd, 1024, L"cmd.exe /c mklink \"%s\\Flix.exe\" \"%s\"", caseDir, argv[3]);
    if (Run(linkCmd))
        layoutProbe(L"CASE_E_EXE", (std::wstring(caseDir) + L"\\FlixShellModern06A.dll").c_str());
    else
        Line(L"CASE_E_EXE\tBLOCKED\tsymlink exe non creato");

    StringCchPrintfW(caseDir, MAX_PATH, L"%s\\case-f-target", argv[2]);
    CreateDirectoryW(caseDir, nullptr);
    CopyFileW(argv[1], (std::wstring(caseDir) + L"\\FlixShellModern06A.dll").c_str(), FALSE);
    CopyFileW(argv[3], (std::wstring(caseDir) + L"\\Flix.exe").c_str(), FALSE);
    WriteBytes((std::wstring(caseDir) + L"\\Flix.dll").c_str(), "core", 4);
    StringCchPrintfW(caseLink, MAX_PATH, L"%s\\case-f-link", argv[2]);
    StringCchPrintfW(linkCmd, 1024, L"cmd.exe /c mklink /J \"%s\" \"%s\"", caseLink, caseDir);
    if (Run(linkCmd))
        layoutProbe(L"CASE_F_EXE_ANCESTOR", (std::wstring(caseLink) + L"\\FlixShellModern06A.dll").c_str());
    else
        Line(L"CASE_F_EXE_ANCESTOR\tBLOCKED\tjunction non creata");
    CoUninitialize();
    fclose(g_out);
    return 0;
}
