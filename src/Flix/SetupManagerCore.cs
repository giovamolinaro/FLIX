using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Flix;

internal sealed class FlixInstallMarker
{
    public string Product { get; init; } = "FLIX";
    public string SchemaVersion { get; init; } = "1";
    public string InstalledUtc { get; init; } = "";
    public string? PayloadVersion { get; init; }
    public bool ContextMenusEnabled { get; init; }
}

internal sealed class FlixPayloadFileEntry
{
    public string RelativePath { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public bool Owned { get; init; }
}

internal sealed class FlixPayloadManifest
{
    public string Product { get; init; } = "FLIX";
    public string SchemaVersion { get; init; } = "1";
    public List<FlixPayloadFileEntry> Files { get; init; } = [];
}

internal sealed class SetupOperationResult
{
    internal bool Success { get; init; }
    internal string Message { get; init; } = "";
    internal bool Idempotent { get; init; }
    internal string Diagnostic { get; init; } = "";
    internal int ExitCode { get; init; }
    internal string LogicalState { get; init; } = "";
}

internal static class SetupManagerCore
{
    static readonly string[] KnownLogFiles = ["events.jsonl", "events.jsonl.previous"];
    static readonly string[] PayloadInstallerLogFiles = ["installer-inno.log", "sparse-unregister.json"];
    static readonly string[] UserDataInstallerLogFiles = ["installer-diagnostics.jsonl", "installer-inno.log", "sparse-unregister.json"];

    internal static SetupOperationResult BeginInstallerTransaction(FlixInstallRoots roots) =>
        WithSetupGate(roots, () => InstallerTransaction.BeginBeforePayloadOverwrite(roots));

    internal static SetupOperationResult BeginInstallerTransaction(
        FlixInstallRoots roots,
        string distributionManifestPath,
        string? expectedSha256,
        IRegistryStore? registry,
        string? uninstallRegistryKey,
        ISparsePackageStore? sparseStore = null,
        string? resumeTransactionId = null) =>
        WithSetupGate(roots, () => InstallerTransaction.BeginWithDistribution(roots, distributionManifestPath, expectedSha256, registry, uninstallRegistryKey, sparseStore, resumeTransactionId));

    internal static SetupOperationResult SealInstallerTransaction(FlixInstallRoots roots, IRegistryStore? registry) =>
        WithSetupGate(roots, () => InstallerTransaction.Seal(roots, registry));

    internal static SetupOperationResult CommitInstallerTransaction(FlixInstallRoots roots, ISparsePackageStore? sparseStore = null, IRegistryStore? registry = null) =>
        WithSetupGate(roots, () => InstallerTransaction.Commit(roots, sparseStore, registry));

    internal static SetupOperationResult RollbackInstallerTransaction(FlixInstallRoots roots, IRegistryStore? registry, ISparsePackageStore? sparseStore = null) =>
        WithSetupGate(roots, () => InstallerTransaction.Rollback(roots, registry, sparseStore));

    internal static SetupOperationResult CommitUninstallTransaction(FlixInstallRoots roots, ISparsePackageStore? sparseStore = null) =>
        WithSetupGate(roots, () => InstallerTransaction.CommitUninstall(roots, sparseStore));

    static SetupOperationResult WithSetupGate(FlixInstallRoots roots, Func<SetupOperationResult> action)
    {
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        return action();
    }

    internal static SetupOperationResult ConfigureInPlace(FlixInstallRoots roots, IRegistryStore? registry, bool activateMenus, bool simulateMenuRegistrationFailure = false)
    {
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        try { return ConfigureInPlaceUnlocked(roots, registry, activateMenus, simulateMenuRegistrationFailure); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(ex.Message, DiagnosticOf(ex));
        }
    }

    internal static SetupOperationResult Install(FlixInstallRoots roots, string sourcePayload, IRegistryStore? registry, bool activateMenus, bool simulateMenuRegistrationFailure = false)
    {
        sourcePayload = Path.GetFullPath(sourcePayload);
        if (SameDirectory(sourcePayload, roots.PayloadRoot))
            return ConfigureInPlace(roots, registry, activateMenus, simulateMenuRegistrationFailure);
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        try { return InstallUnlocked(roots, sourcePayload, registry, activateMenus, simulateMenuRegistrationFailure); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(ex.Message, DiagnosticOf(ex));
        }
    }

    internal static SetupOperationResult Update(FlixInstallRoots roots, string sourcePayload, IRegistryStore? registry)
    {
        sourcePayload = Path.GetFullPath(sourcePayload);
        if (SameDirectory(sourcePayload, roots.PayloadRoot))
            return ConfigureInPlace(roots, registry, activateMenus: true);
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        string backupRoot = Path.Combine(FlixInstallLayout.BackupDirectory(roots), "pre-update-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"));
        string exePath = Path.Combine(roots.PayloadRoot, "Flix.exe");
        var menuSync = FlixOwnership.ResolveContextMenuActivation(roots, registry, exePath, false);
        bool menusEnabled = menuSync.RegisterMenus;
        List<string> backup;
        try { backup = BackupOwnedPayload(roots.PayloadRoot, backupRoot); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("Backup pre-aggiornamento non riuscito: " + ex.Message, DiagnosticOf(ex));
        }
        try
        {
            var result = InstallUnlocked(roots, sourcePayload, null, menusEnabled, false);
            if (!result.Success)
            {
                RestoreOwnedPayload(backup, roots.PayloadRoot, backupRoot);
                return Fail("Aggiornamento fallito; ripristino best-effort dal backup. " + result.Message, result.Diagnostic);
            }
            string dllPath = Path.Combine(roots.PayloadRoot, "Flix.dll");
            if (!File.Exists(dllPath) || new FileInfo(dllPath).Length < 50_000)
            {
                RestoreOwnedPayload(backup, roots.PayloadRoot, backupRoot);
                return Fail("Aggiornamento rifiutato: Flix.dll non valida. Ripristino best-effort eseguito.", "OwnershipConflict");
            }
            if (menusEnabled && registry != null)
            {
                try { ActivateAllMenus(Path.Combine(roots.PayloadRoot, "Flix.exe"), registry, roots); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return Fail("Aggiornamento file ok ma ripristino menu fallito: " + ex.Message, "MenuRegistration");
                }
            }
            WriteMarker(roots, menusEnabled);
            return new SetupOperationResult { Success = true, Message = "Aggiornamento completato con backup in " + backupRoot };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { RestoreOwnedPayload(backup, roots.PayloadRoot, backupRoot); }
            catch (IOException restoreEx)
            {
                return Fail("Aggiornamento interrotto e ripristino incompleto. " + restoreEx.Message + " " + ex.Message, "PartialUninstall");
            }
            return Fail("Aggiornamento interrotto; ripristino best-effort. " + ex.Message, DiagnosticOf(ex));
        }
    }

    internal static SetupOperationResult Repair(FlixInstallRoots roots, string sourcePayload, IRegistryStore? registry)
    {
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        if (!File.Exists(FlixInstallLayout.ProductMarkerPath(roots))) return Fail("Nessuna installazione FLIX rilevata.", "ManifestMissing");
        if (!TryReadManifest(roots, out FlixPayloadManifest? manifest, out string manifestError, out string manifestDiagnostic) || manifest == null)
            return Fail(manifestError, manifestDiagnostic);
        var problems = VerifyManifest(roots.PayloadRoot, manifest);
        if (problems.Count > 0)
        {
            var update = UpdateUnlocked(roots, sourcePayload, registry);
            if (!update.Success) return update;
        }
        string exePath = Path.Combine(roots.PayloadRoot, "Flix.exe");
        bool menus = FlixOwnership.ResolveContextMenuActivation(roots, registry, exePath, false).RegisterMenus;
        if (menus && registry != null)
        {
            try { ActivateAllMenus(exePath, registry, roots); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Fail("Riparazione file ok ma menu non registrati: " + ex.Message, "MenuRegistration");
            }
        }
        return new SetupOperationResult { Success = true, Message = "Riparazione completata. Problemi risolti: " + problems.Count };
    }

    internal static SetupOperationResult PrepareUninstallInPlace(FlixInstallRoots roots, IRegistryStore? registry, bool removePreferences, bool removeLogs, bool removeOwnedUserData = false)
    {
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        try { return PrepareUninstallInPlaceUnlocked(roots, registry, removePreferences, removeLogs, removeOwnedUserData); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(ex.Message, DiagnosticOf(ex));
        }
    }

    internal static SetupOperationResult PruneUninstallResiduals(FlixInstallRoots roots, bool removeLogs)
    {
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        try { return PruneUninstallResidualsUnlocked(roots, removeLogs); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail(ex.Message, DiagnosticOf(ex));
        }
    }

    internal static SetupOperationResult Uninstall(FlixInstallRoots roots, IRegistryStore? registry, bool removePreferences, bool removeLogs, string? sourcePayload = null, bool removeOwnedUserData = false, bool deferPayloadFileRemoval = false)
    {
        if (deferPayloadFileRemoval)
            return PrepareUninstallInPlace(roots, registry, removePreferences, removeLogs, removeOwnedUserData);
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        try { return UninstallUnlocked(roots, registry, removePreferences, removeLogs, sourcePayload, removeOwnedUserData); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("Disinstallazione interrotta: " + ex.Message + " Manifesto e ownership residua conservati se presenti.", DiagnosticOf(ex));
        }
    }

    internal static string DescribeStatus(FlixInstallRoots roots)
    {
        var sb = new StringBuilder();
        bool installed = File.Exists(FlixInstallLayout.ProductMarkerPath(roots));
        bool payloadPresent = File.Exists(Path.Combine(roots.PayloadRoot, "Flix.dll"))
            && File.Exists(Path.Combine(roots.PayloadRoot, "Flix.runtimeconfig.json"));
        sb.AppendLine(installed ? "Stato: installato" : "Stato: non installato");
        sb.AppendLine("Payload: " + roots.PayloadRoot);
        sb.AppendLine("Dati utente: " + roots.UserDataRoot);
        var marker = ReadMarker(roots);
        if (marker != null) sb.AppendLine("Menu contestuali: " + (marker.ContextMenusEnabled ? "attivi" : "disattivi"));
        if (!payloadPresent)
        {
            sb.AppendLine("Payload FLIX: assente o incompleto.");
            sb.AppendLine("Runtime di sistema: " + DotNetBootstrap.DescribeSystemRuntime());
        }
        else
        {
            var plan = DotNetBootstrap.Resolve(roots);
            sb.AppendLine("Runtime: " + plan.Resolution + " — " + plan.Message);
        }
        if (File.Exists(FlixInstallLayout.PreferencesPath(roots))) sb.AppendLine("Preferenze: presenti");
        return sb.ToString().TrimEnd();
    }

