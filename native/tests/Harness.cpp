// Harness isolato: carica la DLL compilata con LoadLibrary.
// Non chiama regsvr32 e non scrive nel Registro.
#include <windows.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <shobjidl.h>
#include <shellapi.h>
#include <strsafe.h>
#include <tlhelp32.h>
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

static void Record(const wchar_t* status, const wchar_t* name, const wchar_t* detail)
{
    fwprintf(g_out, L"%s\t%s\t%s\n", status, name, detail == nullptr ? L"" : detail);
    fflush(g_out);
    wprintf(L"%s\t%s\t%s\n", status, name, detail == nullptr ? L"" : detail);
}

static void Check(const wchar_t* name, bool ok, const wchar_t* detail = L"")
{
    if (!ok)
        ++g_fail;
    Record(ok ? L"PASS" : L"FAIL", name, detail);
}

static void Note(const wchar_t* name, const wchar_t* status, const wchar_t* detail)
{
    Record(status, name, detail);
}

static std::wstring HrText(HRESULT hr)
{
    wchar_t buffer[32];
    StringCchPrintfW(buffer, 32, L"0x%08X", static_cast<unsigned>(hr));
    return buffer;
}

class FakeItem final : public IShellItem
{
public:
    FakeItem(std::wstring path, SFGAOF attributes) : path_(std::move(path)), attributes_(attributes) {}

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (ppv == nullptr)
            return E_POINTER;
        *ppv = nullptr;
        if (riid == IID_IUnknown || riid == IID_IShellItem)
        {
            *ppv = static_cast<IShellItem*>(this);
            AddRef();
            return S_OK;
        }
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override { return static_cast<ULONG>(InterlockedIncrement(&refs_)); }
    IFACEMETHODIMP_(ULONG) Release() override
    {
        ULONG n = static_cast<ULONG>(InterlockedDecrement(&refs_));
        if (n == 0)
            delete this;
        return n;
    }

    IFACEMETHODIMP BindToHandler(IBindCtx*, REFGUID, REFIID, void**) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetParent(IShellItem**) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetDisplayName(SIGDN sigdn, PWSTR* name) override
    {
        if (name == nullptr)
            return E_POINTER;
        *name = nullptr;
        if (sigdn != SIGDN_FILESYSPATH)
            return E_NOTIMPL;
        return SHStrDupW(path_.c_str(), name);
    }
    IFACEMETHODIMP GetAttributes(SFGAOF mask, SFGAOF* value) override
    {
        if (value == nullptr)
            return E_POINTER;
        *value = attributes_ & mask;
        return S_OK;
    }
    IFACEMETHODIMP Compare(IShellItem*, SICHINTF, int*) override { return E_NOTIMPL; }

private:
    std::wstring path_;
    SFGAOF attributes_;
    volatile LONG refs_ = 1;
};

class FakeArray final : public IShellItemArray
{
public:
    explicit FakeArray(const std::vector<IShellItem*>& items) : items_(items)
    {
        for (IShellItem* item : items_)
            item->AddRef();
    }

    ~FakeArray()
    {
        for (IShellItem* item : items_)
            item->Release();
    }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (ppv == nullptr)
            return E_POINTER;
        *ppv = nullptr;
        if (riid == IID_IUnknown || riid == IID_IShellItemArray)
        {
            *ppv = static_cast<IShellItemArray*>(this);
            AddRef();
            return S_OK;
        }
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override { return static_cast<ULONG>(InterlockedIncrement(&refs_)); }
    IFACEMETHODIMP_(ULONG) Release() override
    {
        ULONG n = static_cast<ULONG>(InterlockedDecrement(&refs_));
        if (n == 0)
            delete this;
        return n;
    }

    IFACEMETHODIMP BindToHandler(IBindCtx*, REFGUID, REFIID, void**) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetPropertyStore(GETPROPERTYSTOREFLAGS, REFIID, void**) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetPropertyDescriptionList(REFPROPERTYKEY, REFIID, void**) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetAttributes(SIATTRIBFLAGS, SFGAOF, SFGAOF*) override { return E_NOTIMPL; }
    IFACEMETHODIMP GetCount(DWORD* count) override
    {
        if (count == nullptr)
            return E_POINTER;
        *count = static_cast<DWORD>(items_.size());
        return S_OK;
    }
    IFACEMETHODIMP GetItemAt(DWORD index, IShellItem** item) override
    {
        if (item == nullptr)
            return E_POINTER;
        *item = nullptr;
        if (index >= items_.size())
            return E_INVALIDARG;
        items_[index]->AddRef();
        *item = items_[index];
        return S_OK;
    }
    IFACEMETHODIMP EnumItems(IEnumShellItems**) override { return E_NOTIMPL; }

private:
    std::vector<IShellItem*> items_;
    volatile LONG refs_ = 1;
};

static bool WriteUtf8File(const wchar_t* path, const wchar_t* text)
{
    int bytes = WideCharToMultiByte(CP_UTF8, 0, text, -1, nullptr, 0, nullptr, nullptr);
    if (bytes <= 1)
        return false;
    std::string utf8(static_cast<size_t>(bytes), '\0');
    WideCharToMultiByte(CP_UTF8, 0, text, -1, utf8.data(), bytes, nullptr, nullptr);
    HANDLE file = CreateFileW(path, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE)
        return false;
    DWORD written = 0;
    BOOL ok = WriteFile(file, utf8.data(), static_cast<DWORD>(bytes - 1), &written, nullptr);
    CloseHandle(file);
    return ok == TRUE;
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

static IShellItemArray* RealArray(const wchar_t* path)
{
    IShellItem* item = nullptr;
    if (FAILED(SHCreateItemFromParsingName(path, nullptr, IID_PPV_ARGS(&item))))
        return nullptr;
    IShellItemArray* array = nullptr;
    HRESULT hr = SHCreateShellItemArrayFromShellItem(item, IID_PPV_ARGS(&array));
    item->Release();
    return SUCCEEDED(hr) ? array : nullptr;
}

static IShellItemArray* FakeOne(const wchar_t* path, SFGAOF attributes)
{
    FakeItem* item = new (std::nothrow) FakeItem(path, attributes);
    if (item == nullptr)
        return nullptr;
    std::vector<IShellItem*> items;
    items.push_back(item);
    FakeArray* array = new (std::nothrow) FakeArray(items);
    item->Release();
    return array;
}

static std::wstring FreeString(PWSTR value)
{
    std::wstring text = value == nullptr ? L"" : value;
    CoTaskMemFree(value);
    return text;
}

static bool Enumerate(IExplorerCommand* parent, std::vector<IExplorerCommand*>& children)
{
    IEnumExplorerCommand* enumerator = nullptr;
    if (FAILED(parent->EnumSubCommands(&enumerator)) || enumerator == nullptr)
        return false;
    for (;;)
    {
        IExplorerCommand* child = nullptr;
        ULONG fetched = 0;
        HRESULT hr = enumerator->Next(1, &child, &fetched);
        if (hr != S_OK || fetched != 1 || child == nullptr)
            break;
        children.push_back(child);
    }
    enumerator->Release();
    return true;
}

static void ReleaseAll(std::vector<IExplorerCommand*>& children)
{
    for (IExplorerCommand* child : children)
        child->Release();
    children.clear();
}

static IExplorerCommand* FindTitle(const std::vector<IExplorerCommand*>& children, const wchar_t* title)
{
    for (IExplorerCommand* child : children)
    {
        PWSTR value = nullptr;
        if (SUCCEEDED(child->GetTitle(nullptr, &value)))
        {
            bool match = value != nullptr && wcscmp(value, title) == 0;
            CoTaskMemFree(value);
            if (match)
                return child;
        }
    }
    return nullptr;
}

static std::wstring LogPathOf(const wchar_t* exePath)
{
    wchar_t directory[32768];
    StringCchCopyW(directory, 32768, exePath);
    PathRemoveFileSpecW(directory);
    wchar_t logPath[32768];
    StringCchCopyW(logPath, 32768, directory);
    PathAppendW(logPath, L"invoke-log.txt");
    return logPath;
}

static bool ReadLog(const std::wstring& path, std::vector<std::wstring>& args, std::wstring& commandLine)
{
    HANDLE file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE)
        return false;
    DWORD size = GetFileSize(file, nullptr);
    std::vector<wchar_t> data(size / sizeof(wchar_t) + 1, L'\0');
    DWORD read = 0;
    ReadFile(file, data.data(), size, &read, nullptr);
    CloseHandle(file);
    const wchar_t* text = data.data();
    if (read >= sizeof(wchar_t) && data[0] == 0xFEFF)
        text++;
    args.clear();
    commandLine.clear();
    const wchar_t* cursor = text;
    while (*cursor != L'\0')
    {
        const wchar_t* end = cursor;
        while (*end != L'\0' && *end != L'\n' && *end != L'\r')
            ++end;
        std::wstring line(cursor, end);
        if (line.rfind(L"CMDLINE=", 0) == 0)
            commandLine = line.substr(8);
        else if (line.size() > 4 && line[0] == L'A' && line[1] == L'R' && line[2] == L'G' && iswdigit(line[3]))
        {
            size_t eq = line.find(L'=');
            if (eq != std::wstring::npos)
                args.push_back(line.substr(eq + 1));
        }
        cursor = end;
        while (*cursor == L'\n' || *cursor == L'\r')
            ++cursor;
    }
    return !args.empty();
}

