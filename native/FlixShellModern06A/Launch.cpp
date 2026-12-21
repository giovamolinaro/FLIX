#include "Launch.h"
#include "Module.h"
#include "Catalog.generated.h"

#include <shlwapi.h>
#include <strsafe.h>

#include <string>
#include <vector>

#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "ole32.lib")

namespace
{
    bool EqualsIgnoreCase(const wchar_t* a, const wchar_t* b)
    {
        return _wcsicmp(a, b) == 0;
    }

    bool IsAllowListedFormat(const wchar_t* extension, const wchar_t* format)
    {
        if (extension == nullptr || format == nullptr)
            return false;
        size_t n = wcslen(format);
        if (n < 1 || n > 8)
            return false;
        for (size_t i = 0; i < n; ++i)
        {
            wchar_t c = format[i];
            if (!((c >= L'0' && c <= L'9') || (c >= L'A' && c <= L'Z')))
                return false;
        }
        for (int i = 0; i < kShellCommandCount; ++i)
        {
            if (EqualsIgnoreCase(kShellCommands[i].Extension, extension) &&
                wcscmp(kShellCommands[i].Format, format) == 0)
                return true;
        }
        return false;
    }

    void AppendSlashes(std::wstring& out, int count)
    {
        out.append(static_cast<size_t>(count), L'\\');
    }

    // Stesse regole di QuoteArg nell'esportatore, verificate là con CommandLineToArgvW.
    // La parità di questo sorgente non è dimostrata finché il binario non viene compilato.
    std::wstring QuoteArg(const std::wstring& arg, bool forceQuotes)
    {
        bool must = forceQuotes || arg.empty();
        if (!must)
        {
            for (wchar_t c : arg)
            {
                if (c == L'"' || c == L' ' || c == L'\t' || c == L'\n' || c == L'\r' || c == L'\v' || c == L'\f')
                {
                    must = true;
                    break;
                }
            }
        }
        if (!must)
            return arg;

        std::wstring out;
        out.push_back(L'"');
        int slashes = 0;
        for (wchar_t c : arg)
        {
            if (c == L'\\')
            {
                ++slashes;
                continue;
            }
            if (c == L'"')
            {
                AppendSlashes(out, slashes * 2 + 1);
                out.push_back(L'"');
                slashes = 0;
                continue;
            }
            if (slashes > 0)
            {
                AppendSlashes(out, slashes);
                slashes = 0;
            }
            out.push_back(c);
        }
        if (slashes > 0)
            AppendSlashes(out, slashes * 2);
        out.push_back(L'"');
        return out;
    }