    internal static SetupOperationResult SetContextMenus(FlixInstallRoots roots, bool enable, IRegistryStore registry)
    {
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        string exe = Path.Combine(roots.PayloadRoot, "Flix.exe");
        if (!File.Exists(exe)) return Fail("Installare FLIX prima di gestire i menu contestuali.");
        try
        {
            if (enable)
            {
                ActivateAllMenus(exe, registry, roots);
                ExtensionTypeClassRegistry.Install(registry);
            }
            else DeactivateAllMenus(exe, registry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("Registrazione menu fallita: " + ex.Message, "MenuRegistration");
        }
        FlixOwnership.SynchronizeMenuMarker(roots, enable);
        return new SetupOperationResult { Success = true, Message = enable ? "Menu attivati." : "Menu disattivati." };
    }

    internal static SetupOperationResult CleanOwnedUserData(FlixInstallRoots roots, bool removeLogs)
    {
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        try { return CleanOwnedUserDataUnlocked(roots, removeLogs); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("Pulizia dati utente interrotta: " + ex.Message, DiagnosticOf(ex));
        }
    }

    internal static SetupOperationResult SetContextMenusMarkerOnly(FlixInstallRoots roots, bool enable)
    {
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        if (!File.Exists(FlixInstallLayout.ProductMarkerPath(roots)))
            return Fail("Installare FLIX prima di gestire i menu contestuali.");
        FlixOwnership.SynchronizeMenuMarker(roots, enable);
        return new SetupOperationResult
        {
            Success = true,
            Message = "Menu contestuali impostati su " + (enable ? "attivi" : "disattivi") + " (solo marker; registro saltato)."
        };
    }

    internal static SetupOperationResult ReinstallContextMenus(FlixInstallRoots roots, IRegistryStore registry)
    {
        using SetupGate gate = SetupCoordination.Enter(roots.PayloadRoot);
        if (!gate.Acquired) return Fail(gate.Error, gate.Diagnostic);
        string exe = Path.Combine(roots.PayloadRoot, "Flix.exe");
        if (!File.Exists(exe)) return Fail("Installare FLIX prima di reinstallare i menu.");
        try
        {
            DeactivateAllMenus(exe, registry);
            ActivateAllMenus(exe, registry, roots);
            ExtensionTypeClassRegistry.Install(registry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("Reinstallazione menu fallita: " + ex.Message, "MenuRegistration");
        }
        FlixOwnership.SynchronizeMenuMarker(roots, true);
        return new SetupOperationResult { Success = true, Message = "Menu reinstallati." };
    }

    internal static SetupOperationResult DescribeContextMenus(FlixInstallRoots roots)
    {
        var marker = ReadMarker(roots);
        if (marker == null) return new SetupOperationResult { Success = true, Message = "Stato menu: FLIX non installato." };
        string text = "Stato menu (marker): " + (marker.ContextMenusEnabled ? "attivi" : "disattivi");
        return new SetupOperationResult { Success = true, Message = text };
    }

    internal static void ActivateAllMenus(string exe, IRegistryStore registry) =>
        ActivateAllMenus(exe, registry, null);

    static void ActivateAllMenus(string exe, IRegistryStore registry, FlixInstallRoots? roots)
    {
        Func<string, string, string>? previous = ContextMenuNext.CommandLineOverride;
        try
        {
            if (roots is FlixInstallRoots layout)
            {
                var plan = DotNetBootstrap.Resolve(layout, simulateAcquisitionOnly: true);
                if (plan.Resolution == DotNetRuntimeResolution.CompatiblePrivate && !string.IsNullOrWhiteSpace(plan.HostPath))
                    ContextMenuNext.CommandLineOverride = (executable, format) => DotNetBootstrap.FormatExplorerCommand(layout, executable, format, null);
            }
            var max = M7MenuCatalogIdentity.VisibilityEngines;
            ContextMenuNext.InstallImageMenus(exe, max, registry);
            ContextMenuNext.InstallContentMenus(exe, max, registry);
            ContextMenuNext.InstallMediaMenus(exe, max, registry);
            ContextMenuNext.InstallDocumentMenus(exe, max, registry);
        }
        finally { ContextMenuNext.CommandLineOverride = previous; }
    }

    static void DeactivateAllMenus(string exe, IRegistryStore registry)
    {
        ContextMenuNext.RemoveImageMenus(exe, registry);
        ContextMenuNext.RemoveContentMenus(exe, registry);
        ContextMenuNext.RemoveMediaMenus(exe, registry);
        ContextMenuNext.RemoveDocumentMenus(exe, registry);
    }

    static SetupOperationResult InstallUnlocked(FlixInstallRoots roots, string sourcePayload, IRegistryStore? registry, bool activateMenus, bool simulateMenuRegistrationFailure)
    {
        sourcePayload = Path.GetFullPath(sourcePayload);
        if (!Directory.Exists(sourcePayload)) return Fail("Sorgente installazione assente: " + sourcePayload);
        EnsureNoReparse(sourcePayload);
        EnsureNoReparse(roots.PayloadRoot);
        EnsureNoReparse(roots.UserDataRoot);
        FlixOwnership.RecoverPendingAcquisitions(roots);
        FlixOwnership.MigrateLegacyAcquiredEngines(roots);
        bool payloadRootCreated = !Directory.Exists(roots.PayloadRoot);
        Directory.CreateDirectory(roots.UserDataRoot);
        Directory.CreateDirectory(FlixInstallLayout.LogsDirectory(roots));
        Directory.CreateDirectory(FlixInstallLayout.BackupDirectory(roots));
        string staging = FlixInstallLayout.StagingDirectory(roots);
        Directory.CreateDirectory(staging);
        string stagedPayload = Path.Combine(staging, "install-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
        string rollbackRoot = stagedPayload + "-rollback";
        Directory.CreateDirectory(stagedPayload);
        var journal = new InstallJournal { BackupRoot = rollbackRoot, PayloadRootCreated = payloadRootCreated };
        try
        {
            CopyOwnedPayload(sourcePayload, stagedPayload);
            ValidateStagedPayload(stagedPayload, sourcePayload);
            PreflightDestination(stagedPayload, roots.PayloadRoot);
            Directory.CreateDirectory(roots.PayloadRoot);
            Directory.CreateDirectory(rollbackRoot);
            BackupDestinationSnapshot(stagedPayload, roots.PayloadRoot, journal);
            if (File.Exists(FlixInstallLayout.PayloadManifestPath(roots)))
                FlixOwnership.ReconcileObsoleteDistributionFiles(roots, sourcePayload);
            PromoteStagedPayload(stagedPayload, roots.PayloadRoot, journal);
            journal.ManifestWritten = true;
            BackupAndWriteManifest(roots, sourcePayload, journal);
            journal.PreferencesCreated = PreservePreferences(roots);
            string installExe = Path.Combine(roots.PayloadRoot, "Flix.exe");
            bool registerMenus = activateMenus;
            if (File.Exists(FlixInstallLayout.ProductMarkerPath(roots)))
            {
                var resolved = FlixOwnership.ResolveContextMenuActivation(roots, registry, installExe, false);
                registerMenus = activateMenus && resolved.RegisterMenus && !resolved.RequiresExplicitEnable;
            }
            if (registry != null || simulateMenuRegistrationFailure)
            {
                try
                {
                    if (simulateMenuRegistrationFailure)
                        throw new IOException("Registrazione menu simulata: errore prima di qualsiasi scrittura nel registro.");
                    if (registerMenus && registry != null)
                    {
                        ActivateAllMenus(installExe, registry, roots);
                        if (payloadRootCreated)
                            ExplorerMenuPlacementGuide.ScheduleForFirstInstall(roots);
                    }
                    else if (registerMenus && registry == null)
                        throw new IOException("Registro richiesto per l'attivazione dei menu.");
                    if (registry != null)
                        ExtensionTypeClassRegistry.Install(registry);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    string? rollbackError = RollbackInstall(roots, journal);
                    if (rollbackError != null)
                        return Fail("Installazione annullata e rollback incompleto. " + rollbackError + " " + ex.Message, "PartialUninstall");
                    return Fail("Installazione annullata: registrazione menu fallita. " + ex.Message, "MenuRegistration");
                }
            }
            FlixOwnership.SynchronizeMenuMarker(roots, registerMenus);
            WriteMarker(roots, registerMenus);
            if (!VerifyConfigurePostconditions(roots, registry, registerMenus, out string postError))
                return Fail("Installazione incompleta: " + postError, "Postcondition");
            bool hadMarker = journal.ManifestWritten;
            return new SetupOperationResult { Success = true, Message = "Installazione completata.", Idempotent = hadMarker };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (journal.Promoted || journal.ManifestWritten || journal.PreferencesCreated)
            {
                string? rollbackError = RollbackInstall(roots, journal);
                if (rollbackError != null)
                    return Fail("Installazione interrotta e rollback incompleto. " + rollbackError + " " + ex.Message, "PartialUninstall");
            }
            return Fail(ex.Message, DiagnosticOf(ex));
        }
        finally
        {
            TryDeleteDirectory(stagedPayload);
            TryDeleteDirectory(rollbackRoot);
            CleanupEmptyInstallStaging(staging);
        }
    }

    static SetupOperationResult ConfigureInPlaceUnlocked(FlixInstallRoots roots, IRegistryStore? registry, bool activateMenus, bool simulateMenuRegistrationFailure)
    {
        string payload = Path.GetFullPath(roots.PayloadRoot);
        if (!Directory.Exists(payload)) return Fail("Directory payload assente: " + payload);
        EnsureNoReparse(payload);
        EnsureNoReparse(roots.UserDataRoot);
        FlixOwnership.RecoverPendingAcquisitions(roots);
        FlixOwnership.MigrateLegacyAcquiredEngines(roots);
        Directory.CreateDirectory(roots.UserDataRoot);
        Directory.CreateDirectory(FlixInstallLayout.LogsDirectory(roots));
        Directory.CreateDirectory(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots));
        Directory.CreateDirectory(FlixInstallLayout.BackupDirectory(roots));
        if (!File.Exists(Path.Combine(payload, "Flix.dll")))
            return Fail("Payload incompleto: Flix.dll assente.", "PayloadIncomplete");
        try
        {
            if (File.Exists(FlixInstallLayout.PayloadManifestPath(roots)))
            {
                FlixOwnership.ReconcileObsoleteDistributionFiles(roots, payload);
                ValidateStagedPayload(payload, payload);
            }
            PreflightConfigureForeignCollisions(roots);
        }
        catch (IOException ex)
        {
            return Fail(ex.Message, DiagnosticOf(ex));
        }
        bool prefsCreated = PreservePreferences(roots);
        bool markerExisted = File.Exists(FlixInstallLayout.ProductMarkerPath(roots));
        List<string>? configureBackup = null;
        string? configureBackupRoot = null;
        if (markerExisted && !InstallerTransaction.HasOpenTransaction(roots))
        {
            configureBackupRoot = Path.Combine(FlixInstallLayout.BackupDirectory(roots), "pre-configure-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
            try { configureBackup = BackupOwnedPayload(roots.PayloadRoot, configureBackupRoot); }
            catch (IOException ex) { return Fail("Backup pre-configurazione fallito: " + ex.Message, DiagnosticOf(ex)); }
        }
        void RestoreConfigurePayload()
        {
            if (configureBackup == null || configureBackupRoot == null) return;
            try { RestoreOwnedPayload(configureBackup, roots.PayloadRoot, configureBackupRoot); }
            catch (IOException) { }
        }
        try
        {
            WriteManifest(roots, payload);
            string installExe = Path.Combine(roots.PayloadRoot, "Flix.exe");
            bool registerMenus = activateMenus;
            if (File.Exists(FlixInstallLayout.ProductMarkerPath(roots)))
            {
                var resolved = FlixOwnership.ResolveContextMenuActivation(roots, registry, installExe, false);
                registerMenus = activateMenus && resolved.RegisterMenus && !resolved.RequiresExplicitEnable;
            }
            if (registry != null || simulateMenuRegistrationFailure)
            {
                try
                {
                    if (simulateMenuRegistrationFailure)
                        throw new IOException("Registrazione menu simulata: errore prima di qualsiasi scrittura nel registro.");
                    if (registerMenus && registry != null)
                    {
                        ActivateAllMenus(installExe, registry, roots);
                        if (!markerExisted)
                            ExplorerMenuPlacementGuide.ScheduleForFirstInstall(roots);
                    }
                    else if (registerMenus && registry == null)
                        throw new IOException("Registro richiesto per l'attivazione dei menu.");
                    if (registry != null)
                        ExtensionTypeClassRegistry.Install(registry);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    RestoreConfigurePayload();
                    RollbackConfigureArtifacts(roots, registry, installExe, prefsCreated, markerExisted);
                    return Fail("Configurazione annullata: registrazione menu fallita. " + ex.Message, "MenuRegistration");
                }
            }
            FlixOwnership.SynchronizeMenuMarker(roots, registerMenus);
            WriteMarker(roots, registerMenus);
            if (!VerifyConfigurePostconditions(roots, registry, registerMenus, out string postError))
            {
                RestoreConfigurePayload();
                RollbackConfigureArtifacts(roots, registry, installExe, prefsCreated, markerExisted);
                return Fail("Configurazione incompleta: " + postError, "Postcondition");
            }
            if (configureBackupRoot != null)
                TryDeleteDirectory(configureBackupRoot);
            string txnNote = InstallerTransaction.HasOpenTransaction(roots)
                ? " Transazione installer aperta: eseguire --setup-installer-txn-commit dopo registrazione sparse."
                : "";
            return new SetupOperationResult
            {
                Success = true,
                Message = "Configurazione completata (payload in-place)." + txnNote + " Rapporto: " + InstallerDiagnostic.ReportPath(roots),
                Idempotent = File.Exists(FlixInstallLayout.ProductMarkerPath(roots))
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RestoreConfigurePayload();
            string installExe = Path.Combine(roots.PayloadRoot, "Flix.exe");
            RollbackConfigureArtifacts(roots, registry, installExe, prefsCreated, markerExisted);
            return Fail(ex.Message, DiagnosticOf(ex));
        }
    }

    static SetupOperationResult PrepareUninstallInPlaceUnlocked(FlixInstallRoots roots, IRegistryStore? registry, bool removePreferences, bool removeLogs, bool removeOwnedUserData)
    {
#if FLIX_LAB
        if (string.Equals(Environment.GetEnvironmentVariable("FLIX_LAB_INJECT_FAULT"), "uninstall-prepare", StringComparison.OrdinalIgnoreCase))
            return Fail("Preparazione disinstallazione simulata (FLIX_LAB_INJECT_FAULT=uninstall-prepare).", "IoError");
#endif
        EnsureNoReparse(roots.PayloadRoot);
        EnsureNoReparse(roots.UserDataRoot);
        WriteUninstallPrepareRecovery(roots, registry, removePreferences, removeLogs, removeOwnedUserData);
        string snapshotRoot = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), "uninstall-snapshot");
        if (!Directory.Exists(snapshotRoot))
            return Fail("Snapshot disinstallazione non verificabile. Nessuna rimozione di menu o classi.", "OwnershipConflict");
        var txn = InstallerTransaction.EnsureUninstallTransaction(roots, snapshotRoot);
        if (!txn.Success) return txn;
        InstallerTransaction.RecordUninstallIntentions(roots, removePreferences, removeLogs, removeOwnedUserData);
        string recoveryPath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), UninstallPrepareRecoveryFileName);
        if (!File.Exists(recoveryPath))
            return Fail("Evidenza di preparazione assente dopo lo snapshot. Menu e classi non modificati.", "OwnershipConflict");
        string exe = Path.Combine(roots.PayloadRoot, "Flix.exe");
        if (registry != null && File.Exists(exe))
        {
            try
            {
                DeactivateAllMenus(exe, registry);
                ExtensionTypeClassRegistry.Remove(registry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                RestoreUninstallPrepare(roots, registry);
                return Fail("Preparazione disinstallazione: rimozione registro incompleta. " + ex.Message + " I file non sono stati rimossi da FLIX.", "PartialUninstall");
            }
        }
        ExplorerMenuPlacementGuide.Dismiss(roots);
        return new SetupOperationResult
        {
            Success = true,
            LogicalState = InstallerTxnContract.LogicalPrepared,
            Message = "Preparazione disinstallazione reversibile completata; preferenze, log, journal e dati owned sono conservati fino al punto di non ritorno. Rimozione file delegata all'installer nativo dopo il commit."
        };
    }

    static void PreflightConfigureForeignCollisions(FlixInstallRoots roots)
    {
        string destination = roots.PayloadRoot;
        EnsureNoReparse(destination);
        if (!TryReadManifest(roots, out FlixPayloadManifest? manifest, out _, out _) || manifest == null)
        {
            foreach (string file in ListFilesFailClosed(destination))
            {
                string relative = Path.GetRelativePath(destination, file);
                if (IsManagedMetadata(relative)) continue;
                if (!FlixOwnership.IsPayloadDistributionOwned(relative, roots)) continue;
                if (!IsForeignPreserved(relative, destination)) continue;
                if (FileExistsNoFollow(file) && !IsOwnedTarget(destination, relative))
                    throw new IOException("Collisione con file non di proprietà FLIX: " + relative);
            }
            return;
        }
        foreach (FlixPayloadFileEntry entry in manifest.Files.Where(file => file.Owned && !IsManagedMetadata(file.RelativePath)))
        {
            if (!TrySafeRelative(destination, entry.RelativePath, out string target, out string error))
                throw new IOException(error);
            if (IsForeignPreserved(entry.RelativePath, destination) && FileExistsNoFollow(target) && !IsOwnedTarget(destination, entry.RelativePath))
                throw new IOException("Collisione con file non di proprietà FLIX: " + entry.RelativePath);
        }
    }

    static bool VerifyConfigurePostconditions(FlixInstallRoots roots, IRegistryStore? registry, bool menusExpected, out string error)
    {
        error = "";
        if (!File.Exists(FlixInstallLayout.ProductMarkerPath(roots)))
        {
            error = "marker di prodotto assente";
            return false;
        }
        if (!File.Exists(FlixInstallLayout.PayloadManifestPath(roots)))
        {
            error = "manifesto payload assente";
            return false;
        }
        if (!File.Exists(Path.Combine(roots.PayloadRoot, "Flix.dll")))
        {
            error = "Flix.dll assente";
            return false;
        }
        if (registry != null && menusExpected && !ExtensionTypeClassRegistry.AnyOwnedClasses(registry))
        {
            error = "classi estensione non registrate";
            return false;
        }
        return true;
    }

    static void TryRemovePreferencesCreated(FlixInstallRoots roots)
    {
        try
        {
            string prefs = FlixInstallLayout.PreferencesPath(roots);
            if (File.Exists(prefs) && new FileInfo(prefs).Length == 0)
                File.Delete(prefs);
        }
        catch (IOException) { }
    }

    internal const string UninstallPrepareRecoveryFileName = "uninstall-prepare-recovery.json";

    static void WriteUninstallPrepareRecovery(FlixInstallRoots roots, IRegistryStore? registry, bool removePreferences, bool removeLogs, bool removeOwnedUserData)
    {
        var marker = ReadMarker(roots);
        string dir = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
        Directory.CreateDirectory(dir);
        string backupDir = Path.Combine(dir, "uninstall-snapshot");
        Directory.CreateDirectory(backupDir);
        string? prefsBackup = null;
        string prefs = FlixInstallLayout.PreferencesPath(roots);
        if (File.Exists(prefs) && !IsReparsePoint(prefs))
        {
            prefsBackup = Path.Combine(backupDir, "preferences.json");
            File.Copy(prefs, prefsBackup, true);
            if (!Sha256Hex(prefs).Equals(Sha256Hex(prefsBackup), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Snapshot preferenze disinstallazione non integro.");
        }
        var recovery = new Dictionary<string, object?>
        {
            ["schema"] = InstallerTxnContract.UninstallRecoverySchema,
            ["utc"] = DateTime.UtcNow.ToString("O"),
            ["userSid"] = InstallerTxnContract.CurrentUserSid(),
            ["markerPresent"] = File.Exists(FlixInstallLayout.ProductMarkerPath(roots)),
            ["manifestPresent"] = File.Exists(FlixInstallLayout.PayloadManifestPath(roots)),
            ["menusEnabled"] = marker?.ContextMenusEnabled == true,
            ["extensionClasses"] = registry != null && ExtensionTypeClassRegistry.AnyOwnedClasses(registry),
            ["preferencesPresent"] = File.Exists(prefs),
            ["preferencesBackup"] = prefsBackup,
            ["preferencesSha256"] = File.Exists(prefs) ? Sha256Hex(prefs) : "",
            ["removePreferencesIntended"] = removePreferences,
            ["removeLogsIntended"] = removeLogs,
            ["removeOwnedUserDataIntended"] = removeOwnedUserData
        };
        string json = JsonSerializer.Serialize(recovery, new JsonSerializerOptions { WriteIndented = true });
        InstallerTransactionJournal.WriteDurable(Path.Combine(dir, UninstallPrepareRecoveryFileName), json, 1);
    }

    internal static SetupOperationResult RestoreUninstallPrepare(FlixInstallRoots roots, IRegistryStore? registry)
    {
        string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), UninstallPrepareRecoveryFileName);
        if (!File.Exists(path))
            return Fail("Ripristino preparazione disinstallazione: evidenza di recupero assente.", "RollbackIncomplete");
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            bool menus = doc.RootElement.TryGetProperty("menusEnabled", out JsonElement menusEl) && menusEl.GetBoolean();
            bool classes = doc.RootElement.TryGetProperty("extensionClasses", out JsonElement classEl) && classEl.GetBoolean();
            bool markerPresent = doc.RootElement.TryGetProperty("markerPresent", out JsonElement markerEl) && markerEl.GetBoolean();
            if (markerPresent && !File.Exists(FlixInstallLayout.ProductMarkerPath(roots)))
                return Fail("Ripristino preparazione: marker di ownership assente.", "RollbackIncomplete");
            if (doc.RootElement.TryGetProperty("preferencesBackup", out JsonElement prefsEl)
                && prefsEl.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(prefsEl.GetString())
                && File.Exists(prefsEl.GetString()!))
            {
                string dest = FlixInstallLayout.PreferencesPath(roots);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(prefsEl.GetString()!, dest, true);
            }
            string exe = Path.Combine(roots.PayloadRoot, "Flix.exe");
            if ((menus || classes) && registry != null && File.Exists(exe))
            {
                if (menus) ActivateAllMenus(exe, registry, roots);
                if (classes) ExtensionTypeClassRegistry.Install(registry);
            }
            else if ((menus || classes) && (registry == null || !File.Exists(exe)))
                return Fail("Ripristino preparazione: menu o classi non recuperabili.", "MenuRegistration");
            return new SetupOperationResult { Success = true, Message = "Preparazione disinstallazione ripristinata." };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Fail("Ripristino preparazione disinstallazione non riuscito: " + ex.Message, DiagnosticOf(ex));
        }
    }