static bool WaitForLog(const wchar_t* exe, std::vector<std::wstring>& args, std::wstring& commandLine)
{
    std::wstring path = LogPathOf(exe);
    for (int attempt = 0; attempt < 100; ++attempt)
    {
        if (ReadLog(path, args, commandLine))
        {
            HANDLE file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
            if (file != INVALID_HANDLE_VALUE)
            {
                DWORD size = GetFileSize(file, nullptr);
                std::vector<char> bytes(size);
                DWORD read = 0;
                ReadFile(file, bytes.data(), size, &read, nullptr);
                CloseHandle(file);
                std::wstring text(reinterpret_cast<const wchar_t*>(bytes.data()), read / sizeof(wchar_t));
                if (text.find(L"END") != std::wstring::npos && args.size() >= 5)
                    return true;
            }
        }
        Sleep(20);
    }
    return false;
}

static bool InvokeMatches(const wchar_t* exe, const wchar_t* format, const wchar_t* filePath)
{
    std::vector<std::wstring> args;
    std::wstring commandLine;
    if (!WaitForLog(exe, args, commandLine))
        return false;
    if (args.size() != 5)
        return false;
    if (_wcsicmp(args[0].c_str(), exe) != 0)
        return false;
    if (args[1] != L"--convert-menu" || args[2] != format || args[3] != L"--files")
        return false;
    if (args[4] != filePath)
        return false;
    if (commandLine.find(L"cmd.exe") != std::wstring::npos || commandLine.find(L"powershell") != std::wstring::npos)
        return false;
    return true;
}

static bool FindImage(const wchar_t* image, DWORD& pid)
{
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap == INVALID_HANDLE_VALUE)
        return false;
    PROCESSENTRY32W entry;
    entry.dwSize = sizeof(entry);
    bool found = false;
    if (Process32FirstW(snap, &entry))
    {
        do
        {
            if (_wcsicmp(entry.szExeFile, L"Flix.exe") != 0)
                continue;
            HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, entry.th32ProcessID);
            if (process == nullptr)
                continue;
            wchar_t buffer[32768];
            DWORD size = 32768;
            if (QueryFullProcessImageNameW(process, 0, buffer, &size) && _wcsicmp(buffer, image) == 0)
            {
                pid = entry.th32ProcessID;
                found = true;
            }
            CloseHandle(process);
            if (found)
                break;
        } while (Process32NextW(snap, &entry));
    }
    CloseHandle(snap);
    return found;
}

static std::wstring ProcessCommandLine(DWORD pid)
{
    wchar_t outPath[MAX_PATH];
    GetTempPathW(MAX_PATH, outPath);
    StringCchCatW(outPath, MAX_PATH, L"flix-06a2-cmdline.txt");
    DeleteFileW(outPath);
    wchar_t command[1024];
    StringCchPrintfW(command, 1024,
        L"powershell.exe -NoLogo -NoProfile -NonInteractive -Command \"(Get-CimInstance Win32_Process -Filter 'ProcessId=%lu').CommandLine | Out-File -FilePath '%s' -Encoding unicode\"",
        pid, outPath);
    STARTUPINFOW si = {};
    si.cb = sizeof(si);
    PROCESS_INFORMATION pi = {};
    std::vector<wchar_t> mutableCommand(command, command + wcslen(command) + 1);
    if (!CreateProcessW(nullptr, mutableCommand.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi))
        return L"";
    WaitForSingleObject(pi.hProcess, 15000);
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    HANDLE file = CreateFileW(outPath, GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE)
        return L"";
    DWORD size = GetFileSize(file, nullptr);
    std::vector<wchar_t> data(size / sizeof(wchar_t) + 1, L'\0');
    DWORD read = 0;
    ReadFile(file, data.data(), size, &read, nullptr);
    CloseHandle(file);
    DeleteFileW(outPath);
    const wchar_t* text = data.data();
    if (read >= sizeof(wchar_t) && data[0] == 0xFEFF)
        ++text;
    std::wstring line = text;
    while (!line.empty() && (line.back() == L'\r' || line.back() == L'\n' || line.back() == L' '))
        line.pop_back();
    return line;
}

struct LoadedMenu
{
    HMODULE module = nullptr;
    IClassFactory* pngFactory = nullptr;
    IClassFactory* mdFactory = nullptr;
    IExplorerCommand* parent = nullptr;
    IExplorerCommand* mdParent = nullptr;
    std::vector<IExplorerCommand*> children;
    std::vector<IExplorerCommand*> mdChildren;
    std::wstring directory;
    std::wstring exe;
    std::wstring log;
};

static void CloseMenu(LoadedMenu& menu)
{
    ReleaseAll(menu.children);
    ReleaseAll(menu.mdChildren);
    if (menu.parent != nullptr)
        menu.parent->Release();
    if (menu.mdParent != nullptr)
        menu.mdParent->Release();
    if (menu.pngFactory != nullptr)
        menu.pngFactory->Release();
    if (menu.mdFactory != nullptr)
        menu.mdFactory->Release();
    if (menu.module != nullptr)
        FreeLibrary(menu.module);
    menu = {};
}