    HRESULT ModuleFile(std::wstring& path)
    {
        wchar_t modulePath[32768];
        DWORD n = GetModuleFileNameW(g_module, modulePath, 32768);
        if (n == 0 || n >= 32767)
            return HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER);
        path.assign(modulePath, n);
        return S_OK;
    }

    HRESULT ParentDirectory(const std::wstring& path, std::wstring& directory)
    {
        size_t slash = path.find_last_of(L"\\/");
        if (slash == std::wstring::npos || slash == 0)
            return E_FAIL;
        directory.assign(path, 0, slash);
        return S_OK;
    }

    // Controllo del solo componente finale. Si usa dopo la camminata, quando gli antenati sono già conformi.
    HRESULT RejectBlockedFile(const std::wstring& path)
    {
        DWORD attr = GetFileAttributesW(path.c_str());
        if (attr == INVALID_FILE_ATTRIBUTES)
            return HRESULT_FROM_WIN32(GetLastError());
        if ((attr & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT | FILE_ATTRIBUTE_OFFLINE)) != 0)
            return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
        return S_OK;
    }

    class UniqueHandle
    {
    public:
        UniqueHandle() = default;
        ~UniqueHandle() { Reset(nullptr); }
        UniqueHandle(const UniqueHandle&) = delete;
        UniqueHandle& operator=(const UniqueHandle&) = delete;
        UniqueHandle(UniqueHandle&& other) noexcept : value_(other.value_) { other.value_ = nullptr; }
        UniqueHandle& operator=(UniqueHandle&& other) noexcept
        {
            if (this != &other)
            {
                Reset(other.value_);
                other.value_ = nullptr;
            }
            return *this;
        }
        void Reset(HANDLE handle)
        {
            if (value_ != nullptr && value_ != INVALID_HANDLE_VALUE)
                CloseHandle(value_);
            value_ = handle;
        }
        HANDLE get() const { return value_; }
    private:
        HANDLE value_ = nullptr;
    };

    bool IsDeviceSegment(const std::wstring& segment)
    {
        auto match = [](const std::wstring& name)
        {
            static const wchar_t* names[] = {
                L"CON", L"PRN", L"AUX", L"NUL",
                L"COM1", L"COM2", L"COM3", L"COM4", L"COM5", L"COM6", L"COM7", L"COM8", L"COM9",
                L"LPT1", L"LPT2", L"LPT3", L"LPT4", L"LPT5", L"LPT6", L"LPT7", L"LPT8", L"LPT9"
            };
            for (const wchar_t* candidate : names)
            {
                if (_wcsicmp(name.c_str(), candidate) == 0)
                    return true;
            }
            return false;
        };
        if (match(segment))
            return true;
        size_t dot = segment.find(L'.');
        if (dot == std::wstring::npos || dot == 0)
            return false;
        return match(segment.substr(0, dot));
    }

    // Validazione lessicale, senza toccare il filesystem. La forma \\?\ è solo interna.
    HRESULT NormalizeLexical(const wchar_t* input, std::wstring& normalized)
    {
        if (input == nullptr || input[0] == L'\0')
            return E_INVALIDARG;
        std::wstring text = input;
        for (wchar_t& c : text)
        {
            if (c == L'/')
                c = L'\\';
        }
        if (text.size() >= 2 && text[0] == L'\\' && text[1] == L'\\')
            return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
        if (text.rfind(L"\\??\\", 0) == 0)
            return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
        bool drive = text.size() >= 3 && text[1] == L':' && text[2] == L'\\' &&
            ((text[0] >= L'A' && text[0] <= L'Z') || (text[0] >= L'a' && text[0] <= L'z'));
        if (!drive || text.back() == L'\\')
            return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
        if (text.find(L':', 2) != std::wstring::npos)
            return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
        std::wstring rest = text.substr(3);
        size_t start = 0;
        while (start <= rest.size())
        {
            size_t slash = rest.find(L'\\', start);
            std::wstring segment = rest.substr(start, slash == std::wstring::npos ? std::wstring::npos : slash - start);
            if (segment.empty() || segment == L"." || segment == L".." || IsDeviceSegment(segment))
                return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
            if (slash == std::wstring::npos)
                break;
            start = slash + 1;
        }
        wchar_t root[4] = { text[0], L':', L'\\', L'\0' };
        UINT driveType = GetDriveTypeW(root);
        if (driveType == DRIVE_REMOTE || driveType == DRIVE_NO_ROOT_DIR || driveType == DRIVE_UNKNOWN)
            return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
        normalized = std::move(text);
        return S_OK;
    }

    std::wstring OpenName(const std::wstring& path)
    {
        if (path.size() >= MAX_PATH)
            return L"\\\\?\\" + path;
        return path;
    }

    // Directory: FILE_READ_ATTRIBUTES | FILE_LIST_DIRECTORY, condivisione lettura/scrittura, senza FILE_SHARE_DELETE.
    // File sorgente ordinario: GENERIC_READ e sola FILE_SHARE_READ. L'handle vive solo nella verifica e si chiude prima del ritorno.
    // Eseguibile e DLL del layout restano con lettura e scrittura condivise.
    HRESULT OpenComponent(const std::wstring& path, bool directory, bool protectOrdinarySource, UniqueHandle& out)
    {
        DWORD access = directory ? (FILE_READ_ATTRIBUTES | FILE_LIST_DIRECTORY) : GENERIC_READ;
        DWORD flags = FILE_FLAG_OPEN_REPARSE_POINT;
        if (directory)
            flags |= FILE_FLAG_BACKUP_SEMANTICS;
        else
            flags |= FILE_ATTRIBUTE_NORMAL;
        DWORD share = directory || !protectOrdinarySource ? (FILE_SHARE_READ | FILE_SHARE_WRITE) : FILE_SHARE_READ;
        HANDLE raw = CreateFileW(OpenName(path).c_str(), access, share, nullptr, OPEN_EXISTING, flags, nullptr);
        if (raw == INVALID_HANDLE_VALUE)
            return HRESULT_FROM_WIN32(GetLastError());
        out.Reset(raw);
        return S_OK;
    }

    HRESULT InspectComponent(HANDLE handle, bool expectDirectory)
    {
        FILE_ATTRIBUTE_TAG_INFO tag = {};
        if (!GetFileInformationByHandleEx(handle, FileAttributeTagInfo, &tag, sizeof(tag)))
            return HRESULT_FROM_WIN32(GetLastError());
        FILE_ID_INFO identity = {};
        if (!GetFileInformationByHandleEx(handle, FileIdInfo, &identity, sizeof(identity)))
            return HRESULT_FROM_WIN32(GetLastError());
        if (identity.VolumeSerialNumber == 0 && identity.FileId.Identifier[0] == 0)
        {
            // L'identità nulla resta una lettura riuscita: non è da sola un rifiuto.
        }
        if ((tag.FileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0 || tag.ReparseTag != 0)
            return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
        if ((tag.FileAttributes & FILE_ATTRIBUTE_OFFLINE) != 0)
            return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
        bool isDirectory = (tag.FileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
        if (isDirectory != expectDirectory)
            return HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED);
        return S_OK;
    }

    HRESULT WalkFromRoot(const std::wstring& path, bool finalIsFile, bool protectOrdinarySource)
    {
        std::wstring root = path.substr(0, 3);
        UniqueHandle rootHandle;
        HRESULT hr = OpenComponent(root, true, false, rootHandle);
        if (FAILED(hr))
            return hr;
        hr = InspectComponent(rootHandle.get(), true);
        if (FAILED(hr))
            return hr;

        std::wstring rest = path.substr(3);
        std::wstring current = root;
        size_t start = 0;
        std::vector<UniqueHandle> held;
        held.push_back(std::move(rootHandle));
        while (start <= rest.size())
        {
            size_t slash = rest.find(L'\\', start);
            bool last = slash == std::wstring::npos;
            std::wstring segment = rest.substr(start, last ? std::wstring::npos : slash - start);
            current = current.back() == L'\\' ? current + segment : current + L"\\" + segment;
            bool asDirectory = !last || !finalIsFile;
            UniqueHandle handle;
            hr = OpenComponent(current, asDirectory, protectOrdinarySource, handle);
            if (FAILED(hr))
                return hr;
            hr = InspectComponent(handle.get(), asDirectory);
            if (FAILED(hr))
                return hr;
            held.push_back(std::move(handle));
            if (last && finalIsFile)
                return RejectBlockedFile(current);
            if (last)
                return S_OK;
            start = slash + 1;
        }
        return E_FAIL;
    }

    // Flix.exe è solo il file adiacente alla DLL caricata. Nessun file di
    // percorso, nessuna variabile, nessun Registro e nessuna ricerca nel PATH.
    HRESULT ResolveSiblingExe(std::wstring& exePath)
    {
        std::wstring modulePath;
        HRESULT hr = ModuleFile(modulePath);
        if (FAILED(hr))
            return hr;
        hr = ValidateSourceFile(modulePath.c_str());
        if (FAILED(hr))
            return hr;
        std::wstring directory;
        hr = ParentDirectory(modulePath, directory);
        if (FAILED(hr))
            return hr;
        if (PathIsRelativeW(directory.c_str()) || PathIsUNCW(directory.c_str()))
            return E_INVALIDARG;

        exePath = directory + L"\\Flix.exe";
        const wchar_t* fileName = PathFindFileNameW(exePath.c_str());
        if (fileName == nullptr || _wcsicmp(fileName, L"Flix.exe") != 0)
            return E_INVALIDARG;
        hr = ValidateSourceFile(exePath.c_str());
        if (FAILED(hr))
            return hr;
        return ValidateSourceFile((directory + L"\\Flix.dll").c_str());
    }
}

