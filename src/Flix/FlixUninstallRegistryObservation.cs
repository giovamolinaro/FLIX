using Microsoft.Win32;

namespace Flix;

internal sealed class UninstallRegistryViewObservation
{
    public string View { get; set; } = "";
    public bool CanonicalPresent { get; set; }
    public bool UnbracedPresent { get; set; }
    public bool DoubleOpenBracePresent { get; set; }
    public List<string> HistoricalVariants { get; set; } = [];
}

internal static class FlixUninstallRegistryObservation
{
    internal static UninstallRegistryViewObservation ObserveView(RegistryView view)
    {
        var obs = new UninstallRegistryViewObservation { View = view.ToString() };
        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view);
        obs.CanonicalPresent = OpenExists(baseKey, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey);
        obs.UnbracedPresent = OpenExists(baseKey, FlixInstallerRegistryKeys.UnbracedFlixUninstallRegistryKey);
        obs.DoubleOpenBracePresent = OpenExists(baseKey, FlixInstallerRegistryKeys.DoubleOpenBraceFlixUninstallRegistryKey);
        if (obs.UnbracedPresent) obs.HistoricalVariants.Add(FlixInstallerRegistryKeys.UnbracedFlixUninstallRegistryKey);
        if (obs.DoubleOpenBracePresent) obs.HistoricalVariants.Add(FlixInstallerRegistryKeys.DoubleOpenBraceFlixUninstallRegistryKey);
        return obs;
    }

    internal static bool CanonicalExistsInAnyView()
    {
        return ObserveView(RegistryView.Registry64).CanonicalPresent
            || ObserveView(RegistryView.Registry32).CanonicalPresent;
    }

    internal static bool CanonicalExists(IRegistryStore registry)
    {
        string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
        if (registry is HkcuRegistryStore)
            return CanonicalExistsInAnyView();
        return registry.KeyExists(key);
    }

    static bool OpenExists(RegistryKey baseKey, string path)
    {
        using var key = baseKey.OpenSubKey(path);
        return key != null;
    }
}
