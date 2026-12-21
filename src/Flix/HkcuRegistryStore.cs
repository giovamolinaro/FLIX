using System.IO;
using Microsoft.Win32;

namespace Flix;

internal sealed class HkcuRegistryStore : IRegistryStore
{
    readonly RegistryView view;

    internal HkcuRegistryStore() : this(RegistryView.Registry64) { }

    internal HkcuRegistryStore(RegistryView view)
    {
        this.view = view;
    }

    RegistryKey OpenBase() => RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view);

    public bool KeyExists(string path)
    {
        using var baseKey = OpenBase();
        using var key = baseKey.OpenSubKey(path);
        return key != null;
    }

    public string? Read(string path, string name)
    {
        using var baseKey = OpenBase();
        using var key = baseKey.OpenSubKey(path);
        return key?.GetValue(name) as string;
    }

    public IReadOnlyList<string> SubKeys(string path)
    {
        using var baseKey = OpenBase();
        using var key = baseKey.OpenSubKey(path);
        return key?.GetSubKeyNames() ?? [];
    }

    public IReadOnlyList<string> ValueNames(string path)
    {
        using var baseKey = OpenBase();
        using var key = baseKey.OpenSubKey(path);
        return key?.GetValueNames() ?? [];
    }

    public void Write(string path, string name, string data)
    {
        using var baseKey = OpenBase();
        using var key = baseKey.CreateSubKey(path);
        key.SetValue(name, data, RegistryValueKind.String);
    }

    public void EnsureKey(string path)
    {
        using var baseKey = OpenBase();
        using var key = baseKey.CreateSubKey(path) ?? throw new IOException("Chiave non creabile: " + path);
    }

    public void DeleteKey(string path)
    {
        if (SubKeys(path).Count > 0) throw new IOException("La chiave ha sottochiavi non rimosse.");
        using var baseKey = OpenBase();
        baseKey.DeleteSubKey(path, false);
    }

    public void DeleteValue(string path, string name)
    {
        using var baseKey = OpenBase();
        using var key = baseKey.OpenSubKey(path, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}