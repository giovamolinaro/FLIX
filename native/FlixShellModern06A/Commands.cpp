#include "Module.h"
#include "Launch.h"
#include "Catalog.generated.h"

#include <shlobj.h>
#include <shlwapi.h>
#include <strsafe.h>
#include <new>

#include <string>
#include <vector>

namespace
{
    class CommandEnum final : public IEnumExplorerCommand
    {
    public:
        CommandEnum()
        {
            ObjectCreated();
        }

        ~CommandEnum()
        {
            for (IExplorerCommand* command : items_)
            {
                if (command != nullptr)
                    command->Release();
            }
            ObjectDestroyed();
        }

        HRESULT Adopt(std::vector<IExplorerCommand*>& items)
        {
            items_ = items;
            items.clear();
            index_ = 0;
            return S_OK;
        }

        IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
        {
            if (ppv == nullptr)
                return E_POINTER;
            *ppv = nullptr;
            if (riid == IID_IUnknown || riid == IID_IEnumExplorerCommand)
            {
                *ppv = static_cast<IEnumExplorerCommand*>(this);
                AddRef();
                return S_OK;
            }
            return E_NOINTERFACE;
        }

        IFACEMETHODIMP_(ULONG) AddRef() override
        {
            return static_cast<ULONG>(InterlockedIncrement(&refs_));
        }

        IFACEMETHODIMP_(ULONG) Release() override
        {
            ULONG n = static_cast<ULONG>(InterlockedDecrement(&refs_));
            if (n == 0)
                delete this;
            return n;
        }

        IFACEMETHODIMP Next(ULONG celt, IExplorerCommand** commands, ULONG* fetched) override
        {
            if (commands == nullptr)
                return E_POINTER;
            ULONG produced = 0;
            while (produced < celt && index_ < items_.size())
            {
                commands[produced] = items_[index_];
                commands[produced]->AddRef();
                ++index_;
                ++produced;
            }
            if (fetched != nullptr)
                *fetched = produced;
            return produced == celt ? S_OK : S_FALSE;
        }

        IFACEMETHODIMP Skip(ULONG celt) override
        {
            if (celt > items_.size() - index_)
            {
                index_ = static_cast<ULONG>(items_.size());
                return S_FALSE;
            }
            index_ += celt;
            return S_OK;
        }

        IFACEMETHODIMP Reset() override
        {
            index_ = 0;
            return S_OK;
        }

        IFACEMETHODIMP Clone(IEnumExplorerCommand** ppEnum) override
        {
            if (ppEnum == nullptr)
                return E_POINTER;
            *ppEnum = nullptr;
            CommandEnum* copy = new (std::nothrow) CommandEnum();
            if (copy == nullptr)
                return E_OUTOFMEMORY;
            copy->items_.reserve(items_.size());
            for (IExplorerCommand* command : items_)
            {
                command->AddRef();
                copy->items_.push_back(command);
            }
            copy->index_ = index_;
            *ppEnum = copy;
            return S_OK;
        }

    private:
        std::vector<IExplorerCommand*> items_;
        ULONG index_ = 0;
        volatile LONG refs_ = 1;
    };

    struct Selection
    {
        std::wstring Path;
        std::wstring Extension;
    };

    HRESULT Dup(const wchar_t* value, PWSTR* out)
    {
        if (out == nullptr)
            return E_POINTER;
        *out = nullptr;
        return SHStrDupW(value, out);
    }