    static void TryDeleteMarkerAndManifestInPlace(FlixInstallRoots roots)
    {
        foreach (string relative in new[] { FlixInstallLayout.ProductMarkerFileName, FlixInstallLayout.PayloadManifestFileName })
        {
            string path = Path.Combine(roots.PayloadRoot, relative);
            if (!FileExistsNoFollow(path) || IsReparsePoint(path)) continue;
            try { DeleteVerifiedFile(path, roots.PayloadRoot); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    static SetupOperationResult UpdateUnlocked(FlixInstallRoots roots, string sourcePayload, IRegistryStore? registry)
    {
        string backupRoot = Path.Combine(FlixInstallLayout.BackupDirectory(roots), "pre-update-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
        string exePath = Path.Combine(roots.PayloadRoot, "Flix.exe");
        bool menusEnabled = FlixOwnership.ResolveContextMenuActivation(roots, registry, exePath, false).RegisterMenus;
        var backup = BackupOwnedPayload(roots.PayloadRoot, backupRoot);
        try
        {
            var result = InstallUnlocked(roots, sourcePayload, null, menusEnabled, false);
            if (!result.Success)
            {
                RestoreOwnedPayload(backup, roots.PayloadRoot, backupRoot);
                return Fail("Aggiornamento fallito; ripristino best-effort dal backup. " + result.Message, result.Diagnostic);
            }
            string dllPath = Path.Combine(roots.PayloadRoot, "Flix.dll");
            if (!File.Exists(dllPath) || new FileInfo(dllPath).Length < 50_000)
            {
                RestoreOwnedPayload(backup, roots.PayloadRoot, backupRoot);
                return Fail("Aggiornamento rifiutato: Flix.dll non valida. Ripristino best-effort eseguito.", "OwnershipConflict");
            }
            if (menusEnabled && registry != null)
            {
                try { ActivateAllMenus(Path.Combine(roots.PayloadRoot, "Flix.exe"), registry, roots); }
                catch (IOException ex) { return Fail("Aggiornamento file ok ma ripristino menu fallito: " + ex.Message, "MenuRegistration"); }
            }
            WriteMarker(roots, menusEnabled);
            return new SetupOperationResult { Success = true, Message = "Aggiornamento completato con backup in " + backupRoot };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RestoreOwnedPayload(backup, roots.PayloadRoot, backupRoot);
            return Fail("Aggiornamento interrotto; ripristino best-effort. " + ex.Message, DiagnosticOf(ex));
        }
    }

    static SetupOperationResult CleanOwnedUserDataUnlocked(FlixInstallRoots roots, bool removeLogs)
    {
        EnsureNoReparse(roots.UserDataRoot);
        var plan = new UninstallPlan();
        var residualErrors = new List<string>();
        FlixOwnership.PlanOwnedUserResiduals(roots, plan.DeleteFiles, residualErrors, removeLogs);
        foreach (string residualError in residualErrors)
            plan.Add(residualError, residualError.Contains("Reparse", StringComparison.OrdinalIgnoreCase) ? "ReparsePoint" : "OwnershipConflict");
        if (plan.Errors.Count > 0)
            return Fail(string.Join(Environment.NewLine, plan.Errors) + Environment.NewLine + "Nessun dato utente owned è stato rimosso.", plan.Diagnostic);
        var deleteErrors = new List<string>();
        foreach (string path in plan.DeleteFiles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try { DeleteVerifiedFile(path, FlixOwnership.ContainmentRootFor(roots, path)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                deleteErrors.Add(path + ": " + ex.Message);
            }
        }
        if (deleteErrors.Count > 0)
            return Fail("Pulizia parziale dei dati utente: " + string.Join(" | ", deleteErrors), "PartialUninstall");
        var dirErrors = new List<string>();
        RemoveOwnedEmptyDirectories(FlixInstallLayout.StagingDirectory(roots), plan.DeleteFiles, dirErrors);
        RemoveOwnedEmptyDirectories(FlixInstallLayout.AcquiredEnginesRoot(roots), plan.DeleteFiles, dirErrors);
        RemoveOwnedEmptyDirectories(FlixInstallLayout.OwnershipDirectory(roots), plan.DeleteFiles, dirErrors);
        return new SetupOperationResult { Success = true, Message = "Dati utente di proprietà FLIX rimossi." };
    }

    static SetupOperationResult UninstallUnlocked(FlixInstallRoots roots, IRegistryStore? registry, bool removePreferences, bool removeLogs, string? sourcePayload, bool removeOwnedUserData = false)
    {
        if (!string.IsNullOrWhiteSpace(sourcePayload) && SameDirectory(sourcePayload, roots.PayloadRoot))
            return Fail("SourcePayload coincide con la directory da rimuovere. Rieseguire da un payload esterno.", "CoreInsideTree");
        if (IsExecutingInside(roots.PayloadRoot))
            return Fail("Il core in esecuzione appartiene all'albero da rimuovere. Rieseguire da un payload esterno.", "CoreInsideTree");

        EnsureNoReparse(roots.PayloadRoot);
        bool markerExists = File.Exists(FlixInstallLayout.ProductMarkerPath(roots));
        bool manifestExists = File.Exists(FlixInstallLayout.PayloadManifestPath(roots));
        bool binaries = File.Exists(Path.Combine(roots.PayloadRoot, "Flix.exe")) || File.Exists(Path.Combine(roots.PayloadRoot, "Flix.dll"));
        bool prefsPending = removePreferences && File.Exists(FlixInstallLayout.PreferencesPath(roots));
        bool logsPending = removeLogs && KnownLogsPresent(roots);
        if (!markerExists && !manifestExists && !binaries && !prefsPending && !logsPending)
            return new SetupOperationResult { Success = true, Message = "Nessuna installazione FLIX da rimuovere.", Idempotent = true };

        if (!manifestExists)
            return Fail("Manifesto assente: disinstallazione rifiutata. Nessun file è stato rimosso.", "ManifestMissing");
        if (!TryReadManifest(roots, out FlixPayloadManifest? manifest, out string manifestError, out string manifestDiagnostic) || manifest == null)
            return Fail(manifestError + " Nessun file è stato rimosso.", manifestDiagnostic);

        var plan = new UninstallPlan();
        foreach (FlixPayloadFileEntry entry in manifest.Files)
        {
            if (!TrySafeRelative(roots.PayloadRoot, entry.RelativePath, out string full, out string pathError))
            {
                plan.Add(pathError, pathError.Contains("fuori root", StringComparison.OrdinalIgnoreCase) || pathError.Contains("traversal", StringComparison.OrdinalIgnoreCase) || pathError.Contains("assoluto", StringComparison.OrdinalIgnoreCase) ? "PathOutsideRoot" : "ManifestCorrupt");
                continue;
            }
            if (IsManagedMetadata(entry.RelativePath)) continue;
            if (!entry.Owned) continue;
            if (!FileExistsNoFollow(full)) continue;
            if (IsReparsePoint(full))
            {
                plan.Add("Reparse point sul file owned: " + entry.RelativePath, "ReparsePoint");
                continue;
            }
            if (!ReparseFreeAncestors(roots.PayloadRoot, Path.GetDirectoryName(full)))
            {
                plan.Add("Reparse point sul percorso di " + entry.RelativePath, "ReparsePoint");
                continue;
            }
            if (string.IsNullOrWhiteSpace(entry.Sha256))
            {
                plan.Add("Hash assente, file preservato: " + entry.RelativePath, "OwnershipConflict");
                continue;
            }
            string actual;
            try { actual = Sha256Hex(full); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                string diagnostic = DiagnosticOf(ex);
                string detail = diagnostic == "FileLocked"
                    ? "File in uso: " + full + " — " + DescribeLock(full)
                    : "Hash non verificabile, file preservato: " + entry.RelativePath + " — " + ex.Message;
                plan.Add(detail, diagnostic);
                continue;
            }
            if (!actual.Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                plan.Add("Conflitto di ownership, file preservato: " + entry.RelativePath, "OwnershipConflict");
                continue;
            }
            if (!TryOpenExclusive(full, out string lockError, out string lockDiagnostic))
            {
                plan.Add(lockError, lockDiagnostic);
                continue;
            }
            plan.DeleteFiles.Add(full);
        }

        var acquiredErrors = new List<string>();
        FlixOwnership.PlanAcquiredDeletions(roots, plan.DeleteFiles, acquiredErrors);
        foreach (string acquiredError in acquiredErrors)
            plan.Add(acquiredError, acquiredError.Contains("Reparse", StringComparison.OrdinalIgnoreCase) ? "ReparsePoint" : "OwnershipConflict");

        if (removePreferences)
            PreflightOptionalFile(FlixInstallLayout.PreferencesPath(roots), roots.UserDataRoot, plan);
        if (removeLogs)
            PreflightLogs(roots, plan);
        if (plan.Errors.Count > 0)
            return Fail(string.Join(Environment.NewLine, plan.Errors) + Environment.NewLine + "Nessun file è stato rimosso e il registro non è stato modificato.", plan.Diagnostic);

        if (registry != null)
        {
            string exe = Path.Combine(roots.PayloadRoot, "Flix.exe");
            if (File.Exists(exe))
            {
                try
                {
                    DeactivateAllMenus(exe, registry);
                    ExtensionTypeClassRegistry.Remove(registry);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return Fail("Rimozione menu non completata: " + ex.Message + " Nessun file è stato cancellato. Manifesto conservato.", "PartialUninstall");
                }
            }
        }

        var deleted = new List<string>();
        var deleteErrors = new List<string>();
        foreach (string path in plan.DeleteFiles)
        {
            try
            {
                DeleteVerifiedFile(path, FlixOwnership.ContainmentRootFor(roots, path));
                deleted.Add(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                deleteErrors.Add(path + ": " + ex.Message);
            }
        }
        if (deleteErrors.Count > 0)
            return Fail("Disinstallazione parziale. File non rimossi: " + string.Join(" | ", deleteErrors) + " Manifesto e marker conservati.", "PartialUninstall");

        var directoryErrors = new List<string>();
        RemoveOwnedEmptyDirectories(roots.PayloadRoot, deleted, directoryErrors);
        RemoveOwnedEmptyDirectories(FlixInstallLayout.AcquiredEnginesRoot(roots), deleted, directoryErrors);
        RemoveOwnedEmptyDirectories(FlixInstallLayout.OwnershipDirectory(roots), deleted, directoryErrors);
        if (directoryErrors.Count > 0)
            return Fail("File owned rimossi ma directory non ripulite: " + string.Join(" | ", directoryErrors) + " Manifesto conservato.", "PartialUninstall");

        if (removePreferences && File.Exists(FlixInstallLayout.PreferencesPath(roots)))
        {
            try { DeleteVerifiedFile(FlixInstallLayout.PreferencesPath(roots), roots.UserDataRoot); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Fail("Payload rimosso ma preferenze non cancellate: " + ex.Message + " Manifesto conservato.", "PartialUninstall");
            }
        }
        if (removeLogs)
        {
            try { RemoveKnownLogs(roots); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Fail("Payload rimosso ma log owned non cancellati: " + ex.Message + " Manifesto conservato.", "PartialUninstall");
            }
        }

        try
        {
            DeleteVerifiedFile(FlixInstallLayout.PayloadManifestPath(roots), roots.PayloadRoot);
            if (File.Exists(FlixInstallLayout.ProductMarkerPath(roots)))
                DeleteVerifiedFile(FlixInstallLayout.ProductMarkerPath(roots), roots.PayloadRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("File owned rimossi ma marker o manifesto ancora presenti: " + ex.Message, "PartialUninstall");
        }
        if (FlixOwnership.AnyCommittedAcquiredFilesRemain(roots))
            return Fail("Disinstallazione parziale: motori acquisiti di proprietà FLIX ancora presenti.", "PartialUninstall");
        if (removeOwnedUserData)
        {
            var clean = CleanOwnedUserDataUnlocked(roots, removeLogs);
            if (!clean.Success) return clean;
        }
        return new SetupOperationResult { Success = true, Message = "Disinstallazione selettiva completata." };
    }

    static void PreflightOptionalFile(string path, string root, UninstallPlan plan)
    {
        if (!FileExistsNoFollow(path)) return;
        if (!IsSameOrInside(root, path))
        {
            plan.Add("Percorso fuori root: " + path, "PathOutsideRoot");
            return;
        }
        if (IsReparsePoint(path) || !ReparseFreeAncestors(root, Path.GetDirectoryName(path)))
        {
            plan.Add("Reparse point: " + path, "ReparsePoint");
            return;
        }
        if (!TryOpenExclusive(path, out string error, out string diagnostic))
            plan.Add(error, diagnostic);
    }

    static SetupOperationResult PruneUninstallResidualsUnlocked(FlixInstallRoots roots, bool removeLogs)
    {
        EnsureNoReparse(roots.UserDataRoot);
        if (removeLogs)
            Environment.SetEnvironmentVariable("FLIX_INSTALLER_DIAGNOSTICS_DISABLED", "1");
        try
        {
            bool guided = false;
            bool removePrefs = false;
            bool removeOwned = false;
            bool dropLogs = removeLogs;
            if (!InstallerTransaction.TryReadTransaction(roots, out InstallerTransaction.InstallerTransactionState? state, out string readError))
                return Fail("Prune rifiutato: " + readError, "RecoveryRequired");
            if (state != null && InstallerTxnContract.IsUnresolvedPhase(state.Phase))
            {
                bool committed = InstallerTxnContract.IsCommitPersistedPhase(state.Phase)
                    || string.Equals(state.CommitDecision, "accepted", StringComparison.OrdinalIgnoreCase);
                if (!committed || !string.Equals(state.Kind, "uninstall", StringComparison.OrdinalIgnoreCase))
                    return Fail("Prune rifiutato: transazione irrisolta non committed.", "RecoveryRequired");
                guided = true;
                removePrefs = state.RemovePreferencesIntended;
                dropLogs = state.RemoveLogsIntended;
                removeOwned = state.RemoveOwnedUserDataIntended;
                var released = InstallerTransaction.TryCompleteCommittedCleanup(roots);
                if (!released.Success && released.Diagnostic != "ResidualsPending")
                    return released;
                if (InstallerTransaction.HasUnresolvedTransaction(roots) && !File.Exists(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName))
                    && !File.Exists(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName + ".bak")))
                    return Fail("Prune: journal rimosso prima della conclusione dei residui.", "CleanupIncomplete");
            }
            if (removePrefs)
            {
                string prefs = FlixInstallLayout.PreferencesPath(roots);
                if (File.Exists(prefs) && !IsReparsePoint(prefs))
                    DeleteVerifiedFile(prefs, roots.UserDataRoot);
            }
            if (dropLogs)
                RemoveKnownLogs(roots);
            if (removeOwned)
            {
                var acquiredErrors = new List<string>();
                var acquired = new List<string>();
                FlixOwnership.PlanAcquiredDeletions(roots, acquired, acquiredErrors);
                if (acquiredErrors.Count > 0)
                    return Fail(string.Join(" | ", acquiredErrors), "OwnershipConflict");
                foreach (string path in acquired)
                    DeleteVerifiedFile(path, FlixOwnership.ContainmentRootFor(roots, path));
            }
            if (guided)
            {
                var finalized = InstallerTransaction.FinalizeCommittedJournal(roots);
                if (!finalized.Success) return finalized;
            }
            if (dropLogs || removeOwned)
            {
                var purge = PurgeInstallerOwnedResiduals(roots, dropLogs, removeOwned);
                if (!purge.Success) return purge;
            }
            else if (dropLogs)
            {
                RemoveKnownLogs(roots);
            }
            TryDeleteMarkerAndManifestInPlace(roots);
            if (File.Exists(FlixInstallLayout.ProductMarkerPath(roots)) || File.Exists(FlixInstallLayout.PayloadManifestPath(roots)))
                return Fail("Prune: marker o manifesto ancora presenti. Nessun falso successo.", "PartialUninstall");
            if (removeOwned)
                TryPruneOwnedUserDataEmptyDirectories(roots);
            return new SetupOperationResult { Success = true, Message = "Residui installer owned ripuliti.", Idempotent = true };
        }
        finally
        {
            if (removeLogs)
                Environment.SetEnvironmentVariable("FLIX_INSTALLER_DIAGNOSTICS_DISABLED", null);
        }
    }

    static SetupOperationResult PurgeInstallerOwnedResiduals(FlixInstallRoots roots, bool removeLogs, bool removeOwnedUserData)
    {
        try
        {
            if (InstallerTransaction.HasUnresolvedTransaction(roots))
                return Fail("Pulizia residui rifiutata: journal transazionale ancora irrisolto.", "RecoveryRequired");
            if (removeLogs || removeOwnedUserData)
            {
                RemoveTransactionalDiagnostics(roots, removeLogs || removeOwnedUserData);
                RemovePayloadInstallerResiduals(roots);
            }
            if (removeOwnedUserData)
            {
                InstallerTransaction.PruneEphemeralBackupDirectories(roots);
                TryDeleteDirectory(FlixInstallLayout.BackupDirectory(roots));
                TryPruneOwnedUserDataEmptyDirectories(roots);
            }
            return new SetupOperationResult { Success = true, Message = "Pulizia residui installer eseguita." };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("Residui installer non rimossi: " + ex.Message, "PartialUninstall");
        }
    }

    static void TryPruneOwnedUserDataEmptyDirectories(FlixInstallRoots roots)
    {
        string[] ownedRoots =
        [
            FlixInstallLayout.StagingDirectory(roots),
            FlixInstallLayout.AcquiredEnginesRoot(roots),
            FlixInstallLayout.OwnershipDirectory(roots),
            FlixInstallLayout.TransactionalDiagnosticsDirectory(roots),
            FlixInstallLayout.LogsDirectory(roots),
            FlixInstallLayout.BackupDirectory(roots)
        ];
        var errors = new List<string>();
        foreach (string owned in ownedRoots)
            RemoveOwnedEmptyDirectories(owned, [], errors);
        string userRoot = roots.UserDataRoot;
        if (Directory.Exists(userRoot) && !IsReparsePoint(userRoot) && !Directory.EnumerateFileSystemEntries(userRoot).Any())
        {
            try { Directory.Delete(userRoot, false); }
            catch (IOException ex) { errors.Add(ex.Message); }
        }
    }

    static void PreflightLogs(FlixInstallRoots roots, UninstallPlan plan)
    {
        string logs = FlixInstallLayout.LogsDirectory(roots);
        if (!Directory.Exists(logs)) return;
        if (IsReparsePoint(logs) || !ReparseFreeAncestors(roots.UserDataRoot, logs))
        {
            plan.Add("Reparse point nella cartella log.", "ReparsePoint");
            return;
        }
        foreach (string name in KnownLogFiles)
            PreflightOptionalFile(Path.Combine(logs, name), roots.UserDataRoot, plan);
        foreach (string name in UserDataInstallerLogFiles)
            PreflightOptionalFile(Path.Combine(logs, name), roots.UserDataRoot, plan);
        foreach (string name in PayloadInstallerLogFiles)
        {
            string payloadLog = Path.Combine(roots.PayloadRoot, "logs", name);
            if (!FileExistsNoFollow(payloadLog)) continue;
            if (IsReparsePoint(payloadLog) || !IsSameOrInside(roots.PayloadRoot, payloadLog)) continue;
            if (!TryOpenExclusive(payloadLog, out string error, out string diagnostic))
            {
                plan.Add(error, diagnostic);
                continue;
            }
            plan.DeleteFiles.Add(payloadLog);
        }
    }

    static bool KnownLogsPresent(FlixInstallRoots roots)
    {
        string logs = FlixInstallLayout.LogsDirectory(roots);
        return KnownLogFiles.Any(name => File.Exists(Path.Combine(logs, name)));
    }

    static void RemoveKnownLogs(FlixInstallRoots roots)
    {
        string logs = FlixInstallLayout.LogsDirectory(roots);
        if (!Directory.Exists(logs)) return;
        if (IsReparsePoint(logs)) throw new IOException("Reparse point nella cartella log.");
        foreach (string name in KnownLogFiles.Concat(UserDataInstallerLogFiles).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string path = Path.Combine(logs, name);
            if (!FileExistsNoFollow(path)) continue;
            DeleteVerifiedFile(path, roots.UserDataRoot);
        }
        if (IsReparsePoint(logs)) return;
        if (!Directory.EnumerateFileSystemEntries(logs).Any())
            Directory.Delete(logs, false);
    }

    static void RemoveTransactionalDiagnostics(FlixInstallRoots roots, bool removeInstallerReport)
    {
        if (InstallerTransaction.HasUnresolvedTransaction(roots))
            throw new IOException("Diagnostica transazionale attiva non eliminabile: journal irrisolto.");
        string txn = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
        if (!Directory.Exists(txn)) return;
        if (IsReparsePoint(txn)) throw new IOException("Reparse point nella diagnostica transazionale.");
        foreach (string name in new[]
        {
            "installer-inno.log",
            "sparse-unregister.json",
            SparseTransactionIo.RegisterResultFileName,
            UninstallPrepareRecoveryFileName,
            InstallerTransaction.StateFileName,
            InstallerTransaction.DistributionCopyFileName,
            SparseObservationIo.ObservationFileName
        })
        {
            string path = Path.Combine(txn, name);
            if (!FileExistsNoFollow(path)) continue;
            DeleteVerifiedFile(path, roots.UserDataRoot);
        }
        if (removeInstallerReport)
        {
            string report = InstallerDiagnostic.ReportPath(roots);
            if (FileExistsNoFollow(report) && !IsReparsePoint(report))
                DeleteVerifiedFile(report, roots.UserDataRoot);
        }
        if (!Directory.EnumerateFileSystemEntries(txn).Any())
            Directory.Delete(txn, false);
    }

    static void RemovePayloadInstallerResiduals(FlixInstallRoots roots)
    {
        string logs = Path.Combine(roots.PayloadRoot, "logs");
        if (!Directory.Exists(logs)) return;
        if (IsReparsePoint(logs)) throw new IOException("Reparse point nella cartella log del payload.");
        foreach (string name in PayloadInstallerLogFiles)
        {
            string path = Path.Combine(logs, name);
            if (!FileExistsNoFollow(path)) continue;
            if (!TryOpenExclusive(path, out _, out _)) continue;
            DeleteVerifiedFile(path, roots.PayloadRoot);
        }
        if (!Directory.EnumerateFileSystemEntries(logs).Any())
            Directory.Delete(logs, false);
    }

    static void RollbackConfigureArtifacts(FlixInstallRoots roots, IRegistryStore? registry, string installExe, bool prefsCreated, bool markerExisted)
    {
        if (registry != null && File.Exists(installExe))
        {
            try
            {
                DeactivateAllMenus(installExe, registry);
                ExtensionTypeClassRegistry.Remove(registry);
            }
            catch (IOException) { }
        }
        if (prefsCreated) TryRemovePreferencesCreated(roots);
        if (!markerExisted && File.Exists(FlixInstallLayout.ProductMarkerPath(roots)))
        {
            try { DeleteVerifiedFile(FlixInstallLayout.ProductMarkerPath(roots), roots.PayloadRoot); }
            catch (IOException) { }
        }
        if (!markerExisted && File.Exists(FlixInstallLayout.PayloadManifestPath(roots)))
        {
            try { DeleteVerifiedFile(FlixInstallLayout.PayloadManifestPath(roots), roots.PayloadRoot); }
            catch (IOException) { }
        }
    }

    static void CopyOwnedPayload(string source, string destination)
    {
        foreach (string file in ListFilesFailClosed(source))
        {
            string relative = Path.GetRelativePath(source, file);
            if (!TrySafeRelative(destination, relative, out string target, out string error))
                throw new IOException(error);
            if (!ReparseFreeAncestors(destination, Path.GetDirectoryName(target)))
                throw new IOException("Reparse point nella destinazione: " + target);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
    }

    static bool IsForeignPreserved(string relative, string payloadRoot) =>
        FlixOwnership.IsToolsForeignPreserved(relative, new FlixInstallRoots(payloadRoot, payloadRoot));

    static bool IsManagedMetadata(string relative) => FlixOwnership.IsManagedInstallMetadata(relative);

    static bool IsOwnedTarget(string payloadRoot, string relative)
    {
        var roots = new FlixInstallRoots(payloadRoot, payloadRoot);
        if (FlixOwnership.ClassifyRelativePath(relative, roots) == FlixPathOwnershipKind.AcquiredOwned)
            return true;
        if (!TryReadManifest(roots, out FlixPayloadManifest? manifest, out _, out _) || manifest == null)
            return false;
        string needle = relative.Replace('\\', '/');
        return manifest.Files.Any(entry => entry.Owned && entry.RelativePath.Replace('\\', '/').Equals(needle, StringComparison.OrdinalIgnoreCase));
    }

    static void ValidateStagedPayload(string stagedPayload, string sourcePayload)
    {
        string manifestPath = Path.Combine(sourcePayload, FlixInstallLayout.PayloadManifestFileName);
        if (!File.Exists(manifestPath)) return;
        FlixPayloadManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<FlixPayloadManifest>(File.ReadAllText(manifestPath), JsonOptions())
                ?? throw new IOException("Manifesto sorgente non valido.");
        }
        catch (JsonException) { throw new IOException("Manifesto sorgente corrotto."); }
        if (!string.Equals(manifest.Product, "FLIX", StringComparison.Ordinal) || !string.Equals(manifest.SchemaVersion, "1", StringComparison.Ordinal))
            throw new IOException("Manifesto sorgente non valido.");
        foreach (FlixPayloadFileEntry entry in manifest.Files.Where(file => file.Owned && !IsManagedMetadata(file.RelativePath)))
        {
            if (!TrySafeRelative(stagedPayload, entry.RelativePath, out string path, out string error))
                throw new IOException(error);
            if (!File.Exists(path)) throw new IOException("Payload incompleto: " + entry.RelativePath);
            if (IsReparsePoint(path)) throw new IOException("Reparse point nella sorgente: " + entry.RelativePath);
            if (string.IsNullOrWhiteSpace(entry.Sha256) || !Sha256Hex(path).Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Hash non corrispondente: " + entry.RelativePath);
        }
    }

    static void PreflightDestination(string stagedPayload, string destination)
    {
        EnsureNoReparse(destination);
        foreach (string file in ListFilesFailClosed(stagedPayload))
        {
            string relative = Path.GetRelativePath(stagedPayload, file);
            if (IsManagedMetadata(relative)) continue;
            if (!TrySafeRelative(destination, relative, out string target, out string error))
                throw new IOException(error);
            if (!ReparseFreeAncestors(destination, Path.GetDirectoryName(target)))
                throw new IOException("Reparse point nella destinazione: " + target);
            if (!FileExistsNoFollow(target)) continue;
            if (IsReparsePoint(target)) throw new IOException("Reparse point nella destinazione: " + target);
            if (!IsOwnedTarget(destination, relative) && !IsForeignPreserved(relative, destination))
                throw new IOException("Collisione con file non di proprietà FLIX: " + relative);
            if (IsOwnedTarget(destination, relative) && !TryOpenExclusive(target, out string lockError, out _))
                throw new IOException(lockError);
        }
    }

    static void BackupDestinationSnapshot(string stagedPayload, string destination, InstallJournal journal)
    {
        foreach (string file in ListFilesFailClosed(stagedPayload))
        {
            string relative = Path.GetRelativePath(stagedPayload, file);
            if (IsManagedMetadata(relative)) continue;
            if (!TrySafeRelative(destination, relative, out string target, out string error))
                throw new IOException(error);
            if (!FileExistsNoFollow(target) || IsForeignPreserved(relative, destination) && !IsOwnedTarget(destination, relative)) continue;
            if (!TrySafeRelative(journal.BackupRoot, relative, out string backup, out string backupError))
                throw new IOException(backupError);
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
            File.Copy(target, backup, true);
            journal.Overwritten.Add((target, backup));
        }
        string manifest = FlixInstallLayout.PayloadManifestPath(new FlixInstallRoots(destination, destination));
        if (FileExistsNoFollow(manifest) && !IsReparsePoint(manifest))
        {
            journal.ManifestExisted = true;
            journal.ManifestBackup = Path.Combine(journal.BackupRoot, FlixInstallLayout.PayloadManifestFileName);
            File.Copy(manifest, journal.ManifestBackup, true);
        }
    }

    static void PromoteStagedPayload(string stagedPayload, string destination, InstallJournal journal)
    {
        var overwritten = new HashSet<string>(journal.Overwritten.Select(pair => pair.Target), StringComparer.OrdinalIgnoreCase);
        foreach (string file in ListFilesFailClosed(stagedPayload))
        {
            string relative = Path.GetRelativePath(stagedPayload, file);
            if (IsManagedMetadata(relative)) continue;
            if (IsForeignPreserved(relative, destination) && FileExistsNoFollow(Path.Combine(destination, relative)) && !IsOwnedTarget(destination, relative))
                continue;
            if (!TrySafeRelative(destination, relative, out string target, out string error))
                throw new IOException(error);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (FileExistsNoFollow(target))
            {
                FileAttributes attrs = File.GetAttributes(target);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(target, attrs & ~FileAttributes.ReadOnly);
            }
            File.Copy(file, target, true);
            if (!overwritten.Contains(target)) journal.Created.Add(target);
            journal.Promoted = true;
        }
    }

    static void BackupAndWriteManifest(FlixInstallRoots roots, string sourcePayload, InstallJournal journal) =>
        WriteManifest(roots, sourcePayload);

    static string? RollbackInstall(FlixInstallRoots roots, InstallJournal journal)
    {
        var errors = new List<string>();
        foreach (string created in journal.Created)
        {
            try
            {
                if (FileExistsNoFollow(created)) DeleteVerifiedFile(created, roots.PayloadRoot);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(ex.Message); }
        }
        foreach ((string target, string backup) in journal.Overwritten)
        {
            try
            {
                if (!File.Exists(backup)) { errors.Add("Backup assente: " + target); continue; }
                if (IsReparsePoint(target)) { errors.Add("Reparse point: " + target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(backup, target, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(ex.Message); }
        }
        string manifestPath = FlixInstallLayout.PayloadManifestPath(roots);
        try
        {
            if (journal.ManifestExisted && journal.ManifestBackup != null && File.Exists(journal.ManifestBackup))
                File.Copy(journal.ManifestBackup, manifestPath, true);
            else if (journal.ManifestWritten && FileExistsNoFollow(manifestPath) && !IsReparsePoint(manifestPath))
                File.Delete(manifestPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(ex.Message); }
        if (journal.PreferencesCreated)
        {
            try
            {
                string prefs = FlixInstallLayout.PreferencesPath(roots);
                if (FileExistsNoFollow(prefs) && !IsReparsePoint(prefs)) File.Delete(prefs);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(ex.Message); }
        }
        RemoveOwnedEmptyDirectories(roots.PayloadRoot, journal.Created, errors);
        if (journal.PayloadRootCreated && Directory.Exists(roots.PayloadRoot) && !IsReparsePoint(roots.PayloadRoot) && !Directory.EnumerateFileSystemEntries(roots.PayloadRoot).Any())
        {
            try { Directory.Delete(roots.PayloadRoot, false); }
            catch (IOException ex) { errors.Add(ex.Message); }
        }
        return errors.Count == 0 ? null : string.Join(" | ", errors);
    }

    static List<string> BackupOwnedPayload(string payloadRoot, string backupRoot)
    {
        Directory.CreateDirectory(backupRoot);
        if (!TryReadManifest(new FlixInstallRoots(payloadRoot, payloadRoot), out FlixPayloadManifest? manifest, out string error, out _) || manifest == null)
            throw new IOException(error);
        var copied = new List<string>();
        foreach (FlixPayloadFileEntry entry in manifest.Files.Where(file => file.Owned && !IsManagedMetadata(file.RelativePath)))
        {
            if (!TrySafeRelative(payloadRoot, entry.RelativePath, out string source, out _)) continue;
            if (!FileExistsNoFollow(source) || IsReparsePoint(source)) continue;
            if (!TrySafeRelative(backupRoot, entry.RelativePath, out string target, out string pathError))
                throw new IOException(pathError);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
            copied.Add(entry.RelativePath);
        }
        return copied;
    }

    static void RestoreOwnedPayload(List<string> relativePaths, string payloadRoot, string backupRoot)
    {
        foreach (string relative in relativePaths)
        {
            if (!TrySafeRelative(backupRoot, relative, out string source, out _)) continue;
            if (!File.Exists(source) || IsReparsePoint(source)) continue;
            if (!TrySafeRelative(payloadRoot, relative, out string target, out string error))
                throw new IOException(error);
            if (IsReparsePoint(target)) throw new IOException("Reparse point nella destinazione: " + target);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    static void RemoveOwnedEmptyDirectories(string root, IEnumerable<string> deletedFiles, List<string> errors)
    {
        if (!Directory.Exists(root) || IsReparsePoint(root)) return;
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in deletedFiles)
        {
            string? dir = Path.GetDirectoryName(file);
            while (!string.IsNullOrEmpty(dir) && IsStrictlyInside(root, dir))
            {
                dirs.Add(dir);
                dir = Path.GetDirectoryName(dir);
            }
        }
        foreach (string dir in dirs.OrderByDescending(path => path.Length))
        {
            try
            {
                if (!Directory.Exists(dir) || IsReparsePoint(dir) || !IsStrictlyInside(root, dir)) continue;
                if (Directory.EnumerateFileSystemEntries(dir).Any()) continue;
                Directory.Delete(dir, false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add(ex.Message); }
        }
    }

    internal static void DeleteVerifiedFilePublic(string path, string root) => DeleteVerifiedFile(path, root);

    internal static List<string> BackupOwnedPayloadPublic(string payloadRoot, string backupRoot) =>
        BackupOwnedPayload(payloadRoot, backupRoot);

    internal static void RestoreOwnedPayloadPublic(List<string> relativePaths, string payloadRoot, string backupRoot) =>
        RestoreOwnedPayload(relativePaths, payloadRoot, backupRoot);

    internal static List<string> ListBackedUpRelativePaths(string backupRoot)
    {
        var relative = new List<string>();
        foreach (string file in ListFilesFailClosed(backupRoot))
            relative.Add(Path.GetRelativePath(backupRoot, file));
        return relative;
    }

    internal static void DeactivateAllMenusPublic(string exe, IRegistryStore registry) => DeactivateAllMenus(exe, registry);

    internal static bool IsReparsePointPublic(string path) => IsReparsePoint(path);

    internal static bool TrySafeRelativePublic(string root, string relative, out string full, out string error) =>
        TrySafeRelative(root, relative, out full, out error);

    internal static string Sha256HexPublic(string path) => Sha256Hex(path);

    internal static bool TryOpenExclusivePublic(string path, out string error, out string diagnostic) =>
        TryOpenExclusive(path, out error, out diagnostic);

    internal static bool IsExecutingInsidePublic(string payloadRoot) => IsExecutingInside(payloadRoot);

    internal static List<string> ListFilesFailClosedPublic(string root) => ListFilesFailClosed(root);

    internal static void TryDeleteDirectoryPublic(string path) => TryDeleteDirectory(path);

    internal static void WriteMarkerPublic(FlixInstallRoots roots, bool menusEnabled) => WriteMarker(roots, menusEnabled);

    internal static FlixInstallMarker? ReadMarkerPublic(FlixInstallRoots roots) => ReadMarker(roots);

    static void WriteMarker(FlixInstallRoots roots, bool menusEnabled)
    {
        var marker = new FlixInstallMarker
        {
            InstalledUtc = DateTime.UtcNow.ToString("O"),
            PayloadVersion = typeof(SetupManagerCore).Assembly.GetName().Version?.ToString(),
            ContextMenusEnabled = menusEnabled
        };
        File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), JsonSerializer.Serialize(marker, JsonOptions()));
    }

    static FlixInstallMarker? ReadMarker(FlixInstallRoots roots)
    {
        string path = FlixInstallLayout.ProductMarkerPath(roots);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<FlixInstallMarker>(File.ReadAllText(path), JsonOptions()); }
        catch (JsonException) { return null; }
    }

    static void WriteManifest(FlixInstallRoots roots, string sourcePayload)
    {
        var files = new List<FlixPayloadFileEntry>();
        foreach (string file in ListFilesFailClosed(sourcePayload))
        {
            string relative = Path.GetRelativePath(sourcePayload, file).Replace('\\', '/');
            if (IsManagedMetadata(relative)) continue;
            files.Add(new FlixPayloadFileEntry
            {
                RelativePath = relative,
                Sha256 = Sha256Hex(file),
                Owned = FlixOwnership.IsPayloadDistributionOwned(relative, roots)
            });
        }
        var manifest = new FlixPayloadManifest { Files = files };
        File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), JsonSerializer.Serialize(manifest, JsonOptions()));
    }

    static bool TryReadManifest(FlixInstallRoots roots, out FlixPayloadManifest? manifest, out string error, out string diagnostic)
    {
        manifest = null;
        error = "";
        diagnostic = "";
        string path = FlixInstallLayout.PayloadManifestPath(roots);
        if (!File.Exists(path))
        {
            error = "Manifesto assente.";
            diagnostic = "ManifestMissing";
            return false;
        }
        if (IsReparsePoint(path))
        {
            error = "Il manifesto è un reparse point.";
            diagnostic = "ReparsePoint";
            return false;
        }
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "Manifesto non leggibile: " + ex.Message;
            diagnostic = DiagnosticOf(ex);
            return false;
        }
        try { manifest = JsonSerializer.Deserialize<FlixPayloadManifest>(text, JsonOptions()); }
        catch (JsonException)
        {
            error = "Manifesto corrotto.";
            diagnostic = "ManifestCorrupt";
            return false;
        }
        if (manifest?.Files == null || !string.Equals(manifest.Product, "FLIX", StringComparison.Ordinal) || !string.Equals(manifest.SchemaVersion, "1", StringComparison.Ordinal))
        {
            manifest = null;
            error = "Manifesto non valido.";
            diagnostic = "ManifestCorrupt";
            return false;
        }
        return true;
    }

    static List<string> VerifyManifest(string payloadRoot, FlixPayloadManifest manifest)
    {
        var problems = new List<string>();
        foreach (FlixPayloadFileEntry entry in manifest.Files.Where(file => file.Owned && !IsManagedMetadata(file.RelativePath)))
        {
            if (!TrySafeRelative(payloadRoot, entry.RelativePath, out string path, out string error))
            {
                problems.Add(error);
                continue;
            }
            if (IsReparsePoint(path)) { problems.Add("Reparse point: " + entry.RelativePath); continue; }
            if (!File.Exists(path)) problems.Add("Mancante: " + entry.RelativePath);
            else if (string.IsNullOrWhiteSpace(entry.Sha256) || !Sha256Hex(path).Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
                problems.Add("Hash diverso: " + entry.RelativePath);
        }
        return problems;
    }

    static bool PreservePreferences(FlixInstallRoots roots)
    {
        string path = FlixInstallLayout.PreferencesPath(roots);
        if (File.Exists(path)) return false;
        var defaults = new Dictionary<string, object> { ["contextMenus"] = true, ["schemaVersion"] = 1 };
        File.WriteAllText(path, JsonSerializer.Serialize(defaults, JsonOptions()));
        return true;
    }

    static void DeleteVerifiedFile(string path, string root)
    {
        if (!FileExistsNoFollow(path)) return;
        if (!IsSameOrInside(root, path)) throw new IOException("Percorso fuori root: " + path);
        if (IsReparsePoint(path)) throw new IOException("Reparse point: " + path);
        if (!ReparseFreeAncestors(root, Path.GetDirectoryName(path))) throw new IOException("Reparse point sul percorso: " + path);
        FileAttributes attrs = File.GetAttributes(path);
        if ((attrs & FileAttributes.ReadOnly) != 0)
            File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
        File.Delete(path);
        if (File.Exists(path)) throw new IOException("File ancora presente dopo la cancellazione: " + path);
    }

    static List<string> ListFilesFailClosed(string root)
    {
        var files = new List<string>();
        var stack = new Stack<string>();
        stack.Push(Path.GetFullPath(root));
        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            if (IsReparsePoint(dir)) throw new IOException("Reparse point: " + dir);
            foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
            {
                if (IsReparsePoint(entry)) throw new IOException("Reparse point: " + entry);
                if ((File.GetAttributes(entry) & FileAttributes.Directory) != 0) stack.Push(entry);
                else files.Add(entry);
            }
        }
        return files;
    }

    static void EnsureNoReparse(string path)
    {
        string full = Path.GetFullPath(path);
        var info = new DirectoryInfo(full);
        for (DirectoryInfo? current = info; current != null; current = current.Parent)
        {
            if (!current.Exists) continue;
            FileAttributes attrs;
            try { attrs = current.Attributes; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException("Impossibile verificare reparse point: " + current.FullName + " — " + ex.Message, ex);
            }
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse point: " + current.FullName);
        }
    }

    static bool ReparseFreeAncestors(string root, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        string current = Path.GetFullPath(path);
        while (IsSameOrInside(rootFull, current))
        {
            if (Directory.Exists(current) && IsReparsePoint(current)) return false;
            if (current.Equals(rootFull, StringComparison.OrdinalIgnoreCase)) break;
            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || parent.Equals(current, StringComparison.OrdinalIgnoreCase)) break;
            current = parent;
        }
        return true;
    }

    static bool TrySafeRelative(string root, string relative, out string full, out string error)
    {
        full = "";
        error = "";
        if (string.IsNullOrWhiteSpace(relative)) { error = "Percorso relativo vuoto."; return false; }
        string norm = relative.Replace('/', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(norm) || norm.Contains(':') || norm.StartsWith('\\') || norm.StartsWith('/'))
        {
            error = "Percorso assoluto non consentito: " + relative;
            return false;
        }
        foreach (string segment in norm.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment is "." or "..") { error = "Path traversal: " + relative; return false; }
            if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { error = "Percorso non valido: " + relative; return false; }
        }
        full = Path.GetFullPath(Path.Combine(Path.GetFullPath(root), norm));
        if (!IsSameOrInside(root, full)) { error = "Percorso fuori root: " + relative; return false; }
        return true;
    }

    static bool IsSameOrInside(string root, string path)
    {
        string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string pathFull = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return pathFull.Equals(rootFull, StringComparison.OrdinalIgnoreCase)
            || pathFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsStrictlyInside(string root, string path) =>
        IsSameOrInside(root, path) && !SameDirectory(root, path);

    static bool SameDirectory(string left, string right) =>
        Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Equals(Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    static bool IsExecutingInside(string payloadRoot)
    {
        string?[] candidates =
        [
            AppContext.BaseDirectory,
            Path.GetDirectoryName(Environment.ProcessPath),
            Path.GetDirectoryName(typeof(SetupManagerCore).Assembly.Location)
        ];
        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            try
            {
                if (IsSameOrInside(payloadRoot, candidate)) return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
        }
        return false;
    }

    static bool FileExistsNoFollow(string path)
    {
        try { File.GetAttributes(path); return (File.GetAttributes(path) & FileAttributes.Directory) == 0; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    static bool TryOpenExclusive(string path, out string error, out string diagnostic)
    {
        error = "";
        diagnostic = "";
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        }
        catch (UnauthorizedAccessException ex)
        {
            error = "Accesso negato: " + path + " — " + ex.Message;
            diagnostic = "AccessDenied";
            return false;
        }
        catch (IOException ex)
        {
            error = "File in uso: " + path + " — " + DescribeLock(path) + " (" + ex.Message + ")";
            diagnostic = "FileLocked";
            return false;
        }
    }

    static string DescribeLock(string path)
    {
        try
        {
            var key = new StringBuilder(Guid.NewGuid().ToString("N"), 64);
            if (RmStartSession(out uint session, 0, key) != 0) return "processo non identificato";
            try
            {
                if (RmRegisterResources(session, 1, [path], 0, IntPtr.Zero, 0, IntPtr.Zero) != 0)
                    return "processo non identificato";
                uint needed = 0, count = 0, reasons = 0;
                int rc = RmGetList(session, out needed, ref count, null, ref reasons);
                if (rc != 234 || needed == 0) return "processo non identificato";
                var infos = new RmProcessInfo[needed];
                count = needed;
                if (RmGetList(session, out needed, ref count, infos, ref reasons) != 0) return "processo non identificato";
                var names = new List<string>();
                for (int i = 0; i < count; i++)
                {
                    int pid = infos[i].Process.ProcessId;
                    if (pid == Environment.ProcessId) continue;
                    string name = string.IsNullOrWhiteSpace(infos[i].AppName) ? "sconosciuto" : infos[i].AppName;
                    names.Add(name + " pid " + pid);
                }
                return names.Count == 0 ? "processo non identificato" : string.Join(", ", names);
            }
            finally { RmEndSession(session); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EntryPointNotFoundException or DllNotFoundException)
        {
            return "processo non identificato";
        }
    }

    static void CleanupEmptyInstallStaging(string stagingRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(stagingRoot) || !Directory.Exists(stagingRoot) || IsReparsePoint(stagingRoot)) return;
            foreach (string dir in Directory.EnumerateDirectories(stagingRoot, "install-*"))
            {
                if (IsReparsePoint(dir)) continue;
                if (InstallStagingContainsFile(dir)) continue;
                TryDeleteDirectory(dir);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static bool InstallStagingContainsFile(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            if (IsReparsePoint(dir)) return true;
            foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
            {
                if (IsReparsePoint(entry)) return true;
                if ((File.GetAttributes(entry) & FileAttributes.Directory) != 0) stack.Push(entry);
                else return true;
            }
        }
        return false;
    }

    static void TryDeleteDirectory(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path) || IsReparsePoint(path)) return;
            string root = Path.GetFullPath(path);
            var files = new List<string>();
            var dirs = new List<string>();
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                if (IsReparsePoint(dir)) continue;
                dirs.Add(dir);
                foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
                {
                    if (IsReparsePoint(entry)) continue;
                    if ((File.GetAttributes(entry) & FileAttributes.Directory) != 0) stack.Push(entry);
                    else files.Add(entry);
                }
            }

            foreach (string file in files)
            {
                try
                {
                    FileAttributes attrs = File.GetAttributes(file);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(file, attrs & ~FileAttributes.ReadOnly);
                    File.Delete(file);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            foreach (string dir in dirs.OrderByDescending(item => item.Length))
            {
                try
                {
                    if (!Directory.Exists(dir) || IsReparsePoint(dir)) continue;
                    if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir, false);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static string DiagnosticOf(Exception ex)
    {
        if (IsSharingViolation(ex)) return "FileLocked";
        return ex is UnauthorizedAccessException ? "AccessDenied" : "IoError";
    }

    static bool IsSharingViolation(Exception ex)
    {
        int code = ex.HResult & 0xFFFF;
        return code is 32 or 33;
    }

    static string Sha256Hex(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    static SetupOperationResult Fail(string message, string diagnostic = "") =>
        new()
        {
            Success = false,
            Diagnostic = diagnostic,
            Message = string.IsNullOrEmpty(diagnostic) ? message : message + Environment.NewLine + "DIAGNOSTIC=" + diagnostic
        };

    static JsonSerializerOptions JsonOptions() => new() { WriteIndented = true };

    sealed class InstallJournal
    {
        internal string BackupRoot = "";
        internal bool PayloadRootCreated;
        internal bool Promoted;
        internal bool ManifestExisted;
        internal string? ManifestBackup;
        internal bool ManifestWritten;
        internal bool PreferencesCreated;
        internal List<string> Created { get; } = [];
        internal List<(string Target, string Backup)> Overwritten { get; } = [];
    }

    sealed class UninstallPlan
    {
        internal List<string> DeleteFiles { get; } = [];
        internal List<string> Errors { get; } = [];
        internal string Diagnostic { get; private set; } = "";

        internal void Add(string error, string diagnostic)
        {
            Errors.Add(error);
            Diagnostic = Prefer(Diagnostic, diagnostic);
        }

        static string Prefer(string current, string next)
        {
            if (Rank(next) > Rank(current)) return next;
            return current;
        }

        static int Rank(string diagnostic) => diagnostic switch
        {
            "PathOutsideRoot" => 6,
            "ReparsePoint" => 5,
            "OwnershipConflict" => 4,
            "FileLocked" => 3,
            "AccessDenied" => 2,
            "ManifestCorrupt" => 2,
            _ => string.IsNullOrEmpty(diagnostic) ? 0 : 1
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RmUniqueProcess
    {
        internal int ProcessId;
        internal System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct RmProcessInfo
    {
        internal RmUniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        internal string AppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        internal string ServiceShortName;
        internal int ApplicationType;
        internal uint AppStatus;
        internal uint SessionId;
        [MarshalAs(UnmanagedType.Bool)]
        internal bool Restartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    static extern int RmStartSession(out uint session, int flags, StringBuilder sessionKey);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    static extern int RmRegisterResources(uint session, uint files, string[] fileNames, uint applications, IntPtr appArray, uint services, IntPtr serviceArray);

    [DllImport("rstrtmgr.dll")]
    static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] RmProcessInfo[]? infos, ref uint rebootReasons);

    [DllImport("rstrtmgr.dll")]
    static extern int RmEndSession(uint session);
}

internal static class SetupCoordination
{
    internal const string EngineMutexName = @"Local\Flix.Engine.Acquire";
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(12);
    [ThreadStatic] static int depth;

    internal static string SetupMutexName(string payloadRoot)
    {
        string full = Path.GetFullPath(payloadRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant();
        return @"Local\Flix.Setup." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full)));
    }

    internal static SetupGate Enter(string payloadRoot)
    {
        if (depth > 0)
        {
            depth++;
            return SetupGate.Reentrant();
        }
        var setup = new Mutex(false, SetupMutexName(payloadRoot));
        if (!Wait(setup))
        {
            setup.Dispose();
            return SetupGate.Denied("Operazione setup già in corso per questa installazione.", "SetupBusy");
        }
        var engine = new Mutex(false, EngineMutexName);
        if (!Wait(engine))
        {
            ReleaseQuiet(setup);
            setup.Dispose();
            engine.Dispose();
            return SetupGate.Denied("Acquisizione motori in corso: operazione setup non avviata.", "SetupBusy");
        }
        depth = 1;
        return SetupGate.Outer(setup, engine);
    }

    internal static void Release(SetupGate gate)
    {
        if (!gate.Acquired) return;
        depth = Math.Max(0, depth - 1);
        if (depth > 0) return;
        if (gate.Engine != null)
        {
            ReleaseQuiet(gate.Engine);
            gate.Engine.Dispose();
        }
        if (gate.Setup != null)
        {
            ReleaseQuiet(gate.Setup);
            gate.Setup.Dispose();
        }
    }

    internal static bool TryWaitEngine(out Mutex? mutex, out string error)
    {
        mutex = new Mutex(false, EngineMutexName);
        if (Wait(mutex))
        {
            error = "";
            return true;
        }
        error = "Operazione setup o acquisizione motori già in corso.";
        mutex.Dispose();
        mutex = null;
        return false;
    }

    internal static async Task<EngineMutexHold?> TryWaitEngineAsync(CancellationToken token)
    {
        var hold = new EngineMutexHold();
        try
        {
            bool acquired = await hold.AcquireAsync(token).ConfigureAwait(false);
            if (acquired) return hold;
            hold.Dispose();
            return null;
        }
        catch
        {
            hold.Dispose();
            throw;
        }
    }

    static bool Wait(Mutex mutex)
    {
        try { return mutex.WaitOne(Timeout); }
        catch (AbandonedMutexException) { return true; }
    }

    static void ReleaseQuiet(Mutex mutex)
    {
        try { mutex.ReleaseMutex(); }
        catch (ApplicationException) { }
    }
}

internal sealed class SetupGate : IDisposable
{
    internal bool Acquired { get; private init; }
    internal string Error { get; private init; } = "";
    internal string Diagnostic { get; private init; } = "";
    internal Mutex? Setup { get; private init; }
    internal Mutex? Engine { get; private init; }
    bool disposed;

    internal static SetupGate Reentrant() => new() { Acquired = true };
    internal static SetupGate Denied(string error, string diagnostic) => new() { Error = error, Diagnostic = diagnostic };
    internal static SetupGate Outer(Mutex setup, Mutex engine) => new() { Acquired = true, Setup = setup, Engine = engine };

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        SetupCoordination.Release(this);
    }
}

/// <summary>
/// Tiene Local\Flix.Engine.Acquire sul thread che l'ha acquisito.
/// Mutex.ReleaseMutex non è sicuro dopo un await con cambio di thread.
/// </summary>
internal sealed class EngineMutexHold : IDisposable
{
    readonly Mutex mutex = new(false, SetupCoordination.EngineMutexName);
    readonly TaskCompletionSource<bool> acquired = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly CancellationTokenSource stop = new();
    readonly Thread thread;
    int owned;
    int disposed;

    internal EngineMutexHold()
    {
        thread = new Thread(Body)
        {
            IsBackground = true,
            Name = "Flix.Engine.Mutex"
        };
        thread.Start();
    }

    internal Task<bool> AcquireAsync(CancellationToken token) =>
        WaitAcquired(token);

    async Task<bool> WaitAcquired(CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, stop.Token);
        using var timeout = new CancellationTokenSource(SetupCoordination.Timeout);
        using var combined = CancellationTokenSource.CreateLinkedTokenSource(linked.Token, timeout.Token);
        try
        {
            using (combined.Token.Register(() => acquired.TrySetResult(false)))
                return await acquired.Task.ConfigureAwait(false);
        }
        finally
        {
            if (Volatile.Read(ref owned) == 0) stop.Cancel();
        }
    }

    void Body()
    {
        try
        {
            while (!stop.IsCancellationRequested && !release.Task.IsCompleted)
            {
                bool ok;
                try { ok = mutex.WaitOne(TimeSpan.FromMilliseconds(200)); }
                catch (AbandonedMutexException) { ok = true; }
                if (!ok) continue;
                Volatile.Write(ref owned, 1);
                acquired.TrySetResult(true);
                try { release.Task.Wait(); }
                catch (ObjectDisposedException) { }
                return;
            }
            acquired.TrySetResult(false);
        }
        finally
        {
            if (Volatile.Read(ref owned) == 1)
            {
                try { mutex.ReleaseMutex(); }
                catch (ApplicationException) { }
            }
            mutex.Dispose();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stop.Cancel();
        release.TrySetResult();
        acquired.TrySetResult(false);
    }
}
