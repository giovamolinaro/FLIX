using System.IO;
using System.Text;
using System.Text.Json;

namespace Flix;

/// <summary>UX-03: promemoria una tantum per Personalizza menu contestuale (nessun hack Explorer).</summary>
internal static class ExplorerMenuPlacementGuide
{
    internal const string PendingFileName = "explorer-main-menu-guide.pending";
    internal const string DismissedFileName = "explorer-main-menu-guide.dismissed.json";

    internal static string GuideTitle => "Converti con FLIX nel menu contestuale";

    internal static string GuideBodyItalian =>
        "Per visualizzare Converti con FLIX direttamente nel menu contestuale principale:" + Environment.NewLine + Environment.NewLine +
        "1. Clicca con il tasto destro su un file supportato." + Environment.NewLine +
        "2. Seleziona " + PersonalizeMenuLabelItalian + "." + Environment.NewLine +
        "3. Espandi Estensioni dell'app." + Environment.NewLine +
        "4. Attiva FLIX, se non già attivo.";

    internal static string GuideBodyEnglish =>
        "To show Convert with FLIX directly on the main context menu:" + Environment.NewLine + Environment.NewLine +
        "1. Right-click a supported file." + Environment.NewLine +
        "2. Select " + PersonalizeMenuLabelEnglish + "." + Environment.NewLine +
        "3. Expand App extensions." + Environment.NewLine +
        "4. Turn on FLIX if it is not already enabled.";

    internal static string PersonalizeMenuLabelItalian =>
        SupportsPersonalizedContextMenu() ? "Menu Personalizza" : "Menu contestuale classico";

    internal static string PersonalizeMenuLabelEnglish =>
        SupportsPersonalizedContextMenu() ? "Customize context menu" : "Classic context menu";

    internal static bool SupportsPersonalizedContextMenu() =>
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    internal static bool TryWriteInstallerGuide(FlixInstallRoots roots, string outputPath, string? culture = null)
    {
#if !FLIX_LAB
        if (!SupportsPersonalizedContextMenu()) return false;
#endif
        if (!GuidePending(roots)) return false;
        bool english = culture != null && culture.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        string body = english ? GuideBodyEnglish : GuideBodyItalian;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            File.WriteAllText(outputPath, GuideTitle + Environment.NewLine + Environment.NewLine + body, new UTF8Encoding(false));
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>Prima installazione completa: pianifica la guida se non già mostrata.</summary>
    internal static void ScheduleForFirstInstall(FlixInstallRoots roots)
    {
        if (GuideEverDismissed(roots)) return;
        string path = Path.Combine(FlixInstallLayout.OwnershipDirectory(roots), PendingFileName);
        try
        {
            Directory.CreateDirectory(FlixInstallLayout.OwnershipDirectory(roots));
            if (File.Exists(path)) return;
            string json = JsonSerializer.Serialize(new
            {
                schema = "flix-explorer-context-menu/1",
                createdUtc = DateTime.UtcNow.ToString("o"),
                reason = "first-install"
            });
            File.WriteAllText(path, json, new UTF8Encoding(false));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static bool GuidePending(FlixInstallRoots roots) =>
        !GuideEverDismissed(roots)
        && File.Exists(Path.Combine(FlixInstallLayout.OwnershipDirectory(roots), PendingFileName));

    internal static bool GuideEverDismissed(FlixInstallRoots roots) =>
        File.Exists(Path.Combine(FlixInstallLayout.OwnershipDirectory(roots), DismissedFileName));

    internal static void Dismiss(FlixInstallRoots roots)
    {
        string ownership = FlixInstallLayout.OwnershipDirectory(roots);
        string pending = Path.Combine(ownership, PendingFileName);
        string dismissed = Path.Combine(ownership, DismissedFileName);
        try
        {
            Directory.CreateDirectory(ownership);
            if (File.Exists(pending))
            {
                try { File.Delete(pending); }
                catch (IOException) { }
            }
            if (File.Exists(dismissed)) return;
            string json = JsonSerializer.Serialize(new
            {
                schema = "flix-explorer-context-menu/1",
                dismissedUtc = DateTime.UtcNow.ToString("o")
            });
            File.WriteAllText(dismissed, json, new UTF8Encoding(false));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void ClearDismissedState(FlixInstallRoots roots)
    {
        string dismissed = Path.Combine(FlixInstallLayout.OwnershipDirectory(roots), DismissedFileName);
        if (!File.Exists(dismissed)) return;
        try { File.Delete(dismissed); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}