    HRESULT IconLocation(int resourceId, PWSTR* icon)
    {
        wchar_t modulePath[32768];
        DWORD n = GetModuleFileNameW(g_module, modulePath, 32768);
        if (n == 0 || n >= 32767)
            return HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER);
        wchar_t formatted[32768];
        HRESULT hr;
        if (wcschr(modulePath, L' ') != nullptr)
            hr = StringCchPrintfW(formatted, 32768, L"\"%s\",-%d", modulePath, resourceId);
        else
            hr = StringCchPrintfW(formatted, 32768, L"%s,-%d", modulePath, resourceId);
        if (FAILED(hr))
            return hr;
        return Dup(formatted, icon);
    }

    bool IsNetworkPath(const std::wstring& path)
    {
        if (path.size() >= 2 && path[0] == L'\\' && path[1] == L'\\')
            return true;
        int drive = PathGetDriveNumberW(path.c_str());
        if (drive < 0)
            return true;
        wchar_t root[4] = { static_cast<wchar_t>(L'A' + drive), L':', L'\\', L'\0' };
        UINT type = GetDriveTypeW(root);
        return type == DRIVE_REMOTE || type == DRIVE_NO_ROOT_DIR || type == DRIVE_UNKNOWN;
    }

    HRESULT ReadSingleFile(IShellItemArray* items, Selection& selection)
    {
        if (items == nullptr)
            return E_INVALIDARG;
        DWORD count = 0;
        HRESULT hr = items->GetCount(&count);
        if (FAILED(hr))
            return hr;
        if (count != 1)
            return E_INVALIDARG;

        IShellItem* item = nullptr;
        hr = items->GetItemAt(0, &item);
        if (FAILED(hr))
            return hr;

        SFGAOF attr = 0;
        hr = item->GetAttributes(SFGAO_FILESYSTEM | SFGAO_FOLDER, &attr);
        if (FAILED(hr) || (attr & SFGAO_FILESYSTEM) == 0 || (attr & SFGAO_FOLDER) != 0)
        {
            item->Release();
            return E_INVALIDARG;
        }

        PWSTR name = nullptr;
        hr = item->GetDisplayName(SIGDN_FILESYSPATH, &name);
        item->Release();
        if (FAILED(hr) || name == nullptr)
            return E_INVALIDARG;

        selection.Path = name;
        CoTaskMemFree(name);
        if (PathIsRelativeW(selection.Path.c_str()) || IsNetworkPath(selection.Path))
            return E_INVALIDARG;

        HRESULT pathHr = ValidateSourceFile(selection.Path.c_str(), true);
        if (FAILED(pathHr))
            return pathHr;

        const wchar_t* ext = PathFindExtensionW(selection.Path.c_str());
        if (ext == nullptr || !PocExtensionAccepted(ext))
            return E_INVALIDARG;
        selection.Extension = ext;
        return S_OK;
    }

    HRESULT CreateChild(const ShellCommand& spec, REFIID riid, void** ppv);
}

class ChildCommand final : public IExplorerCommand
{
public:
    explicit ChildCommand(const ShellCommand& spec) : spec_(spec)
    {
        ObjectCreated();
    }

    ~ChildCommand()
    {
        ObjectDestroyed();
    }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (ppv == nullptr)
            return E_POINTER;
        *ppv = nullptr;
        if (riid == IID_IUnknown || riid == IID_IExplorerCommand)
        {
            *ppv = static_cast<IExplorerCommand*>(this);
            AddRef();
            return S_OK;
        }
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override
    {
        return static_cast<ULONG>(InterlockedIncrement(&refs_));
    }

    IFACEMETHODIMP_(ULONG) Release() override
    {
        ULONG n = static_cast<ULONG>(InterlockedDecrement(&refs_));
        if (n == 0)
            delete this;
        return n;
    }

    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* title) override
    {
        return Dup(spec_.Title, title);
    }

    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override
    {
        if (icon == nullptr)
            return E_POINTER;
        *icon = nullptr;
        return E_NOTIMPL;
    }

    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tip) override
    {
        return Dup(spec_.ToolTip, tip);
    }

    IFACEMETHODIMP GetCanonicalName(GUID* name) override
    {
        if (name == nullptr)
            return E_POINTER;
        *name = spec_.Canonical;
        return S_OK;
    }

    bool Matches(const std::wstring& extension) const
    {
        if (_wcsicmp(extension.c_str(), spec_.Extension) == 0)
            return true;
        return spec_.AlsoAccept != nullptr && spec_.AlsoAccept[0] != L'\0' &&
            _wcsicmp(extension.c_str(), spec_.AlsoAccept) == 0;
    }

    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        if (state == nullptr)
            return E_POINTER;
        Selection selection;
        *state = SUCCEEDED(ReadSingleFile(items, selection)) && Matches(selection.Extension)
            ? ECS_ENABLED
            : ECS_HIDDEN;
        return S_OK;
    }

    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        Selection selection;
        HRESULT hr = ReadSingleFile(items, selection);
        if (FAILED(hr) || !Matches(selection.Extension))
            return FAILED(hr) ? hr : E_INVALIDARG;
        return LaunchFlix(spec_.Extension, spec_.Format, selection.Path.c_str());
    }

    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        if (flags == nullptr)
            return E_POINTER;
        *flags = ECF_DEFAULT;
        return S_OK;
    }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override
    {
        if (commands == nullptr)
            return E_POINTER;
        *commands = nullptr;
        return E_NOTIMPL;
    }

private:
    const ShellCommand& spec_;
    volatile LONG refs_ = 1;
};

class ParentCommand final : public IExplorerCommand
{
public:
    explicit ParentCommand(const ExtensionBinding* binding) : binding_(binding)
    {
        ObjectCreated();
    }

