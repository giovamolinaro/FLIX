using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Flix;

/// <summary>FV-020: ProgID HKCU per le 40 estensioni del catalogo, con ownership e rollback.</summary>
internal static class ExtensionTypeClassRegistry
{
    internal const string OwnerValue = "FlixExtensionClassOwner";
    internal const string OwnerToken = "Flix.ExtensionTypeClass";
    internal const string PreviousDefaultValue = "FlixExtensionClassPreviousDefault";
    internal const string ProgIdPrefix = "Flix.File.";

    internal static void Install(IRegistryStore store)
    {
        var backups = new List<ContextMenuRegistryBackup>();
        var changes = new List<Action>();
        try
        {
            foreach (string extension in ContextMenuCatalog.SupportedSourceExtensions())
            {
                if (!TryPlanInstall(extension, store, out ExtensionClassPlan? plan) || plan == null)
                    continue;
                backups.Add(Capture(plan, store));
                changes.Add(() => Apply(plan, store));
            }
            foreach (Action change in changes)
                change();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (ContextMenuRegistryBackup backup in backups.AsEnumerable().Reverse())
                ContextMenuNext.RestoreBackup(backup, store);
            throw;
        }
    }

    internal static bool AnyOwnedClasses(IRegistryStore store) =>
        ContextMenuCatalog.SupportedSourceExtensions().Any(ext => IsOwned(store, ExtensionKey(ext)));

    internal static void Remove(IRegistryStore store)
    {
        foreach (string extension in ContextMenuCatalog.SupportedSourceExtensions().OrderByDescending(e => e.Length))
        {
            string extKey = ExtensionKey(extension);
            string progId = ProgIdFor(extension);
            string progKey = ProgIdKey(progId);
            if (!IsOwned(store, extKey) && !IsOwned(store, progKey)) continue;
            if (IsOwned(store, extKey))
            {
                string? previous = store.Read(extKey, PreviousDefaultValue);
                if (previous != null)
                    store.Write(extKey, "", previous);
                else if (store.Read(extKey, "")?.Equals(progId, StringComparison.OrdinalIgnoreCase) == true)
                    store.DeleteValue(extKey, "");
                store.DeleteValue(extKey, OwnerValue);
                store.DeleteValue(extKey, PreviousDefaultValue);
                if (!store.KeyExists(extKey) || (store.ValueNames(extKey).Count == 0 && store.SubKeys(extKey).Count == 0))
                {
                    if (store.KeyExists(extKey)) store.DeleteKey(extKey);
                }
            }
            if (IsOwned(store, progKey))
            {
                if (store.SubKeys(progKey).Count == 0)
                {
                    foreach (string name in store.ValueNames(progKey).ToArray())
                        store.DeleteValue(progKey, name);
                    if (store.KeyExists(progKey)) store.DeleteKey(progKey);
                }
            }
        }
    }

    internal static bool TryPlanInstall(string extension, IRegistryStore store, out ExtensionClassPlan? plan)
    {
        plan = null;
        string progId = ProgIdFor(extension);
        string extKey = ExtensionKey(extension);
        string progKey = ProgIdKey(progId);
        string? currentDefault = store.Read(extKey, "");
        bool extOwned = IsOwned(store, extKey);
        if (!string.IsNullOrEmpty(currentDefault)
            && !currentDefault.Equals(progId, StringComparison.OrdinalIgnoreCase)
            && !extOwned)
            return false;
        if (!extOwned && store.KeyExists(extKey))
        {
            foreach (string name in store.ValueNames(extKey))
            {
                if (name.Length == 0 || name.Equals(OwnerValue, StringComparison.OrdinalIgnoreCase)
                    || name.Equals(PreviousDefaultValue, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.IsNullOrEmpty(store.Read(extKey, name)))
                    return false;
            }
        }
        string? progDefault = store.Read(progKey, "");
        bool progOwned = IsOwned(store, progKey);
        if (!string.IsNullOrEmpty(progDefault) && !progOwned
            && !progDefault.Equals("Flix Shell Type", StringComparison.Ordinal))
            return false;
        plan = new ExtensionClassPlan(extKey, progKey, progId, currentDefault, extOwned || string.IsNullOrEmpty(currentDefault));
        return true;
    }

    static void Apply(ExtensionClassPlan plan, IRegistryStore store)
    {
        if (plan.SetExtensionDefault)
        {
            if (!string.IsNullOrEmpty(plan.PreviousDefault)
                && !plan.PreviousDefault.Equals(plan.ProgId, StringComparison.OrdinalIgnoreCase))
                store.Write(plan.ExtensionKey, PreviousDefaultValue, plan.PreviousDefault);
            store.Write(plan.ExtensionKey, "", plan.ProgId);
            store.Write(plan.ExtensionKey, OwnerValue, OwnerToken);
        }
        store.EnsureKey(plan.ProgIdKey);
        store.Write(plan.ProgIdKey, "", "Flix Shell Type");
        store.Write(plan.ProgIdKey, OwnerValue, OwnerToken);
    }

    static ContextMenuRegistryBackup Capture(ExtensionClassPlan plan, IRegistryStore store)
    {
        var entries = new List<RegistryKeyBackup>();
        foreach (string key in new[] { plan.ExtensionKey, plan.ProgIdKey })
        {
            bool existed = store.KeyExists(key);
            var snapshot = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var absent = new List<string>();
            foreach (string name in new[] { "", OwnerValue, PreviousDefaultValue })
            {
                string? data = store.Read(key, name);
                if (data != null) snapshot[name] = data;
                else absent.Add(name);
            }
            if (existed)
            {
                foreach (string extra in store.ValueNames(key))
                {
                    if (snapshot.ContainsKey(extra) || absent.Contains(extra, StringComparer.OrdinalIgnoreCase)) continue;
                    string? data = store.Read(key, extra);
                    if (data != null) snapshot[extra] = data;
                }
            }
            entries.Add(new RegistryKeyBackup(key, existed, snapshot, absent));
        }
        return new ContextMenuRegistryBackup(entries, OwnerToken);
    }

    static bool IsOwned(IRegistryStore store, string key) =>
        OwnerToken.Equals(store.Read(key, OwnerValue), StringComparison.Ordinal);

    internal static string ProgIdFor(string extension)
    {
        string token = extension.TrimStart('.');
        token = new string(token.Where(ch => char.IsLetterOrDigit(ch)).ToArray()).ToLowerInvariant();
        if (string.IsNullOrEmpty(token)) throw new IOException("Estensione non valida: " + extension);
        return ProgIdPrefix + token;
    }

    static string ExtensionKey(string extension) => @"Software\Classes\" + extension;
    static string ProgIdKey(string progId) => @"Software\Classes\" + progId;

    internal sealed record ExtensionClassPlan(
        string ExtensionKey,
        string ProgIdKey,
        string ProgId,
        string? PreviousDefault,
        bool SetExtensionDefault);
}