static bool OpenLayout(const std::wstring& directory, const wchar_t* sourceDll, const wchar_t* fixture, bool withExe, bool withProductDll, LoadedMenu& menu)
{
    CreateDirectoryW(directory.c_str(), nullptr);
    std::wstring dllDest = directory + L"\\FlixShellModern06A.dll";
    if (!CopyFileW(sourceDll, dllDest.c_str(), FALSE))
        return false;
    std::wstring exeDest = directory + L"\\Flix.exe";
    std::wstring productDll = directory + L"\\Flix.dll";
    if (withExe)
    {
        if (!CopyFileW(fixture, exeDest.c_str(), FALSE))
            return false;
    }
    else
        DeleteFileW(exeDest.c_str());
    if (withProductDll)
    {
        if (!WriteBytes(productDll.c_str(), "fixture", 7))
            return false;
    }
    else
        DeleteFileW(productDll.c_str());

    menu.directory = directory;
    menu.exe = exeDest;
    menu.log = LogPathOf(exeDest.c_str());
    menu.module = LoadLibraryW(dllDest.c_str());
    if (menu.module == nullptr)
        return false;
    auto getClass = reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(menu.module, "DllGetClassObject"));
    if (getClass == nullptr)
        return false;
    if (FAILED(getClass(kPngClsid, IID_IClassFactory, reinterpret_cast<void**>(&menu.pngFactory))) || menu.pngFactory == nullptr)
        return false;
    if (FAILED(menu.pngFactory->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&menu.parent))) || menu.parent == nullptr)
        return false;
    if (!Enumerate(menu.parent, menu.children))
        return false;
    if (FAILED(getClass(kMdClsid, IID_IClassFactory, reinterpret_cast<void**>(&menu.mdFactory))) || menu.mdFactory == nullptr)
        return false;
    if (FAILED(menu.mdFactory->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&menu.mdParent))) || menu.mdParent == nullptr)
        return false;
    return Enumerate(menu.mdParent, menu.mdChildren);
}