HRESULT ValidateSourceFile(const wchar_t* filePath, bool protectOrdinarySource)
{
    std::wstring normalized;
    HRESULT hr = NormalizeLexical(filePath, normalized);
    if (FAILED(hr))
        return hr;
    return WalkFromRoot(normalized, true, protectOrdinarySource);
}

bool PocExtensionAccepted(const wchar_t* extension)
{
    if (extension == nullptr || extension[0] == L'\0')
        return false;
    for (int i = 0; i < kExtensionBindingCount; ++i)
    {
        if (EqualsIgnoreCase(kExtensionBindings[i].Filter, extension))
            return true;
        if (kExtensionBindings[i].AlsoAccept != nullptr && kExtensionBindings[i].AlsoAccept[0] != L'\0' &&
            EqualsIgnoreCase(kExtensionBindings[i].AlsoAccept, extension))
            return true;
    }
    return false;
}

HRESULT LaunchFlix(const wchar_t* extension, const wchar_t* format, const wchar_t* filePath)
{
    if (!IsAllowListedFormat(extension, format))
        return E_INVALIDARG;
    if (filePath == nullptr || PathIsRelativeW(filePath) || PathIsUNCW(filePath))
        return E_INVALIDARG;

    std::wstring exe;
    HRESULT hr = ResolveSiblingExe(exe);
    if (FAILED(hr))
        return hr;

    std::wstring command = QuoteArg(exe, true);
    command += L" --convert-menu ";
    command += format;
    command += L" --files ";
    command += QuoteArg(filePath, true);
    if (command.size() > 32766)
        return E_INVALIDARG;

    std::vector<wchar_t> mutableCommand(command.begin(), command.end());
    mutableCommand.push_back(L'\0');

    std::wstring workDir;
    hr = ParentDirectory(exe, workDir);
    if (FAILED(hr))
        return hr;

    hr = ValidateSourceFile(filePath, true);
    if (FAILED(hr))
        return hr;
    hr = ValidateSourceFile(exe.c_str());
    if (FAILED(hr))
        return hr;

    STARTUPINFOW si = {};
    si.cb = sizeof(si);
    PROCESS_INFORMATION pi = {};
    BOOL created = CreateProcessW(
        exe.c_str(),
        mutableCommand.data(),
        nullptr,
        nullptr,
        FALSE,
        0,
        nullptr,
        workDir.c_str(),
        &si,
        &pi);
    if (!created)
        return HRESULT_FROM_WIN32(GetLastError());

    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    return S_OK;
}
