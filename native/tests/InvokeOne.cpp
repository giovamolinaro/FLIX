#include <windows.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <shobjidl.h>
#include <strsafe.h>
#include <stdio.h>
#include <string>
#include <vector>
#include "..\\FlixShellModern06A\\Catalog.generated.h"

#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "shlwapi.lib")

static IShellItemArray* Items(const wchar_t* p) {
    IShellItem* it = nullptr;
    if (FAILED(SHCreateItemFromParsingName(p, nullptr, IID_PPV_ARGS(&it)))) return nullptr;
    IShellItemArray* a = nullptr;
    HRESULT hr = SHCreateShellItemArrayFromShellItem(it, IID_PPV_ARGS(&a));
    it->Release();
    return SUCCEEDED(hr) ? a : nullptr;
}

static bool ReadLog(const wchar_t* exe, std::vector<std::wstring>& args) {
    wchar_t dir[32768], log[32768];
    StringCchCopyW(dir, 32768, exe);
    PathRemoveFileSpecW(dir);
    StringCchPrintfW(log, 32768, L"%s\\invoke-log.txt", dir);
    HANDLE h = CreateFileW(log, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD sz = GetFileSize(h, nullptr);
    std::vector<wchar_t> buf(sz / 2 + 4, 0);
    DWORD rd = 0;
    ReadFile(h, buf.data(), sz, &rd, nullptr);
    CloseHandle(h);
    std::wstring t(buf.data(), rd / 2);
    if (!t.empty() && t[0] == 0xFEFF) t.erase(0, 1);
    if (t.find(L"END") == std::wstring::npos) return false;
    const wchar_t* c = t.c_str();
    while (*c) {
        const wchar_t* e = c; while (*e && *e != L'\r' && *e != L'\n') ++e;
        std::wstring line(c, e);
        if (line.size() > 4 && line.rfind(L"ARG", 0) == 0 && iswdigit(line[3])) {
            size_t eq = line.find(L'=');
            if (eq != std::wstring::npos) args.push_back(line.substr(eq + 1));
        }
        c = e; while (*c == L'\r' || *c == L'\n') ++c;
    }
    return args.size() >= 5;
}

static bool SamePath(const wchar_t* a, const wchar_t* b) {
    wchar_t fa[32768], fb[32768];
    if (!GetFullPathNameW(a, 32768, fa, nullptr) || !GetFullPathNameW(b, 32768, fb, nullptr)) return _wcsicmp(a, b) == 0;
    return _wcsicmp(fa, fb) == 0;
}

static IExplorerCommand* FindFmt(std::vector<IExplorerCommand*>& kids, const wchar_t* fmt) {
    wchar_t title[64];
    StringCchPrintfW(title, 64, L"Converti in %s", fmt);
    for (auto* k : kids) {
        PWSTR t = nullptr;
        if (SUCCEEDED(k->GetTitle(nullptr, &t))) {
            bool m = t && wcscmp(t, title) == 0;
            CoTaskMemFree(t);
            if (m) return k;
        }
    }
    return nullptr;
}

int wmain(int argc, wchar_t** argv) {
    if (argc < 7) return 2;
    const wchar_t* dll = argv[1];
    const wchar_t* layout = argv[2];
    const wchar_t* fixture = argv[3];
    const wchar_t* ext = argv[4];
    const wchar_t* fmt = argv[5];
    const wchar_t* file = argv[6];
    CreateDirectoryW(layout, nullptr);
    std::wstring ld = layout; ld += L"\\FlixShellModern06A.dll";
    std::wstring le = layout; le += L"\\Flix.exe";
    CopyFileW(dll, ld.c_str(), FALSE);
    CopyFileW(fixture, le.c_str(), FALSE);
    {
        std::wstring lp = layout; lp += L"\\Flix.dll";
        HANDLE hf = CreateFileW(lp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
        if (hf != INVALID_HANDLE_VALUE) { DWORD w = 0; WriteFile(hf, "f", 1, &w, nullptr); CloseHandle(hf); }
    }
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    HMODULE mod = LoadLibraryW(ld.c_str());
    if (!mod) return 3;
    const ExtensionBinding* b = nullptr;
    for (int i = 0; i < kExtensionBindingCount; ++i) {
        if (_wcsicmp(kExtensionBindings[i].Filter, ext) == 0) { b = &kExtensionBindings[i]; break; }
        if (kExtensionBindings[i].AlsoAccept[0] && _wcsicmp(kExtensionBindings[i].AlsoAccept, ext) == 0) { b = &kExtensionBindings[i]; break; }
    }
    if (!b) return 4;
    auto getClass = reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(mod, "DllGetClassObject"));
    IClassFactory* fac = nullptr;
  if (!getClass || FAILED(getClass(b->Clsid, IID_IClassFactory, (void**)&fac)) || !fac) return 5;
    IExplorerCommand* parent = nullptr;
    fac->CreateInstance(nullptr, IID_IExplorerCommand, (void**)&parent);
    fac->Release();
    std::vector<IExplorerCommand*> kids;
    IEnumExplorerCommand* en = nullptr;
    parent->EnumSubCommands(&en);
    for (;;) {
        IExplorerCommand* ch = nullptr; ULONG n = 0;
        if (!en || en->Next(1, &ch, &n) != S_OK || !ch) break;
        kids.push_back(ch);
    }
    if (en) en->Release();
    IExplorerCommand* child = FindFmt(kids, fmt);
    wchar_t log[32768];
    StringCchPrintfW(log, 32768, L"%s\\invoke-log.txt", layout);
    DeleteFileW(log);
    IShellItemArray* arr = Items(file);
    HRESULT hr = child && arr ? child->Invoke(arr, nullptr) : E_FAIL;
    bool ok = false;
    for (int i = 0; i < 120 && !ok; ++i) {
        std::vector<std::wstring> args;
        if (ReadLog(le.c_str(), args)) {
            ok = SUCCEEDED(hr) && SamePath(args[0].c_str(), le.c_str()) && args[1] == L"--convert-menu"
                && _wcsicmp(args[2].c_str(), fmt) == 0 && args[3] == L"--files" && SamePath(args[4].c_str(), file);
        }
        if (!ok) Sleep(25);
    }
    for (auto* k : kids) k->Release();
    if (parent) parent->Release();
    if (arr) arr->Release();
    FreeLibrary(mod);
    CoUninitialize();
    return ok ? 0 : 1;
}