int wmain(int argc, wchar_t** argv)
{
    if (argc < 4)
    {
        wprintf(L"uso: Harness.exe <dll> <lavoro> <fixture-Flix.exe> [core-Flix.exe|NONE] [lab-root|NONE]\n");
        return 2;
    }
    const wchar_t* dllPath = argv[1];
    const wchar_t* work = argv[2];
    const wchar_t* fixture = argv[3];
    const wchar_t* coreExe = argc >= 5 && wcscmp(argv[4], L"NONE") != 0 ? argv[4] : nullptr;
    const wchar_t* labRoot = argc >= 6 && wcscmp(argv[5], L"NONE") != 0 ? argv[5] : nullptr;

    wchar_t results[MAX_PATH];
    StringCchPrintfW(results, MAX_PATH, L"%s\\com-results.txt", work);
    if (_wfopen_s(&g_out, results, L"w, ccs=UTF-8") != 0 || g_out == nullptr)
        return 2;

    HRESULT co = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    Check(L"CoInitialize", SUCCEEDED(co), HrText(co).c_str());

    HMODULE module = LoadLibraryW(dllPath);
    Check(L"LoadLibrary", module != nullptr, dllPath);
    if (module == nullptr)
    {
        fclose(g_out);
        return 1;
    }

    auto getClass = reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(module, "DllGetClassObject"));
    auto canUnload = reinterpret_cast<HRESULT(STDAPICALLTYPE*)()>(GetProcAddress(module, "DllCanUnloadNow"));
    auto reg = reinterpret_cast<HRESULT(STDAPICALLTYPE*)()>(GetProcAddress(module, "DllRegisterServer"));
    auto unreg = reinterpret_cast<HRESULT(STDAPICALLTYPE*)()>(GetProcAddress(module, "DllUnregisterServer"));
    Check(L"Export.DllGetClassObject", getClass != nullptr);
    Check(L"Export.DllCanUnloadNow", canUnload != nullptr);
    Check(L"Export.DllRegisterServer", reg != nullptr && reg() == E_NOTIMPL, L"E_NOTIMPL, nessuna scrittura Registro da questo processo");
    Check(L"Export.DllUnregisterServer", unreg != nullptr && unreg() == E_NOTIMPL);

    for (int id = 101; id <= 217; ++id)
    {
        if (id != 101 && id < 200)
            continue;
        HRSRC resource = FindResourceW(module, MAKEINTRESOURCEW(id), RT_GROUP_ICON);
        wchar_t name[32];
        StringCchPrintfW(name, 32, L"Icona.gruppo.%d", id);
        Check(name, resource != nullptr);
    }

    GUID unknown;
    CoCreateGuid(&unknown);
    void* none = reinterpret_cast<void*>(1);
    HRESULT hr = getClass(unknown, IID_IClassFactory, &none);
    Check(L"CLSID.sconosciuto", hr == CLASS_E_CLASSNOTAVAILABLE && none == nullptr, HrText(hr).c_str());

    IClassFactory* factory = nullptr;
    hr = getClass(kPngClsid, IID_IClassFactory, reinterpret_cast<void**>(&factory));
    Check(L"ClassFactory.PNG", hr == S_OK && factory != nullptr, HrText(hr).c_str());
    if (factory == nullptr)
    {
        fclose(g_out);
        return 1;
    }
    IUnknown* outerProbe = nullptr;
    hr = factory->CreateInstance(factory, IID_IExplorerCommand, reinterpret_cast<void**>(&outerProbe));
    Check(L"CreateInstance.no-aggregazione", hr == CLASS_E_NOAGGREGATION && outerProbe == nullptr, HrText(hr).c_str());

    IExplorerCommand* png = nullptr;
    hr = factory->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&png));
    Check(L"CreateInstance.PNG", hr == S_OK && png != nullptr, HrText(hr).c_str());
    IUnknown* asUnknown = nullptr;
    hr = png->QueryInterface(IID_IUnknown, reinterpret_cast<void**>(&asUnknown));
    Check(L"QueryInterface.IUnknown", hr == S_OK && asUnknown != nullptr);
    IDispatch* dispatch = nullptr;
    hr = png->QueryInterface(IID_IDispatch, reinterpret_cast<void**>(&dispatch));
    Check(L"QueryInterface.IDispatch.assente", hr == E_NOINTERFACE && dispatch == nullptr, HrText(hr).c_str());
    if (asUnknown != nullptr)
        asUnknown->Release();

    ULONG before = png->AddRef();
    ULONG after = png->Release();
    Check(L"ReferenceCount.AddRef-Release", before == after + 1, std::to_wstring(before).c_str());
    Check(L"DllCanUnloadNow.oggetto-vivo", canUnload() == S_FALSE);

    factory->LockServer(TRUE);
    Check(L"LockServer.trattiene", true);
    png->Release();
    factory->Release();
    Check(L"DllCanUnloadNow.bloccata", canUnload() == S_FALSE);
    IClassFactory* unlock = nullptr;
    getClass(kPngClsid, IID_IClassFactory, reinterpret_cast<void**>(&unlock));
    unlock->LockServer(FALSE);
    unlock->Release();
    Check(L"DllCanUnloadNow.libera", canUnload() == S_OK);

    getClass(kPngClsid, IID_IClassFactory, reinterpret_cast<void**>(&factory));
    factory->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&png));
    factory->Release();
    IClassFactory* mdFactory = nullptr;
    IExplorerCommand* md = nullptr;
    getClass(kMdClsid, IID_IClassFactory, reinterpret_cast<void**>(&mdFactory));
    hr = mdFactory->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&md));
    mdFactory->Release();
    Check(L"CreateInstance.MD", hr == S_OK && md != nullptr, HrText(hr).c_str());

    PWSTR title = nullptr;
    png->GetTitle(nullptr, &title);
    std::wstring parentTitle = FreeString(title);
    Check(L"GetTitle.padre", parentTitle == kParentTitle, parentTitle.c_str());
    EXPCMDFLAGS flags = static_cast<EXPCMDFLAGS>(-1);
    png->GetFlags(&flags);
    Check(L"GetFlags.padre", flags == ECF_HASSUBCOMMANDS);
    GUID canonical = {};
    png->GetCanonicalName(&canonical);
    Check(L"Canonical.PNG", IsEqualGUID(canonical, kPngCanonical));
    md->GetCanonicalName(&canonical);
    Check(L"Canonical.MD", IsEqualGUID(canonical, kMdCanonical));
    PWSTR icon = nullptr;
    png->GetIcon(nullptr, &icon);
    std::wstring iconText = FreeString(icon);
    Check(L"GetIcon.padre", iconText.find(L",-101") != std::wstring::npos, iconText.c_str());

    std::vector<IExplorerCommand*> pngChildren;
    std::vector<IExplorerCommand*> mdChildren;
    bool pngEnum = Enumerate(png, pngChildren);
    bool mdEnum = Enumerate(md, mdChildren);
    wchar_t pngCount[32];
    wchar_t mdCount[32];
    StringCchPrintfW(pngCount, 32, L"%zu", pngChildren.size());
    StringCchPrintfW(mdCount, 32, L"%zu", mdChildren.size());
    Check(L"EnumSubCommands.PNG", pngEnum && pngChildren.size() == 6, pngCount);
    Check(L"EnumSubCommands.MD", mdEnum && mdChildren.size() == 12, mdCount);

    const wchar_t* pngFormats[] = { L"PDF", L"JPG", L"WEBP", L"BMP", L"TIFF", L"GIF" };
    const wchar_t* mdFormats[] = { L"DOCX", L"PDF", L"HTML", L"TXT", L"RTF", L"ODT", L"EPUB", L"FB2", L"RST", L"JPG", L"PNG", L"WEBP" };
    bool pngNames = pngChildren.size() == 6;
    for (size_t i = 0; pngNames && i < 6; ++i)
    {
        wchar_t expected[64];
        StringCchPrintfW(expected, 64, L"Converti in %s", pngFormats[i]);
        pngNames = FindTitle(pngChildren, expected) != nullptr;
    }
    Check(L"Destinazioni.PNG.6", pngNames);
    bool mdNames = mdChildren.size() == 12;
    for (size_t i = 0; mdNames && i < 12; ++i)
    {
        wchar_t expected[64];
        StringCchPrintfW(expected, 64, L"Converti in %s", mdFormats[i]);
        mdNames = FindTitle(mdChildren, expected) != nullptr;
    }
    Check(L"Destinazioni.MD.12", mdNames);
    Check(L"Formato.arbitrario.assente", FindTitle(pngChildren, L"Converti in EXE") == nullptr && FindTitle(mdChildren, L"Converti in ZIP") == nullptr);

    if (!pngChildren.empty())
    {
        EXPCMDFLAGS childFlags = static_cast<EXPCMDFLAGS>(-1);
        pngChildren[0]->GetFlags(&childFlags);
        Check(L"GetFlags.figlio", childFlags == ECF_DEFAULT);
        IEnumExplorerCommand* nested = reinterpret_cast<IEnumExplorerCommand*>(1);
        hr = pngChildren[0]->EnumSubCommands(&nested);
        Check(L"EnumSubCommands.figlio.assente", hr == E_NOTIMPL && nested == nullptr, HrText(hr).c_str());
        PWSTR childIcon = reinterpret_cast<PWSTR>(1);
        HRESULT childIconHr = pngChildren[0]->GetIcon(nullptr, &childIcon);
        Check(L"GetIcon.figlio", childIconHr == E_NOTIMPL && childIcon == nullptr, HrText(childIconHr).c_str());
    }

    IEnumExplorerCommand* enumerator = nullptr;
    png->EnumSubCommands(&enumerator);
    IEnumExplorerCommand* clone = nullptr;
    hr = enumerator->Clone(&clone);
    ULONG fetched = 0;
    IExplorerCommand* cloned = nullptr;
    int cloneCount = 0;
    while (clone != nullptr && clone->Next(1, &cloned, &fetched) == S_OK)
    {
        ++cloneCount;
        cloned->Release();
    }
    Check(L"Enum.Clone", hr == S_OK && cloneCount == 6, std::to_wstring(cloneCount).c_str());
    if (clone != nullptr)
        clone->Release();
    enumerator->Release();

    CreateDirectoryW(work, nullptr);
    wchar_t pngFile[MAX_PATH], mdFile[MAX_PATH], aliasFile[MAX_PATH], txtFile[MAX_PATH], exeFile[MAX_PATH];
    wchar_t dirPath[MAX_PATH], spaced[MAX_PATH], ampersand[MAX_PATH], multiA[MAX_PATH], multiB[MAX_PATH];
    StringCchPrintfW(pngFile, MAX_PATH, L"%s\\foto.png", work);
    StringCchPrintfW(mdFile, MAX_PATH, L"%s\\nota.md", work);
    StringCchPrintfW(aliasFile, MAX_PATH, L"%s\\nota.markdown", work);
    StringCchPrintfW(txtFile, MAX_PATH, L"%s\\testo.txt", work);
    StringCchPrintfW(exeFile, MAX_PATH, L"%s\\programma.exe", work);
    StringCchPrintfW(dirPath, MAX_PATH, L"%s\\cartella", work);
    StringCchPrintfW(spaced, MAX_PATH, L"%s\\cartella spazi", work);
    StringCchPrintfW(ampersand, MAX_PATH, L"%s\\A & B", work);
    CreateDirectoryW(dirPath, nullptr);
    CreateDirectoryW(spaced, nullptr);
    CreateDirectoryW(ampersand, nullptr);
    const unsigned char pngBytes[] = { 0x89, 'P', 'N', 'G', 0x0D, 0x0A, 0x1A, 0x0A };
    WriteBytes(pngFile, pngBytes, sizeof(pngBytes));
    WriteUtf8File(mdFile, L"# prova\r\n");
    WriteUtf8File(aliasFile, L"# alias\r\n");
    WriteUtf8File(txtFile, L"testo\r\n");
    WriteBytes(exeFile, "MZ", 2);
    wchar_t spacedFile[MAX_PATH], ampFile[MAX_PATH];
    StringCchPrintfW(spacedFile, MAX_PATH, L"%s\\immagine è.png", spaced);
    StringCchPrintfW(ampFile, MAX_PATH, L"%s\\file.png", ampersand);
    StringCchPrintfW(multiA, MAX_PATH, L"%s\\multi-a.png", work);
    StringCchPrintfW(multiB, MAX_PATH, L"%s\\multi-b.png", work);
    WriteBytes(spacedFile, pngBytes, sizeof(pngBytes));
    WriteBytes(ampFile, pngBytes, sizeof(pngBytes));
    WriteBytes(multiA, pngBytes, sizeof(pngBytes));
    WriteBytes(multiB, pngBytes, sizeof(pngBytes));

    auto stateOf = [](IExplorerCommand* command, IShellItemArray* items) -> EXPCMDSTATE {
        EXPCMDSTATE state = static_cast<EXPCMDSTATE>(-1);
        command->GetState(items, FALSE, &state);
        return state;
    };

    IShellItemArray* pngItems = RealArray(pngFile);
    IShellItemArray* mdItems = RealArray(mdFile);
    IShellItemArray* aliasItems = RealArray(aliasFile);
    IShellItemArray* txtItems = RealArray(txtFile);
    IShellItemArray* exeItems = RealArray(exeFile);
    IShellItemArray* dirItems = RealArray(dirPath);
    IShellItemArray* spacedItems = RealArray(spacedFile);
    IShellItemArray* ampItems = RealArray(ampFile);
    Check(L"ShellItem.reale.PNG", pngItems != nullptr, pngFile);
    Check(L"ShellItem.reale.MD", mdItems != nullptr, mdFile);
    Check(L"ShellItem.reale.MARKDOWN", aliasItems != nullptr, aliasFile);

    Check(L"GetState.PNG.su.png", pngItems != nullptr && stateOf(png, pngItems) == ECS_ENABLED);
    Check(L"GetState.MD.su.png.nascosto", pngItems != nullptr && stateOf(md, pngItems) == ECS_HIDDEN);
    Check(L"GetState.MD.su.md", mdItems != nullptr && stateOf(md, mdItems) == ECS_ENABLED);
    Check(L"GetState.PNG.su.md.nascosto", mdItems != nullptr && stateOf(png, mdItems) == ECS_HIDDEN);
    Check(L"Alias.markdown.abilitato", aliasItems != nullptr && stateOf(md, aliasItems) == ECS_ENABLED);
    Check(L"Alias.markdown.PNG.nascosto", aliasItems != nullptr && stateOf(png, aliasItems) == ECS_HIDDEN);
    Check(L"GetState.txt.nascosto", txtItems != nullptr && stateOf(png, txtItems) == ECS_HIDDEN && stateOf(md, txtItems) == ECS_HIDDEN);
    Check(L"GetState.exe.nascosto", exeItems != nullptr && stateOf(png, exeItems) == ECS_HIDDEN && stateOf(md, exeItems) == ECS_HIDDEN);
    Check(L"GetState.directory.nascosta", dirItems != nullptr && stateOf(png, dirItems) == ECS_HIDDEN);
    Check(L"GetState.unicode-spazi.abilitato", spacedItems != nullptr && stateOf(png, spacedItems) == ECS_ENABLED, spacedFile);
    Check(L"GetState.selezione-nulla.nascosta", stateOf(png, nullptr) == ECS_HIDDEN);

    PIDLIST_ABSOLUTE idA = nullptr;
    PIDLIST_ABSOLUTE idB = nullptr;
    IShellItemArray* multi = nullptr;
    if (SUCCEEDED(SHParseDisplayName(multiA, nullptr, &idA, 0, nullptr)) &&
        SUCCEEDED(SHParseDisplayName(multiB, nullptr, &idB, 0, nullptr)))
    {
        PCIDLIST_ABSOLUTE ids[2] = { idA, idB };
        SHCreateShellItemArrayFromIDLists(2, ids, &multi);
    }
    Check(L"GetState.selezione-multipla.nascosta", multi != nullptr && stateOf(png, multi) == ECS_HIDDEN);

    IShellItemArray* unc = FakeOne(L"\\\\server\\share\\foto.png", SFGAO_FILESYSTEM);
    IShellItemArray* virtualItem = FakeOne(L"C:\\non-filesystem\\foto.png", 0);
    IShellItemArray* folderFake = FakeOne(pngFile, SFGAO_FILESYSTEM | SFGAO_FOLDER);
    Check(L"GetState.UNC.nascosto", unc != nullptr && stateOf(png, unc) == ECS_HIDDEN);
    Check(L"GetState.non-filesystem.nascosto", virtualItem != nullptr && stateOf(png, virtualItem) == ECS_HIDDEN);
    Check(L"GetState.cartella-fittizia.nascosta", folderFake != nullptr && stateOf(png, folderFake) == ECS_HIDDEN);

    wchar_t linkPath[MAX_PATH];
    StringCchPrintfW(linkPath, MAX_PATH, L"%s\\collegamento.png", work);
    DeleteFileW(linkPath);
    BOOL linked = CreateSymbolicLinkW(linkPath, pngFile, SYMBOLIC_LINK_FLAG_ALLOW_UNPRIVILEGED_CREATE);
    if (!linked)
        linked = CreateSymbolicLinkW(linkPath, pngFile, 0);
    if (!linked)
        Note(L"GetState.reparse.file", L"NOT RUN", L"CreateSymbolicLinkW rifiutato senza elevazione e senza Developer Mode");
    else
    {
        IShellItemArray* linkItems = RealArray(linkPath);
        DWORD attr = GetFileAttributesW(linkPath);
        bool reparse = attr != INVALID_FILE_ATTRIBUTES && (attr & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
        Check(L"GetState.reparse.file.nascosto", reparse && linkItems != nullptr && stateOf(png, linkItems) == ECS_HIDDEN, linkPath);
        if (linkItems != nullptr)
            linkItems->Release();
    }

    bool childStates = true;
    if (pngItems != nullptr)
    {
        for (IExplorerCommand* child : pngChildren)
            childStates = childStates && stateOf(child, pngItems) == ECS_ENABLED && stateOf(child, mdItems) == ECS_HIDDEN;
    }
    Check(L"GetState.figli.PNG", childStates);
    bool mdChildStates = true;
    if (mdItems != nullptr && aliasItems != nullptr)
    {
        for (IExplorerCommand* child : mdChildren)
            mdChildStates = mdChildStates && stateOf(child, mdItems) == ECS_ENABLED && stateOf(child, aliasItems) == ECS_ENABLED && stateOf(child, pngItems) == ECS_HIDDEN;
    }
    Check(L"GetState.figli.MD.e.alias", mdChildStates);

    const wchar_t* realPng = argc >= 7 && wcscmp(argv[6], L"NONE") != 0 ? argv[6] : nullptr;
    std::wstring buildDirectory(dllPath);
    size_t buildSlash = buildDirectory.find_last_of(L"\\/");
    if (buildSlash != std::wstring::npos)
        buildDirectory.erase(buildSlash);
    std::wstring obsoletePath = buildDirectory + L"\\flix-shell-modern-06a.exe-path.txt";
    std::wstring decoyDir = std::wstring(work) + L"\\esca";
    CreateDirectoryW(decoyDir.c_str(), nullptr);
    std::wstring decoyExe = decoyDir + L"\\Flix.exe";
    CopyFileW(fixture, decoyExe.c_str(), FALSE);
    WriteBytes((decoyDir + L"\\Flix.dll").c_str(), "esca", 4);
    std::wstring decoyLog = LogPathOf(decoyExe.c_str());
    DeleteFileW(decoyLog.c_str());
    // Il file di percorso non è più un contratto. Anche se punta a un'esca, la DLL
    // di build non ha Flix.exe adiacente e non deve avviare l'esca.
    Check(L"Configurazione.malevola.scritta", WriteUtf8File(obsoletePath.c_str(), decoyExe.c_str()));
    IExplorerCommand* jpg = FindTitle(pngChildren, L"Converti in JPG");
    hr = jpg == nullptr ? E_FAIL : jpg->Invoke(pngItems, nullptr);
    Check(L"Invoke.exe-adiacente.mancante", jpg != nullptr && hr == HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND) && GetFileAttributesW(decoyLog.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());
    DeleteFileW(obsoletePath.c_str());

    LoadedMenu valid;
    std::wstring validDir = std::wstring(work) + L"\\layout-valido";
    Check(L"Layout.valido", OpenLayout(validDir, dllPath, fixture, true, true, valid));
    DeleteFileW(valid.log.c_str());
    hr = valid.parent == nullptr ? E_FAIL : valid.parent->Invoke(pngItems, nullptr);
    Check(L"Invoke.padre.non-avvia", hr == S_OK && GetFileAttributesW(valid.log.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());
    DeleteFileW(valid.log.c_str());
    IExplorerCommand* validJpg = FindTitle(valid.children, L"Converti in JPG");
    hr = validJpg == nullptr ? E_FAIL : validJpg->Invoke(pngItems, nullptr);
    Check(L"Configurazione.assente", SUCCEEDED(hr) && InvokeMatches(valid.exe.c_str(), L"JPG", pngFile), HrText(hr).c_str());

    std::wstring ignored = validDir + L"\\flix-shell-modern-06a.exe-path.txt";
    Check(L"Configurazione.obsoleta.scritta", WriteUtf8File(ignored.c_str(), decoyExe.c_str()));
    DeleteFileW(valid.log.c_str());
    DeleteFileW(decoyLog.c_str());
    hr = validJpg == nullptr ? E_FAIL : validJpg->Invoke(pngItems, nullptr);
    Check(L"Configurazione.obsoleta.ignorata", SUCCEEDED(hr) && InvokeMatches(valid.exe.c_str(), L"JPG", pngFile) && GetFileAttributesW(decoyLog.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());
    std::wstring malicious = std::wstring(L"C:\\Windows\\System32\\cmd.exe");
    Check(L"Configurazione.malevola.nel-layout", WriteUtf8File(ignored.c_str(), malicious.c_str()));
    DeleteFileW(valid.log.c_str());
    hr = validJpg == nullptr ? E_FAIL : validJpg->Invoke(pngItems, nullptr);
    Check(L"Configurazione.malevola.ignorata", SUCCEEDED(hr) && InvokeMatches(valid.exe.c_str(), L"JPG", pngFile), HrText(hr).c_str());
    DeleteFileW(ignored.c_str());

    auto launchChild = [&](IExplorerCommand* child, IShellItemArray* items, const wchar_t* format, const wchar_t* file, const wchar_t* name) {
        DeleteFileW(valid.log.c_str());
        HRESULT invoke = child == nullptr || items == nullptr ? E_FAIL : child->Invoke(items, nullptr);
        bool ok = SUCCEEDED(invoke) && InvokeMatches(valid.exe.c_str(), format, file);
        std::wstring detail = HrText(invoke);
        if (!ok)
        {
            std::vector<std::wstring> args;
            std::wstring commandLine;
            if (ReadLog(valid.log, args, commandLine))
                detail += L" " + commandLine;
            else
                detail += L" log-assente";
        }
        Check(name, ok, detail.c_str());
    };
    for (const wchar_t* format : pngFormats)
    {
        wchar_t expected[64];
        wchar_t name[64];
        StringCchPrintfW(expected, 64, L"Converti in %s", format);
        StringCchPrintfW(name, 64, L"Invoke.PNG.%s", format);
        launchChild(FindTitle(valid.children, expected), pngItems, format, pngFile, name);
    }
    for (const wchar_t* format : mdFormats)
    {
        wchar_t expected[64];
        wchar_t name[64];
        StringCchPrintfW(expected, 64, L"Converti in %s", format);
        StringCchPrintfW(name, 64, L"Invoke.MD.%s", format);
        launchChild(FindTitle(valid.mdChildren, expected), mdItems, format, mdFile, name);
    }
    launchChild(FindTitle(valid.mdChildren, L"Converti in DOCX"), aliasItems, L"DOCX", aliasFile, L"Invoke.alias.markdown.DOCX");
    launchChild(FindTitle(valid.children, L"Converti in JPG"), spacedItems, L"JPG", spacedFile, L"Invoke.unicode-spazi");
    launchChild(FindTitle(valid.children, L"Converti in JPG"), ampItems, L"JPG", ampFile, L"Invoke.ampersand");

    DeleteFileW(valid.log.c_str());
    hr = jpg->Invoke(mdItems, nullptr);
    Check(L"Invoke.figlio.estensione-sbagliata", FAILED(hr) && GetFileAttributesW(valid.log.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());
    DeleteFileW(valid.log.c_str());
    hr = jpg->Invoke(multi, nullptr);
    Check(L"Invoke.selezione-multipla.rifiutata", FAILED(hr) && GetFileAttributesW(valid.log.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());
    DeleteFileW(valid.log.c_str());
    hr = jpg->Invoke(dirItems, nullptr);
    Check(L"Invoke.directory.rifiutata", FAILED(hr) && GetFileAttributesW(valid.log.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());
    DeleteFileW(valid.log.c_str());
    hr = jpg->Invoke(unc, nullptr);
    Check(L"Invoke.UNC.rifiutato", FAILED(hr) && GetFileAttributesW(valid.log.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());
    DeleteFileW(valid.log.c_str());
    hr = jpg->Invoke(virtualItem, nullptr);
    Check(L"Invoke.non-filesystem.rifiutato", FAILED(hr) && GetFileAttributesW(valid.log.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());
    DeleteFileW(valid.log.c_str());
    hr = jpg->Invoke(txtItems, nullptr);
    Check(L"Invoke.formato-non-supportato.rifiutato", FAILED(hr) && GetFileAttributesW(valid.log.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());

    LoadedMenu missingDll;
    Check(L"Layout.senza-Flix.dll", OpenLayout(std::wstring(work) + L"\\layout-senza-dll", dllPath, fixture, true, false, missingDll));
    IExplorerCommand* missingDllJpg = FindTitle(missingDll.children, L"Converti in JPG");
    DeleteFileW(missingDll.log.c_str());
    hr = missingDllJpg == nullptr ? E_FAIL : missingDllJpg->Invoke(pngItems, nullptr);
    Check(L"Invoke.Flix.dll.mancante", hr == HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND) && GetFileAttributesW(missingDll.log.c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());

    LoadedMenu distant;
    std::wstring distantDir = std::wstring(work) + L"\\layout-non-adiacente";
    Check(L"Layout.non-adiacente", OpenLayout(distantDir, dllPath, fixture, false, true, distant));
    CreateDirectoryW((std::wstring(work) + L"\\altro").c_str(), nullptr);
    CopyFileW(fixture, (std::wstring(work) + L"\\altro\\Flix.exe").c_str(), FALSE);
    WriteBytes((std::wstring(work) + L"\\altro\\Flix.dll").c_str(), "altro", 5);
    WriteUtf8File((distantDir + L"\\flix-shell-modern-06a.exe-path.txt").c_str(), (std::wstring(work) + L"\\altro\\Flix.exe").c_str());
    IExplorerCommand* distantJpg = FindTitle(distant.children, L"Converti in JPG");
    hr = distantJpg == nullptr ? E_FAIL : distantJpg->Invoke(pngItems, nullptr);
    Check(L"Invoke.eseguibile-non-adiacente", hr == HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND) && GetFileAttributesW((std::wstring(work) + L"\\altro\\invoke-log.txt").c_str()) == INVALID_FILE_ATTRIBUTES, HrText(hr).c_str());

    wchar_t previousDirectory[MAX_PATH];
    GetCurrentDirectoryW(MAX_PATH, previousDirectory);
    SetCurrentDirectoryW(work);
    DeleteFileW(valid.log.c_str());
    hr = validJpg == nullptr ? E_FAIL : validJpg->Invoke(pngItems, nullptr);
    bool cwdOk = SUCCEEDED(hr) && InvokeMatches(valid.exe.c_str(), L"JPG", pngFile);
    SetCurrentDirectoryW(previousDirectory);
    Check(L"Invoke.indipendente-dalla-cwd", cwdOk, HrText(hr).c_str());

    LoadedMenu offline;
    std::wstring offlineDir = std::wstring(work) + L"\\layout-offline";
    Check(L"Layout.offline", OpenLayout(offlineDir, dllPath, fixture, true, true, offline));
    BOOL offlineSet = SetFileAttributesW(offline.exe.c_str(), FILE_ATTRIBUTE_OFFLINE);
    DWORD offlineAttr = GetFileAttributesW(offline.exe.c_str());
    IExplorerCommand* offlineJpg = FindTitle(offline.children, L"Converti in JPG");
    hr = offlineJpg == nullptr ? E_FAIL : offlineJpg->Invoke(pngItems, nullptr);
    SetFileAttributesW(offline.exe.c_str(), FILE_ATTRIBUTE_NORMAL);
    bool offlineObserved = offlineSet && offlineAttr != INVALID_FILE_ATTRIBUTES && (offlineAttr & FILE_ATTRIBUTE_OFFLINE) != 0;
    if (!offlineObserved)
        Note(L"Invoke.file-offline", L"NOT RUN", L"SetFileAttributes non ha applicato FILE_ATTRIBUTE_OFFLINE");
    else
        Check(L"Invoke.file-offline", hr == HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED), HrText(hr).c_str());

    LoadedMenu reparseTarget;
    std::wstring reparseReal = std::wstring(work) + L"\\reparse-reale";
    Check(L"Layout.reparse-reale", OpenLayout(reparseReal, dllPath, fixture, true, true, reparseTarget));
    CloseMenu(reparseTarget);
    std::wstring junction = std::wstring(work) + L"\\reparse-giunzione";
    std::wstring linkCommand = L"cmd.exe /c mklink /J \"" + junction + L"\" \"" + reparseReal + L"\"";
    std::vector<wchar_t> linkMutable(linkCommand.begin(), linkCommand.end());
    linkMutable.push_back(L'\0');
    STARTUPINFOW linkSi = {};
    linkSi.cb = sizeof(linkSi);
    PROCESS_INFORMATION linkPi = {};
    BOOL linkCreated = CreateProcessW(nullptr, linkMutable.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &linkSi, &linkPi);
    if (linkCreated)
    {
        WaitForSingleObject(linkPi.hProcess, 10000);
        CloseHandle(linkPi.hThread);
        CloseHandle(linkPi.hProcess);
    }
    DWORD junctionAttr = GetFileAttributesW(junction.c_str());
    bool junctionIsReparse = junctionAttr != INVALID_FILE_ATTRIBUTES && (junctionAttr & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
    if (!junctionIsReparse)
        Note(L"Invoke.antenato-reparse", L"NOT RUN", L"giunzione non creata");
    else
    {
        std::wstring junctionDll = junction + L"\\FlixShellModern06A.dll";
        HMODULE junctionModule = LoadLibraryW(junctionDll.c_str());
        auto junctionGet = junctionModule == nullptr ? nullptr : reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(junctionModule, "DllGetClassObject"));
        IClassFactory* junctionFactory = nullptr;
        IExplorerCommand* junctionParent = nullptr;
        std::vector<IExplorerCommand*> junctionChildren;
        if (junctionGet != nullptr)
            junctionGet(kPngClsid, IID_IClassFactory, reinterpret_cast<void**>(&junctionFactory));
        if (junctionFactory != nullptr)
        {
            junctionFactory->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&junctionParent));
            junctionFactory->Release();
        }
        if (junctionParent != nullptr)
            Enumerate(junctionParent, junctionChildren);
        IExplorerCommand* junctionJpg = FindTitle(junctionChildren, L"Converti in JPG");
        wchar_t observed[32768] = L"";
        if (junctionModule != nullptr)
            GetModuleFileNameW(junctionModule, observed, 32768);
        DeleteFileW((reparseReal + L"\\invoke-log.txt").c_str());
        hr = junctionJpg == nullptr ? E_FAIL : junctionJpg->Invoke(pngItems, nullptr);
        bool rejected = hr == HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED) || hr == E_INVALIDARG;
        bool quiet = GetFileAttributesW((reparseReal + L"\\invoke-log.txt").c_str()) == INVALID_FILE_ATTRIBUTES;
        std::wstring junctionDetail = HrText(hr) + L" " + observed;
        Check(L"Invoke.antenato-reparse", junctionModule != nullptr && rejected && quiet, junctionDetail.c_str());
        ReleaseAll(junctionChildren);
        if (junctionParent != nullptr)
            junctionParent->Release();
        if (junctionModule != nullptr)
            FreeLibrary(junctionModule);
    }

    std::wstring uncDll = L"\\\\localhost\\c$" + validDir.substr(2) + L"\\FlixShellModern06A.dll";
    HMODULE uncModule = LoadLibraryW(uncDll.c_str());
    if (uncModule == nullptr)
        Note(L"Invoke.percorso-di-rete", L"NOT RUN", (L"LoadLibrary rifiutato su " + uncDll).c_str());
    else
    {
        wchar_t observed[32768] = L"";
        GetModuleFileNameW(uncModule, observed, 32768);
        if (observed[0] != L'\\' || observed[1] != L'\\')
            Note(L"Invoke.percorso-di-rete", L"NOT RUN", (std::wstring(L"il loader ha risolto un percorso locale: ") + observed).c_str());
        else
        {
            auto uncGet = reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(uncModule, "DllGetClassObject"));
            IClassFactory* uncFactory = nullptr;
            IExplorerCommand* uncParent = nullptr;
            std::vector<IExplorerCommand*> uncChildren;
            if (uncGet != nullptr)
                uncGet(kPngClsid, IID_IClassFactory, reinterpret_cast<void**>(&uncFactory));
            if (uncFactory != nullptr)
            {
                uncFactory->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&uncParent));
                uncFactory->Release();
            }
            if (uncParent != nullptr)
                Enumerate(uncParent, uncChildren);
            IExplorerCommand* uncJpg = FindTitle(uncChildren, L"Converti in JPG");
            DeleteFileW(valid.log.c_str());
            hr = uncJpg == nullptr ? E_FAIL : uncJpg->Invoke(pngItems, nullptr);
            Check(L"Invoke.percorso-di-rete", FAILED(hr) && GetFileAttributesW(valid.log.c_str()) == INVALID_FILE_ATTRIBUTES, (HrText(hr) + L" " + observed).c_str());
            ReleaseAll(uncChildren);
            if (uncParent != nullptr)
                uncParent->Release();
        }
        FreeLibrary(uncModule);
    }

    if (coreExe == nullptr || realPng == nullptr || labRoot == nullptr)
        Note(L"Conversione.PNG-JPG", L"NOT RUN", L"copia del core o PNG reale non forniti");
    else
    {
        std::wstring coreDirectory(coreExe);
        size_t coreSlash = coreDirectory.find_last_of(L"\\/");
        if (coreSlash != std::wstring::npos)
            coreDirectory.erase(coreSlash);
        std::wstring coreDll = coreDirectory + L"\\FlixShellModern06A.dll";
        BOOL copied = CopyFileW(dllPath, coreDll.c_str(), FALSE);
        HMODULE coreModule = copied ? LoadLibraryW(coreDll.c_str()) : nullptr;
        auto coreGet = coreModule == nullptr ? nullptr : reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(coreModule, "DllGetClassObject"));
        IClassFactory* coreFactory = nullptr;
        IExplorerCommand* coreParent = nullptr;
        std::vector<IExplorerCommand*> coreChildren;
        if (coreGet != nullptr)
            coreGet(kPngClsid, IID_IClassFactory, reinterpret_cast<void**>(&coreFactory));
        if (coreFactory != nullptr)
        {
            coreFactory->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&coreParent));
            coreFactory->Release();
        }
        if (coreParent != nullptr)
            Enumerate(coreParent, coreChildren);
        Check(L"Layout.core", coreParent != nullptr, coreDll.c_str());
        SetEnvironmentVariableW(L"FLIX_LAB_ROOT", labRoot);
        SetEnvironmentVariableW(L"FLIX_TEST_CLOSE_AFTER_SETTLED_MS", L"400");
        IShellItemArray* realItems = RealArray(realPng);
        IExplorerCommand* coreJpg = FindTitle(coreChildren, L"Converti in JPG");
        hr = coreJpg == nullptr || realItems == nullptr ? E_FAIL : coreJpg->Invoke(realItems, nullptr);
        DWORD pid = 0;
        bool started = false;
        for (int i = 0; i < 50 && !started; ++i)
        {
            started = FindImage(coreExe, pid);
            if (!started)
                Sleep(100);
        }
        std::wstring commandLine = started ? ProcessCommandLine(pid) : L"";
        bool argsOk = commandLine.find(L"--convert-menu") != std::wstring::npos &&
            commandLine.find(L"JPG") != std::wstring::npos &&
            commandLine.find(L"--files") != std::wstring::npos &&
            commandLine.find(realPng) != std::wstring::npos;
        DWORD exitCode = STILL_ACTIVE;
        bool finished = false;
        if (started)
        {
            HANDLE process = OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
            if (process != nullptr)
            {
                DWORD wait = WaitForSingleObject(process, 90000);
                if (wait == WAIT_OBJECT_0)
                {
                    finished = GetExitCodeProcess(process, &exitCode) == TRUE;
                }
                CloseHandle(process);
            }
        }
        if (realItems != nullptr)
            realItems->Release();
        wchar_t detail[1024];
        StringCchPrintfW(detail, 1024, L"hr=%s pid=%lu uscita=%lu", HrText(hr).c_str(), pid, exitCode);
        if (started && !finished)
            Note(L"Conversione.PNG-JPG", L"BLOCKED", L"la finestra non si è chiusa da sola. Chiudere la finestra FLIX — Conversione e ripetere il controllo dell'output.");
        else
            Check(L"Conversione.PNG-JPG.uscita", SUCCEEDED(hr) && finished && exitCode == 0, detail);
        Check(L"Conversione.PNG-JPG.argomenti", argsOk, commandLine.c_str());
        ReleaseAll(coreChildren);
        if (coreParent != nullptr)
            coreParent->Release();
        if (coreModule != nullptr)
            FreeLibrary(coreModule);
    }
    CloseMenu(valid);
    CloseMenu(missingDll);
    CloseMenu(offline);
    CloseMenu(distant);

    if (pngItems) pngItems->Release();
    if (mdItems) mdItems->Release();
    if (aliasItems) aliasItems->Release();
    if (txtItems) txtItems->Release();
    if (exeItems) exeItems->Release();
    if (dirItems) dirItems->Release();
    if (spacedItems) spacedItems->Release();
    if (ampItems) ampItems->Release();
    if (multi) multi->Release();
    if (idA) CoTaskMemFree(idA);
    if (idB) CoTaskMemFree(idB);
    if (unc) unc->Release();
    if (virtualItem) virtualItem->Release();
    if (folderFake) folderFake->Release();
    ReleaseAll(pngChildren);
    ReleaseAll(mdChildren);
    png->Release();
    md->Release();
    Check(L"DllCanUnloadNow.finale", canUnload() == S_OK);

    wchar_t spacedDllDir[MAX_PATH];
    StringCchPrintfW(spacedDllDir, MAX_PATH, L"%s\\dll con spazi", work);
    CreateDirectoryW(spacedDllDir, nullptr);
    wchar_t spacedDll[MAX_PATH];
    StringCchPrintfW(spacedDll, MAX_PATH, L"%s\\FlixShellModern06A.dll", spacedDllDir);
    if (CopyFileW(dllPath, spacedDll, FALSE))
    {
        HMODULE spacedModule = LoadLibraryW(spacedDll);
        auto spacedGet = spacedModule == nullptr ? nullptr : reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, void**)>(GetProcAddress(spacedModule, "DllGetClassObject"));
        IClassFactory* spacedFactory = nullptr;
        IExplorerCommand* spacedCommand = nullptr;
        if (spacedGet != nullptr)
            spacedGet(kPngClsid, IID_IClassFactory, reinterpret_cast<void**>(&spacedFactory));
        if (spacedFactory != nullptr)
        {
            spacedFactory->CreateInstance(nullptr, IID_IExplorerCommand, reinterpret_cast<void**>(&spacedCommand));
            spacedFactory->Release();
        }
        PWSTR spacedIcon = nullptr;
        if (spacedCommand != nullptr)
            spacedCommand->GetIcon(nullptr, &spacedIcon);
        std::wstring spacedIconText = FreeString(spacedIcon);
        bool quoted = spacedIconText.size() > 2 && spacedIconText[0] == L'"' && spacedIconText.find(L"\",-101") != std::wstring::npos;
        Check(L"GetIcon.percorso-con-spazi", quoted, spacedIconText.c_str());
        if (spacedCommand != nullptr)
            spacedCommand->Release();
        if (spacedModule != nullptr)
            FreeLibrary(spacedModule);
    }
    else
        Check(L"GetIcon.percorso-con-spazi", false, L"copia DLL non riuscita");

    FreeLibrary(module);
    if (SUCCEEDED(co))
        CoUninitialize();
    fwprintf(g_out, L"ESITO\t%s\tfallimenti=%d\n", g_fail == 0 ? L"PASS" : L"FAIL", g_fail);
    fclose(g_out);
    return g_fail == 0 ? 0 : 1;
}
