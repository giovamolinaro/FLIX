using System.IO;
using Microsoft.Win32;

namespace Flix;

internal static class UninstallRegistrySnapshotIo
{
    internal const string KindString = "Sz";
    internal const string KindExpandSz = "ExpandSz";
    internal const string KindDWord = "DWord";

    internal static void CaptureKey(IRegistryStore registry, string key, List<InstallerTransaction.RegistryValueSnapshot> target)
    {
        foreach (string name in registry.ValueNames(key))
        {
            if (!TryRead(registry, key, name, out InstallerTransaction.RegistryValueSnapshot? snapshot) || snapshot == null)
                throw new IOException("Valore registry non acquisibile per snapshot: " + name);
            ValidateSnapshotValue(snapshot);
            target.Add(snapshot);
        }
    }

    internal static void ValidateSnapshotEntries(IReadOnlyList<InstallerTransaction.RegistryValueSnapshot>? values)
    {
        if (values == null)
            throw new IOException("Snapshot registry incompleto: elenco valori assente.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (InstallerTransaction.RegistryValueSnapshot value in values)
        {
            ValidateSnapshotValue(value);
            if (!seen.Add(value.Name))
                throw new IOException("Snapshot registry duplicato: " + (value.Name.Length == 0 ? "(default)" : value.Name));
        }
    }

    internal static void ValidateSnapshotValue(InstallerTransaction.RegistryValueSnapshot value)
    {
        if (value.Name == null)
            throw new IOException("Nome valore snapshot assente.");
        if (!string.Equals(value.Kind, KindString, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(value.Kind, KindExpandSz, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(value.Kind, KindDWord, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Tipo snapshot non supportato: " + value.Kind);
        if (string.Equals(value.Kind, KindDWord, StringComparison.OrdinalIgnoreCase) && !int.TryParse(value.Data, out _))
            throw new IOException("Snapshot DWORD non decodificabile: " + value.Name);
    }

    internal static void VerifyRestoredKey(IRegistryStore registry, string key, IReadOnlyList<InstallerTransaction.RegistryValueSnapshot> expected, bool allowAdditionalValues = false)
    {
        ValidateSnapshotEntries(expected);
        var actualNames = new HashSet<string>(registry.ValueNames(key), StringComparer.OrdinalIgnoreCase);
        var expectedNames = new HashSet<string>(expected.Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
        foreach (InstallerTransaction.RegistryValueSnapshot snap in expected)
        {
            if (!TryRead(registry, key, snap.Name, out InstallerTransaction.RegistryValueSnapshot? actual) || actual == null)
                throw new IOException("Valore non ripristinato: " + (snap.Name.Length == 0 ? "(default)" : snap.Name));
            if (!string.Equals(actual.Kind, snap.Kind, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(actual.Data, snap.Data, StringComparison.Ordinal))
                throw new IOException("Valore ripristinato non corrisponde (nome/tipo/dato): " + (snap.Name.Length == 0 ? "(default)" : snap.Name));
            actualNames.Remove(snap.Name);
        }
        if (actualNames.Count > 0 && !allowAdditionalValues)
            throw new IOException("Insieme registry non coincidente: valori extra " + string.Join(", ", actualNames));
        if (expectedNames.Count != expected.Count)
            throw new IOException("Snapshot registry incoerente dopo verifica.");
    }

    internal static void RestoreValue(IRegistryStore registry, string key, InstallerTransaction.RegistryValueSnapshot snapshot)
    {
        ValidateSnapshotValue(snapshot);
        if (string.Equals(snapshot.Kind, KindDWord, StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(snapshot.Data, out int dword))
                throw new IOException("Snapshot DWORD non decodificabile: " + snapshot.Name);
            WriteDword(registry, key, snapshot.Name, dword);
            return;
        }

        if (string.Equals(snapshot.Kind, KindExpandSz, StringComparison.OrdinalIgnoreCase))
        {
            WriteExpandString(registry, key, snapshot.Name, snapshot.Data);
            return;
        }

        registry.Write(key, snapshot.Name, snapshot.Data);
    }

    static bool TryRead(IRegistryStore registry, string path, string name, out InstallerTransaction.RegistryValueSnapshot? snapshot)
    {
        if (registry is MemoryRegistryStore memory && memory.TryReadSnapshotValue(path, name, out InstallerTransaction.RegistryValueSnapshot mem))
        {
            snapshot = mem;
            return true;
        }

        if (registry is not HkcuRegistryStore)
        {
            string? text = registry.Read(path, name);
            if (text == null)
            {
                snapshot = null;
                return false;
            }

            snapshot = new InstallerTransaction.RegistryValueSnapshot { Name = name, Data = text, Kind = KindString };
            return true;
        }

        using var key = Registry.CurrentUser.OpenSubKey(path);
        if (key == null)
        {
            snapshot = null;
            return false;
        }

        RegistryValueKind kind = key.GetValueKind(name);
        switch (kind)
        {
            case RegistryValueKind.String:
            {
                object? raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (raw is not string text)
                {
                    snapshot = null;
                    return false;
                }
                snapshot = new InstallerTransaction.RegistryValueSnapshot { Name = name, Data = text, Kind = KindString };
                return true;
            }
            case RegistryValueKind.ExpandString:
            {
                object? raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (raw is not string text)
                {
                    snapshot = null;
                    return false;
                }
                snapshot = new InstallerTransaction.RegistryValueSnapshot { Name = name, Data = text, Kind = KindExpandSz };
                return true;
            }
            case RegistryValueKind.DWord:
            {
                object? raw = key.GetValue(name);
                if (raw is not int dword)
                {
                    snapshot = null;
                    return false;
                }
                snapshot = new InstallerTransaction.RegistryValueSnapshot { Name = name, Data = dword.ToString(), Kind = KindDWord };
                return true;
            }
            default:
                throw new IOException("Tipo registry non supportato per snapshot uninstall: " + name + " (" + kind + ")");
        }
    }

    static void WriteExpandString(IRegistryStore registry, string path, string name, string data)
    {
        if (registry is MemoryRegistryStore memory)
        {
            memory.WriteSnapshotValue(path, name, new InstallerTransaction.RegistryValueSnapshot { Name = name, Data = data, Kind = KindExpandSz });
            return;
        }

        using var key = Registry.CurrentUser.CreateSubKey(path) ?? throw new IOException("Chiave non creabile: " + path);
        key.SetValue(name, data, RegistryValueKind.ExpandString);
    }

    static void WriteDword(IRegistryStore registry, string path, string name, int data)
    {
        if (registry is MemoryRegistryStore memory)
        {
            memory.WriteSnapshotValue(path, name, new InstallerTransaction.RegistryValueSnapshot { Name = name, Data = data.ToString(), Kind = KindDWord });
            return;
        }

        using var key = Registry.CurrentUser.CreateSubKey(path) ?? throw new IOException("Chiave non creabile: " + path);
        key.SetValue(name, data, RegistryValueKind.DWord);
    }
}