    ~ParentCommand()
    {
        ObjectDestroyed();
    }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (ppv == nullptr)
            return E_POINTER;
        *ppv = nullptr;
        if (riid == IID_IUnknown || riid == IID_IExplorerCommand)
        {
            *ppv = static_cast<IExplorerCommand*>(this);
            AddRef();
            return S_OK;
        }
        return E_NOINTERFACE;
    }

    IFACEMETHODIMP_(ULONG) AddRef() override
    {
        return static_cast<ULONG>(InterlockedIncrement(&refs_));
    }

    IFACEMETHODIMP_(ULONG) Release() override
    {
        ULONG n = static_cast<ULONG>(InterlockedDecrement(&refs_));
        if (n == 0)
            delete this;
        return n;
    }

    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* title) override
    {
        return Dup(kParentTitle, title);
    }

    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override
    {
        return IconLocation(kParentIconId, icon);
    }

    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tip) override
    {
        return Dup(kParentToolTip, tip);
    }

    IFACEMETHODIMP GetCanonicalName(GUID* name) override
    {
        if (name == nullptr)
            return E_POINTER;
        if (binding_ == nullptr)
            return E_POINTER;
        *name = binding_->ParentCanonical;
        return S_OK;
    }

    bool Matches(const std::wstring& extension) const
    {
        if (binding_ == nullptr)
            return false;
        if (_wcsicmp(extension.c_str(), binding_->Filter) == 0)
            return true;
        return binding_->AlsoAccept != nullptr && binding_->AlsoAccept[0] != L'\0' &&
            _wcsicmp(extension.c_str(), binding_->AlsoAccept) == 0;
    }

    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        if (state == nullptr)
            return E_POINTER;
        Selection selection;
        *state = SUCCEEDED(ReadSingleFile(items, selection)) && Matches(selection.Extension)
            ? ECS_ENABLED
            : ECS_HIDDEN;
        return S_OK;
    }

    IFACEMETHODIMP Invoke(IShellItemArray*, IBindCtx*) override
    {
        // PARENT_DOES_NOT_LAUNCH
        return S_OK;
    }

    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override
    {
        if (flags == nullptr)
            return E_POINTER;
        *flags = ECF_HASSUBCOMMANDS;
        return S_OK;
    }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override
    {
        if (commands == nullptr)
            return E_POINTER;
        *commands = nullptr;

        if (binding_ == nullptr)
            return E_POINTER;
        std::vector<IExplorerCommand*> children;
        try
        {
            for (int i = 0; i < kShellCommandCount; ++i)
            {
                if (_wcsicmp(kShellCommands[i].Extension, binding_->Filter) != 0)
                    continue;
                void* pv = nullptr;
                HRESULT hr = CreateChild(kShellCommands[i], IID_IExplorerCommand, &pv);
                if (FAILED(hr))
                {
                    for (IExplorerCommand* command : children)
                        command->Release();
                    return hr;
                }
                children.push_back(static_cast<IExplorerCommand*>(pv));
            }
        }
        catch (const std::bad_alloc&)
        {
            for (IExplorerCommand* command : children)
                command->Release();
            return E_OUTOFMEMORY;
        }

        CommandEnum* enumerator = new (std::nothrow) CommandEnum();
        if (enumerator == nullptr)
        {
            for (IExplorerCommand* command : children)
                command->Release();
            return E_OUTOFMEMORY;
        }
        enumerator->Adopt(children);
        *commands = enumerator;
        return S_OK;
    }

private:
    const ExtensionBinding* binding_;
    volatile LONG refs_ = 1;
};

namespace
{
    HRESULT CreateChild(const ShellCommand& spec, REFIID riid, void** ppv)
    {
        if (ppv == nullptr)
            return E_POINTER;
        *ppv = nullptr;
        ChildCommand* command = new (std::nothrow) ChildCommand(spec);
        if (command == nullptr)
            return E_OUTOFMEMORY;
        HRESULT hr = command->QueryInterface(riid, ppv);
        command->Release();
        return hr;
    }
}

HRESULT CreateParentCommand(const ExtensionBinding* binding, REFIID riid, void** ppv)
{
    if (ppv == nullptr)
        return E_POINTER;
    *ppv = nullptr;
    if (binding == nullptr)
        return E_POINTER;
    ParentCommand* command = new (std::nothrow) ParentCommand(binding);
    if (command == nullptr)
        return E_OUTOFMEMORY;
    HRESULT hr = command->QueryInterface(riid, ppv);
    command->Release();
    return hr;
}
