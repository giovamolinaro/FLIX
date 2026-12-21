using System.IO;

namespace Flix;

/// <summary>Percorsi approvati M7 per installazione per utente.</summary>
internal static class FlixInstallLayout
{
    internal const string ProductMarkerFileName = ".flix-install.json";
    internal const string PayloadManifestFileName = "flix-payload-manifest.json";
    internal const string AcquiredEnginesManifestFileName = "flix-acquired-engines.json";
    internal const string AcquiredEnginesPendingFileName = "flix-acquired-engines.pending.json";
    internal const string OwnershipDirectoryName = "ownership";
    internal const string AcquiredEnginesDirectoryName = "acquired-engines";
    internal const string PreferencesFileName = "preferences.json";
    internal const string RegistryBackupFileName = "registry-menu-backup.json";
    internal const string LabRootVariable = "FLIX_LAB_ROOT";

    internal static string DefaultPayloadRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Flix");

    internal static string DefaultUserDataRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Flix");

    internal static string PreferencesPath(FlixInstallRoots roots) =>
        Path.Combine(roots.UserDataRoot, PreferencesFileName);

    internal static string LogsDirectory(FlixInstallRoots roots) =>
        Path.Combine(roots.UserDataRoot, "logs");

    /// <summary>FV-022: diagnostica transazionale installer (non sotto logs/ né payload).</summary>
    internal static string TransactionalDiagnosticsDirectory(FlixInstallRoots roots) =>
        Path.Combine(roots.UserDataRoot, "installer-transaction");

    internal static string BackupDirectory(FlixInstallRoots roots) =>
        Path.Combine(roots.UserDataRoot, "backup");

    internal static string StagingDirectory(FlixInstallRoots roots) =>
        Path.Combine(roots.UserDataRoot, "staging");

    internal static string PrivateRuntimeDirectory(FlixInstallRoots roots) =>
        Path.Combine(roots.UserDataRoot, "runtime");

    internal static string ProductMarkerPath(FlixInstallRoots roots) =>
        Path.Combine(roots.PayloadRoot, ProductMarkerFileName);

    internal static string PayloadManifestPath(FlixInstallRoots roots) =>
        Path.Combine(roots.PayloadRoot, PayloadManifestFileName);

    internal static string OwnershipDirectory(FlixInstallRoots roots) =>
        Path.Combine(roots.UserDataRoot, OwnershipDirectoryName);

    internal static string AcquiredEnginesRoot(FlixInstallRoots roots) =>
        Path.Combine(roots.UserDataRoot, AcquiredEnginesDirectoryName);

    internal static string AcquiredEnginesManifestPath(FlixInstallRoots roots) =>
        Path.Combine(OwnershipDirectory(roots), AcquiredEnginesManifestFileName);

    internal static string AcquiredEnginesPendingPath(FlixInstallRoots roots) =>
        Path.Combine(OwnershipDirectory(roots), AcquiredEnginesPendingFileName);

    internal static string LegacyAcquiredEnginesManifestPath(FlixInstallRoots roots) =>
        Path.Combine(roots.PayloadRoot, AcquiredEnginesManifestFileName);

    internal static string LegacyAcquiredEnginesPendingPath(FlixInstallRoots roots) =>
        Path.Combine(roots.PayloadRoot, AcquiredEnginesPendingFileName);

    internal static FlixInstallRoots FromLabRoot(string labRoot)
    {
        string full = Path.GetFullPath(labRoot);
        return new FlixInstallRoots(
            Path.Combine(full, "Programs", "Flix"),
            Path.Combine(full, "Flix"));
    }

    internal static FlixInstallRoots DetectOrDefault(string? labRoot = null)
    {
        if (!string.IsNullOrWhiteSpace(labRoot))
            return FromLabRoot(labRoot);

#if FLIX_LAB
        string? env = Environment.GetEnvironmentVariable(LabRootVariable);
        if (!string.IsNullOrWhiteSpace(env))
            return FromLabRoot(env);
#endif

        string baseDir = Path.GetFullPath(AppContext.BaseDirectory);
        string marker = Path.Combine(baseDir, ProductMarkerFileName);
        if (File.Exists(marker))
        {
            string? programs = Path.GetDirectoryName(baseDir);
            if (programs != null
                && string.Equals(Path.GetFileName(baseDir), "Flix", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(programs), "Programs", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(programs)!;
                return new FlixInstallRoots(baseDir, Path.Combine(parent, "Flix"));
            }
            return new FlixInstallRoots(baseDir, DefaultUserDataRoot);
        }

        return new FlixInstallRoots(DefaultPayloadRoot, DefaultUserDataRoot);
    }

    internal static void BindEvidenceIfNeeded(string[] args)
    {
#if FLIX_LAB
        if (args.Contains("--test-input") || args.Contains("--test-conversions") || args.Contains("--evidence"))
            return;
#else
        if (args.Contains("--test-input") || args.Contains("--test-conversions"))
            return;
#endif
        Evidence.DirectoryPath = LogsDirectory(DetectOrDefault());
    }
}

internal readonly record struct FlixInstallRoots(string PayloadRoot, string UserDataRoot);
