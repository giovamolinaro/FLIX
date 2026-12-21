#include "Module.h"
#include "Catalog.generated.h"

#include <new>

class ClassFactory final : public IClassFactory
{
public:
    explicit ClassFactory(const ExtensionBinding* binding) : binding_(binding)
    {
        ObjectCreated();
    }

    ~ClassFactory()
    {
        ObjectDestroyed();
    }

    IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override
    {
        if (ppv == nullptr)
            return E_POINTER;
        *ppv = nullptr;
        if (riid == IID_IUnknown || riid == IID_IClassFactory)
        {
            *ppv = static_cast<IClassFactory*>(this);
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

    IFACEMETHODIMP CreateInstance(IUnknown* outer, REFIID riid, void** ppv) override;
    IFACEMETHODIMP LockServer(BOOL lock) override
    {
        if (lock)
            InterlockedIncrement(&g_locks);
        else
            InterlockedDecrement(&g_locks);
        return S_OK;
    }

private:
    const ExtensionBinding* binding_;
    volatile LONG refs_ = 1;
};

HRESULT CreateParentCommand(const ExtensionBinding* binding, REFIID riid, void** ppv);

IFACEMETHODIMP ClassFactory::CreateInstance(IUnknown* outer, REFIID riid, void** ppv)
{
    if (ppv == nullptr)
        return E_POINTER;
    *ppv = nullptr;
    if (outer != nullptr)
        return CLASS_E_NOAGGREGATION;
    if (binding_ == nullptr)
        return E_POINTER;
    return CreateParentCommand(binding_, riid, ppv);
}

static bool SameGuid(REFGUID a, REFGUID b)
{
    return a.Data1 == b.Data1
        && a.Data2 == b.Data2
        && a.Data3 == b.Data3
        && a.Data4[0] == b.Data4[0]
        && a.Data4[1] == b.Data4[1]
        && a.Data4[2] == b.Data4[2]
        && a.Data4[3] == b.Data4[3]
        && a.Data4[4] == b.Data4[4]
        && a.Data4[5] == b.Data4[5]
        && a.Data4[6] == b.Data4[6]
        && a.Data4[7] == b.Data4[7];
}

extern "C" HRESULT STDAPICALLTYPE DllGetClassObject(REFCLSID rclsid, REFIID riid, void** ppv)
{
    if (ppv == nullptr)
        return E_POINTER;
    *ppv = nullptr;
    const ExtensionBinding* match = nullptr;
    for (int i = 0; i < kExtensionBindingCount; ++i)
    {
        if (SameGuid(rclsid, kExtensionBindings[i].Clsid))
        {
            match = &kExtensionBindings[i];
            break;
        }
    }
    if (match == nullptr)
        return CLASS_E_CLASSNOTAVAILABLE;

    ClassFactory* factory = new (std::nothrow) ClassFactory(match);
    if (factory == nullptr)
        return E_OUTOFMEMORY;
    HRESULT hr = factory->QueryInterface(riid, ppv);
    factory->Release();
    return hr;
}

extern "C" HRESULT STDAPICALLTYPE DllCanUnloadNow()
{
    return (g_objects == 0 && g_locks == 0) ? S_OK : S_FALSE;
}

extern "C" HRESULT STDAPICALLTYPE DllRegisterServer()
{
    // Registrazione dichiarativa nel manifest. regsvr32 non deve scrivere nel Registro.
    return E_NOTIMPL;
}

extern "C" HRESULT STDAPICALLTYPE DllUnregisterServer()
{
    return E_NOTIMPL;
}