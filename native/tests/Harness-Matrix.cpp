// Harness 06C-V: matrice COM 35 CLSID, 40 estensioni, 313 invoke controllati (Fixture.exe).
#include <windows.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <shobjidl.h>
#include <shellapi.h>
#include <strsafe.h>
#include <new>
#include <string>
#include <vector>
#include <stdio.h>

#include "..\\FlixShellModern06A\\Catalog.generated.h"

#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "uuid.lib")

static int g_fail = 0;
static FILE* g_out = nullptr;

static void Check(const wchar_t* name, bool ok, const wchar_t* detail = L"")
{
    fwprintf(g_out, L"%s\t%s\t%s\n", ok ? L"PASS" : L"FAIL", name, detail == nullptr ? L"" : detail);
    fflush(g_out);
    if (!ok) ++g_fail;
}

static std::wstring Hr(HRESULT hr)
{
    wchar_t b[16];
    StringCchPrintfW(b, 16, L"0x%08X", static_cast<unsigned>(hr));
    return b;
}

static bool WriteBytes(const wchar_t* path, const void* data, DWORD size)
{
    HANDLE h = CreateFileW(path, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD w = 0;
    BOOL ok = WriteFile(h, data, size, &w, nullptr);
    CloseHandle(h);
    return ok && w == size;
}

static bool WriteText(const wchar_t* path, const wchar_t* text)
{
    int n = WideCharToMultiByte(CP_UTF8, 0, text, -1, nullptr, 0, nullptr, nullptr);
    if (n <= 1) return false;
    std::vector<char> buf(static_cast<size_t>(n));
    WideCharToMultiByte(CP_UTF8, 0, text, -1, buf.data(), n, nullptr, nullptr);
    return WriteBytes(path, buf.data(), static_cast<DWORD>(n - 1));
}

static IShellItemArray* RealItems(const wchar_t* path)
{
    IShellItem* item = nullptr;
    if (FAILED(SHCreateItemFromParsingName(path, nullptr, IID_PPV_ARGS(&item)))) return nullptr;
    IShellItemArray* arr = nullptr;
    HRESULT hr = SHCreateShellItemArrayFromShellItem(item, IID_PPV_ARGS(&arr));
    item->Release();
    return SUCCEEDED(hr) ? arr : nullptr;
}

static std::wstring FreeStr(PWSTR p)
{
    std::wstring s = p ? p : L"";
    CoTaskMemFree(p);
    return s;
}

static bool EnumChildren(IExplorerCommand* parent, std::vector<IExplorerCommand*>& out)
{
    out.clear();
    IEnumExplorerCommand* en = nullptr;
    if (FAILED(parent->EnumSubCommands(&en)) || !en) return false;
    for (;;)
    {
        IExplorerCommand* child = nullptr;
        ULONG n = 0;
        if (en->Next(1, &child, &n) != S_OK || !child) break;
        out.push_back(child);
    }
    en->Release();
    return true;
}

static void ReleaseChildren(std::vector<IExplorerCommand*>& v)
{
    for (auto* c : v) c->Release();
    v.clear();
}

static IExplorerCommand* FindTitle(const std::vector<IExplorerCommand*>& v, const wchar_t* title)
{
    for (auto* c : v)
    {
        PWSTR t = nullptr;
        if (SUCCEEDED(c->GetTitle(nullptr, &t)))
        {
            bool m = t && wcscmp(t, title) == 0;
            CoTaskMemFree(t);
            if (m) return c;
        }
    }
    return nullptr;
}

static std::wstring LogPath(const wchar_t* exe)
{
    wchar_t dir[32768];
    StringCchCopyW(dir, 32768, exe);
    PathRemoveFileSpecW(dir);
    wchar_t log[32768];
    StringCchCopyW(log, 32768, dir);
    PathAppendW(log, L"invoke-log.txt");
    return log;
}

static bool ReadInvokeLog(const std::wstring& path, std::vector<std::wstring>& args, bool* ended)
{
    args.clear();
    if (ended) *ended = false;
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD sz = GetFileSize(h, nullptr);
    std::vector<wchar_t> data(sz / 2 + 2, 0);
    DWORD rd = 0;
    ReadFile(h, data.data(), sz, &rd, nullptr);
    CloseHandle(h);
    std::wstring text(data.data(), rd / sizeof(wchar_t));
    if (!text.empty() && text[0] == 0xFEFF) text.erase(0, 1);
    if (text.find(L"END") != std::wstring::npos && ended) *ended = true;
    const wchar_t* cur = text.c_str();
    while (*cur)
    {
        const wchar_t* e = cur;
        while (*e && *e != L'\r' && *e != L'\n') ++e;
        std::wstring line(cur, e);
        if (line.size() > 4 && line.rfind(L"ARG", 0) == 0 && iswdigit(line[3]))
        {
            size_t eq = line.find(L'=');
            if (eq != std::wstring::npos) args.push_back(line.substr(eq + 1));
        }
        cur = e;
        while (*cur == L'\r' || *cur == L'\n') ++cur;
    }
    return args.size() >= 5;
}

static bool WaitLog(const wchar_t* exe, std::vector<std::wstring>& args)
{
    std::wstring log = LogPath(exe);
    for (int i = 0; i < 200; ++i)
    {
        bool ended = false;
        if (ReadInvokeLog(log, args, &ended) && ended) return true;
        Sleep(25);
    }
    return false;
}

static bool PathSame(const wchar_t* a, const wchar_t* b)
{
    if (a == nullptr || b == nullptr) return false;
    wchar_t fa[32768];
    wchar_t fb[32768];
    if (GetFullPathNameW(a, 32768, fa, nullptr) == 0 || GetFullPathNameW(b, 32768, fb, nullptr) == 0)
        return _wcsicmp(a, b) == 0;
    return _wcsicmp(fa, fb) == 0;
}

static bool InvokeOk(const wchar_t* exe, const wchar_t* format, const wchar_t* file)
{
    std::vector<std::wstring> args;
    if (!WaitLog(exe, args) || args.size() != 5) return false;
    return PathSame(args[0].c_str(), exe)
        && args[1] == L"--convert-menu" && _wcsicmp(args[2].c_str(), format) == 0 && args[3] == L"--files"
        && PathSame(args[4].c_str(), file);
}

static const ExtensionBinding* BindingFor(const wchar_t* ext)
{
    for (int i = 0; i < kExtensionBindingCount; ++i)
    {
        if (_wcsicmp(kExtensionBindings[i].Filter, ext) == 0) return &kExtensionBindings[i];
        if (kExtensionBindings[i].AlsoAccept[0] && _wcsicmp(kExtensionBindings[i].AlsoAccept, ext) == 0)
            return &kExtensionBindings[i];
    }
    return nullptr;
}

static int CountForExtension(const wchar_t* filter)
{
    int n = 0;
    for (size_t i = 0; i < sizeof(kShellCommands) / sizeof(kShellCommands[0]); ++i)
        if (_wcsicmp(kShellCommands[i].Extension, filter) == 0) ++n;
    return n;
}

static std::wstring SamplePath(const wchar_t* work, const wchar_t* ext)
{
    std::wstring stem = ext;
    if (!stem.empty() && stem[0] == L'.') stem.erase(0, 1);
    wchar_t p[MAX_PATH];
    StringCchPrintfW(p, MAX_PATH, L"%s\\matrix\\sample-%s%s", work, stem.c_str(), ext);
    return p;
}

static void EnsureSample(const std::wstring& path, const wchar_t* ext)
{
    CreateDirectoryW((path.substr(0, path.find_last_of(L'\\'))).c_str(), nullptr);
    if (PathFileExistsW(path.c_str())) return;
    if (_wcsicmp(ext, L".png") == 0 || _wcsicmp(ext, L".jpg") == 0 || _wcsicmp(ext, L".jpeg") == 0 || _wcsicmp(ext, L".gif") == 0 || _wcsicmp(ext, L".bmp") == 0 || _wcsicmp(ext, L".webp") == 0 || _wcsicmp(ext, L".tif") == 0 || _wcsicmp(ext, L".tiff") == 0)
    {
        const unsigned char png[] = { 0x89, 'P', 'N', 'G', 0x0D, 0x0A, 0x1A, 0x0A };
        WriteBytes(path.c_str(), png, sizeof(png));
        return;
    }
  if (_wcsicmp(ext, L".exe") == 0 || _wcsicmp(ext, L".avi") == 0 || _wcsicmp(ext, L".wmv") == 0 || _wcsicmp(ext, L".wma") == 0)
    {
        WriteBytes(path.c_str(), "MZ", 2);
        return;
    }
    WriteText(path.c_str(), L"FLIX_MATRIX_SAMPLE\r\n");
}

typedef HRESULT (STDAPICALLTYPE* GetClassFn)(REFCLSID, REFIID, void**);

int wmain(int argc, wchar_t** argv)
{
    if (argc < 4)
    {
        wprintf(L"uso: Harness-Matrix.exe <dll> <work> <fixture-Flix.exe>\n");
        return 2;
    }
    const wchar_t* dllPath = argv[1];
    const wchar_t* work = argv[2];
    const wchar_t* fixture = argv[3];
    wchar_t results[MAX_PATH];
    StringCchPrintfW(results, MAX_PATH, L"%s\\matrix-results.txt", work);
    if (_wfopen_s(&g_out, results, L"w, ccs=UTF-8") != 0 || !g_out) return 2;

    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);

    std::wstring layout = std::wstring(work) + L"\\matrix-layout";
    CreateDirectoryW(layout.c_str(), nullptr);
    std::wstring layoutDll = layout + L"\\FlixShellModern06A.dll";
    std::wstring layoutExe = layout + L"\\Flix.exe";
    std::wstring layoutProd = layout + L"\\Flix.dll";
    CopyFileW(dllPath, layoutDll.c_str(), FALSE);
    CopyFileW(fixture, layoutExe.c_str(), FALSE);
    WriteBytes(layoutProd.c_str(), "fixture", 7);

    HMODULE mod = LoadLibraryW(layoutDll.c_str());
    Check(L"LoadLibrary.layout", mod != nullptr, layoutDll.c_str());
    if (!mod) { fclose(g_out); return 1; }
    auto getClass = reinterpret_cast<GetClassFn>(GetProcAddress(mod, "DllGetClassObject"));
    Check(L"Export.DllGetClassObject", getClass != nullptr);

    wchar_t matrixDir[MAX_PATH];
    StringCchPrintfW(matrixDir, MAX_PATH, L"%s\\matrix", work);
    CreateDirectoryW(matrixDir, nullptr);

    const wchar_t* securityRoots[] = { L".aac", L".pdf", L".mp4", L".csv", L".yaml" };
    for (const wchar_t* secExt : securityRoots)
    {
        const ExtensionBinding* b = BindingFor(secExt);
        if (!b) continue;
        IClassFactory* f = nullptr;
        HRESULT hr = getClass(b->Clsid, IID_IClassFactory, reinterpret_cast<void**>(&f));
        Check((std::wstring(L"ClassFactory.") + secExt).c_str(), SUCCEEDED(hr) && f, Hr(hr).c_str());
        if (!f) continue;
        IExplorerCommand* parent = nullptr;
        hr = f->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&parent));
        f->Release();
        std::vector<IExplorerCommand*> kids;
        bool en = parent && EnumChildren(parent, kids);
        wchar_t tag[64];
        StringCchPrintfW(tag, 64, L"Enum.%s", secExt + 1);
        wchar_t cnt[16];
        StringCchPrintfW(cnt, 16, L"%zu", kids.size());
        Check(tag, en && kids.size() == static_cast<size_t>(CountForExtension(b->Filter)), cnt);
        std::wstring sample = SamplePath(work, b->Filter);
        EnsureSample(sample, b->Filter);
        if (b->AlsoAccept[0])
        {
            std::wstring alias = SamplePath(work, b->AlsoAccept);
            EnsureSample(alias, b->AlsoAccept);
        }
        if (parent)
        {
            std::wstring bogus = layout + L"\\flix-shell-modern-06a.exe-path.txt";
            WriteText(bogus.c_str(), L"C:\\Windows\\System32\\cmd.exe");
            DeleteFileW(LogPath(layoutExe.c_str()).c_str());
            parent->Invoke(RealItems(sample.c_str()), nullptr);
            Check((std::wstring(L"Config.malevola.") + secExt).c_str(),
                GetFileAttributesW(LogPath(layoutExe.c_str()).c_str()) == INVALID_FILE_ATTRIBUTES);
            DeleteFileW(bogus.c_str());
        }
        ReleaseChildren(kids);
        if (parent) parent->Release();
    }

    for (int bi = 0; bi < kExtensionBindingCount; ++bi)
    {
        const ExtensionBinding& b = kExtensionBindings[bi];
        wchar_t name[96];
        StringCchPrintfW(name, 96, L"CLSID.%s", b.Filter + 1);
        IClassFactory* f = nullptr;
        HRESULT hr = getClass(b.Clsid, IID_IClassFactory, reinterpret_cast<void**>(&f));
        Check(name, SUCCEEDED(hr) && f, Hr(hr).c_str());
        if (!f) continue;
        IExplorerCommand* parent = nullptr;
        hr = f->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&parent));
        f->Release();
        wchar_t nf[96];
        StringCchPrintfW(nf, 96, L"IExplorerCommand.%s", b.Filter + 1);
        Check(nf, SUCCEEDED(hr) && parent, Hr(hr).c_str());
        if (!parent) continue;
        PWSTR title = nullptr;
        parent->GetTitle(nullptr, &title);
        std::wstring pt = FreeStr(title);
        Check((std::wstring(L"Title.") + b.Filter).c_str(), pt == kParentTitle, pt.c_str());
        EXPCMDFLAGS fl = static_cast<EXPCMDFLAGS>(-1);
        parent->GetFlags(&fl);
        Check((std::wstring(L"Flags.") + b.Filter).c_str(), fl == ECF_HASSUBCOMMANDS);
        std::vector<IExplorerCommand*> kids;
        EnumChildren(parent, kids);
        int expected = CountForExtension(b.Filter);
        wchar_t ec[16];
        StringCchPrintfW(ec, 16, L"%zu/%d", kids.size(), expected);
        Check((std::wstring(L"Count.") + b.Filter).c_str(), kids.size() == static_cast<size_t>(expected), ec);
        std::wstring sample = SamplePath(work, b.Filter);
        EnsureSample(sample, b.Filter);
        IShellItemArray* own = RealItems(sample.c_str());
        EXPCMDSTATE st = ECS_HIDDEN;
        parent->GetState(own, FALSE, &st);
        Check((std::wstring(L"State.enabled.") + b.Filter).c_str(), own && st == ECS_ENABLED);
        // Fixture fuori catalogo: .bin non e tra i filtri ne tra gli alias.
        std::wstring wrongPath = SamplePath(work, L".bin");
        EnsureSample(wrongPath, L".bin");
        IShellItemArray* wrong = RealItems(wrongPath.c_str());
        parent->GetState(wrong, FALSE, &st);
        wchar_t wrongDetail[32];
        StringCchPrintfW(wrongDetail, 32, L"state=%d", static_cast<int>(st));
        Check((std::wstring(L"State.wrongExt.") + b.Filter).c_str(), wrong && st == ECS_HIDDEN, wrongDetail);
        DeleteFileW(LogPath(layoutExe.c_str()).c_str());
        parent->Invoke(own, nullptr);
        Check((std::wstring(L"Parent.noInvoke.") + b.Filter).c_str(),
            GetFileAttributesW(LogPath(layoutExe.c_str()).c_str()) == INVALID_FILE_ATTRIBUTES);
        if (kids.size() > 0 && own)
        {
            kids[0]->Invoke(wrong, nullptr);
            bool rejected = GetFileAttributesW(LogPath(layoutExe.c_str()).c_str()) == INVALID_FILE_ATTRIBUTES;
            Check((std::wstring(L"Child.rejectWrong.") + b.Filter).c_str(), rejected, rejected ? L"nessun log" : L"log presente");
        }
        if (own) own->Release();
        if (wrong) wrong->Release();
        ReleaseChildren(kids);
        parent->Release();
    }

    int invokeIndex = 0;
    const size_t cmdTotal = sizeof(kShellCommands) / sizeof(kShellCommands[0]);
    for (size_t ci = 0; ci < cmdTotal; ++ci)
    {
        const ShellCommand& cmd = kShellCommands[ci];
        const ExtensionBinding* b = BindingFor(cmd.Extension);
        if (!b) { Check(L"Binding.mancante", false, cmd.Extension); continue; }
        IClassFactory* f = nullptr;
        if (FAILED(getClass(b->Clsid, IID_IClassFactory, reinterpret_cast<void**>(&f))) || !f) continue;
        IExplorerCommand* parent = nullptr;
        f->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&parent));
        f->Release();
        std::vector<IExplorerCommand*> kids;
        EnumChildren(parent, kids);
        wchar_t expectedTitle[96];
        StringCchPrintfW(expectedTitle, 96, L"Converti in %s", cmd.Format);
        IExplorerCommand* child = FindTitle(kids, expectedTitle);
        std::wstring sample = SamplePath(work, cmd.Extension);
        EnsureSample(sample, cmd.Extension);
        DeleteFileW(LogPath(layoutExe.c_str()).c_str());
        HRESULT ihr = child ? child->Invoke(RealItems(sample.c_str()), nullptr) : E_FAIL;
        Sleep(80);
        wchar_t iname[128];
        StringCchPrintfW(iname, 128, L"Invoke.%03d.%s.%s", ++invokeIndex, cmd.Extension + 1, cmd.Format);
        bool ok = SUCCEEDED(ihr) && InvokeOk(layoutExe.c_str(), cmd.Format, sample.c_str());
        Sleep(40);
        Check(iname, child != nullptr && ok, Hr(ihr).c_str());
        ReleaseChildren(kids);
        if (parent) parent->Release();
    }

    Check(L"Invoke.total", invokeIndex == 313, std::to_wstring(invokeIndex).c_str());
    FreeLibrary(mod);
    CoUninitialize();
    fwprintf(g_out, L"ESITO\t%s\tfail=%d\n", g_fail == 0 ? L"PASS" : L"FAIL", g_fail);
    fclose(g_out);
    return g_fail == 0 ? 0 : 1;
}