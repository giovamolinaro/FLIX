using System.IO;
using System.Text;
using System.Text.Json;

namespace Flix;

/// <summary>
/// Transazione installer. Lo schema 1 copre il backup di un payload già installato.
/// Lo schema 2 è il contratto di ownership aperto prima della copia Inno, anche senza manifesto definitivo.
/// </summary>
internal static class InstallerTransaction
{
    internal const string StateFileName = "active-transaction.json";
    internal const string DistributionCopyFileName = "distribution-manifest.json";
    internal const string SchemaVersion = "flix-installer-transaction/1";
    internal const string SchemaVersion2 = "flix-installer-transaction/2";
    internal const string SchemaVersion3 = InstallerTxnContract.SchemaVersion3;
    internal const string SchemaVersion4 = InstallerTxnContract.SchemaVersion4;
    internal const string RollbackVerdictFileName = "rollback-verdict.txt";
    internal const string DistributionSchema = "flix-installer-distribution/1";

    static readonly string[] InnoUninstallerNames = ["unins000.exe", "unins000.dat", "unins000.msg"];
    static readonly string[] MetadataNames =
    [
        FlixInstallLayout.ProductMarkerFileName,
        FlixInstallLayout.PayloadManifestFileName
    ];

    internal sealed class TxnFileEntry
    {
        public string RelativePath { get; set; } = "";
        public string Role { get; set; } = "";
        public string Action { get; set; } = "";
        public string PreSha256 { get; set; } = "";
        public string PostSha256 { get; set; } = "";
        public string BackupRelative { get; set; } = "";
        public bool ExistedBefore { get; set; }
    }

    internal sealed class RegistryValueSnapshot
    {
        public string Name { get; set; } = "";
        public string Data { get; set; } = "";
        public string Kind { get; set; } = UninstallRegistrySnapshotIo.KindString;
    }

    internal sealed class InstallerTransactionState
    {
        public string Schema { get; set; } = SchemaVersion;
        public string Phase { get; set; } = "open";
        public string Kind { get; set; } = "install-overwrite";
        public string BackupRoot { get; set; } = "";
        public string OpenedUtc { get; set; } = "";
        public int BackedUpFileCount { get; set; }
        public string PayloadRoot { get; set; } = "";
        public string DistributionSha256 { get; set; } = "";
        public bool PayloadDirectoryExisted { get; set; }
        public string UninstallRegistryKey { get; set; } = "";
        public bool UninstallKeyExisted { get; set; }
        public List<RegistryValueSnapshot>? UninstallValues { get; set; }
        public List<string>? PreExistingDirectories { get; set; }
        public List<TxnFileEntry>? Entries { get; set; }
        public string SealedUtc { get; set; } = "";
        public string RolledBackUtc { get; set; } = "";
        public bool MenusEnabledBefore { get; set; }
        public SparseSnapshot? Sparse { get; set; }
        public string TransactionId { get; set; } = "";
        public string OperationType { get; set; } = "";
        public string UserSid { get; set; } = "";
        public string PayloadRootAuthorized { get; set; } = "";
        public string UserDataRootAuthorized { get; set; } = "";
        public string PreviousPhase { get; set; } = "";
        public string LogicalState { get; set; } = "";
        public string CommitDecision { get; set; } = "";
        public string CommitDecisionUtc { get; set; } = "";
        public bool CleanupCompleted { get; set; }
        public int JournalGeneration { get; set; }
        public string LastError { get; set; } = "";
        public string RecoveryHostRoot { get; set; } = "";
        public string ExpectedVersion { get; set; } = "";
        public string DeclaredFilesHash { get; set; } = "";
        public string TargetContentHash { get; set; } = "";
        public string CandidateIdentity { get; set; } = "";
        public string RollingBackUtc { get; set; } = "";
        public bool ResidualsPending { get; set; }
        public bool RemovePreferencesIntended { get; set; }
        public bool RemoveLogsIntended { get; set; }
        public bool RemoveOwnedUserDataIntended { get; set; }
    }

    sealed class DistributionManifestDocument
    {
        public string Schema { get; set; } = "";
        public string PayloadVersion { get; set; } = "";
        public List<string> Files { get; set; } = [];
    }

    internal static bool HasOpenTransaction(FlixInstallRoots roots) =>
        TryReadState(roots, out InstallerTransactionState? state, out _)
        && state != null
        && IsUnresolvedPhase(state.Phase)
        && !string.IsNullOrWhiteSpace(state.BackupRoot)
        && Directory.Exists(state.BackupRoot);

    internal static bool HasUnresolvedTransaction(FlixInstallRoots roots)
    {
        if (!TryReadState(roots, out InstallerTransactionState? state, out string error))
            return JournalArtifactsExist(roots) || !string.IsNullOrEmpty(error);
        return state != null && IsUnresolvedPhase(state.Phase);
    }

    internal static SetupOperationResult BeginBeforePayloadOverwrite(FlixInstallRoots roots)
    {
        if (!File.Exists(FlixInstallLayout.PayloadManifestPath(roots))
            || !File.Exists(FlixInstallLayout.ProductMarkerPath(roots)))
            return new SetupOperationResult { Success = true, Message = "Transazione non richiesta (nessuna installazione precedente).", Idempotent = true };

        if (TryReadState(roots, out InstallerTransactionState? existing, out _) && existing != null
            && string.Equals(existing.Phase, "open", StringComparison.OrdinalIgnoreCase)
            && string.Equals(existing.Schema, SchemaVersion, StringComparison.Ordinal)
            && Directory.Exists(existing.BackupRoot))
            return new SetupOperationResult { Success = true, Message = "Transazione già aperta: " + existing.BackupRoot, Idempotent = true };

        string backupRoot = Path.Combine(FlixInstallLayout.BackupDirectory(roots), "pre-overwrite-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
        List<string> copied;
        try
        {
            copied = SetupManagerCore.BackupOwnedPayloadPublic(roots.PayloadRoot, backupRoot);
        }
        catch (IOException ex)
        {
            return Fail("Backup pre-sovrascrittura fallito: " + ex.Message, "IoError");
        }
        if (copied.Count == 0)
            return Fail("Backup pre-sovrascrittura vuoto: payload precedente non recuperabile.", "OwnershipConflict");

        var state = new InstallerTransactionState
        {
            Schema = SchemaVersion,
            Phase = "open",
            Kind = "install-overwrite",
            BackupRoot = backupRoot,
            OpenedUtc = DateTime.UtcNow.ToString("O"),
            BackedUpFileCount = copied.Count
        };
        try
        {
            Directory.CreateDirectory(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots));
            WriteState(roots, state);
        }
        catch (IOException ex)
        {
            TryDeleteBackupRoot(backupRoot);
            return Fail("Stato transazione non scrivibile: " + ex.Message, "IoError");
        }
        return new SetupOperationResult { Success = true, Message = "Transazione aperta; backup in " + backupRoot + " (" + copied.Count + " file)." };
    }

    internal static SetupOperationResult BeginWithDistribution(
        FlixInstallRoots roots,
        string distributionManifestPath,
        string? expectedSha256,
        IRegistryStore? registry,
        string? uninstallRegistryKey,
        ISparsePackageStore? sparseStore = null,
        string? resumeTransactionId = null)
    {
        if (SetupManagerCore.IsExecutingInsidePublic(roots.PayloadRoot))
            return Fail("Il processo che apre la transazione è dentro il payload.", "CoreInsideTree");
        string payload = Path.GetFullPath(roots.PayloadRoot);
        string userData = Path.GetFullPath(roots.UserDataRoot);
        if (IsNested(payload, userData))
            return Fail("Payload e dati utente non possono essere annidati.", "PathOutsideRoot");
        if (Directory.Exists(payload) && SetupManagerCore.IsReparsePointPublic(payload))
            return Fail("La directory payload è un reparse point.", "ReparsePoint");
        if (Directory.Exists(userData) && SetupManagerCore.IsReparsePointPublic(userData))
            return Fail("La directory dati utente è un reparse point.", "ReparsePoint");
        if (!File.Exists(distributionManifestPath))
            return Fail("Manifesto di distribuzione assente.", "OwnershipConflict");
        if (SetupManagerCore.IsReparsePointPublic(distributionManifestPath))
            return Fail("Il manifesto di distribuzione è un reparse point.", "ReparsePoint");

        string distributionSha;
        List<string> distribution;
        try
        {
            distributionSha = SetupManagerCore.Sha256HexPublic(distributionManifestPath);
            distribution = ReadDistributionFiles(distributionManifestPath);
        }
        catch (IOException ex)
        {
            return Fail(ex.Message, DiagnosticOf(ex));
        }
        if (!string.IsNullOrWhiteSpace(expectedSha256)
            && !distributionSha.Equals(expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
            return Fail("Integrità del manifesto di distribuzione non valida.", "OwnershipConflict");
        if (!FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(uninstallRegistryKey, out string normalizedUninstallKey, out string uninstallKeyError))
            return Fail(uninstallKeyError, "OwnershipConflict");
        uninstallRegistryKey = normalizedUninstallKey;
        if (registry == null)
            return Fail("Registro non disponibile per transazione installazione schema 2.", "OwnershipConflict");
        if (distribution.Count == 0)
            return Fail("Manifesto di distribuzione vuoto.", "OwnershipConflict");

        string declaredFilesHash = DeclaredFilesDigest(distribution);
        if (TryReadState(roots, out InstallerTransactionState? existing, out string existingError) && existing != null)
        {
            if (!string.IsNullOrEmpty(existingError))
                return Fail(existingError, "RecoveryRequired");
            if (IsUnresolvedPhase(existing.Phase))
            {
                if (IsAuthorizedResume(existing, distributionSha, declaredFilesHash, payload, userData, resumeTransactionId))
                {
                    if (!TryValidateSchema2State(existing, roots, requireBackup: true, out string idempotentError))
                        return Fail("Ripresa rifiutata: stato incompleto. " + idempotentError, "OwnershipConflict");
                    return new SetupOperationResult
                    {
                        Success = true,
                        Message = "Transazione ripresa: " + existing.TransactionId,
                        Idempotent = true,
                        LogicalState = InstallerTxnContract.LogicalStateFromPhase(existing.Phase)
                    };
                }
                return Fail("Esiste già una transazione irrisolta. L'hash del manifesto non autorizza una nuova transazione né una ripresa.", "OwnershipConflict");
            }
        }
        else if (!string.IsNullOrEmpty(existingError))
            return Fail(existingError, "RecoveryRequired");

        bool marker = FileExistsRegular(FlixInstallLayout.ProductMarkerPath(roots));
        bool manifest = FileExistsRegular(FlixInstallLayout.PayloadManifestPath(roots));
        if (marker != manifest)
            return Fail("Marker e manifesto di ownership non sono coerenti. Transazione non aperta.", "OwnershipConflict");
        string kind = marker ? "update" : "first-install";

        string backupRoot = Path.Combine(FlixInstallLayout.BackupDirectory(roots), "pre-overwrite-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
        try
        {
            Directory.CreateDirectory(backupRoot);
            if (SetupManagerCore.IsReparsePointPublic(backupRoot))
                throw new IOException("La directory di backup è un reparse point.");
            var distributionSet = new HashSet<string>(distribution, StringComparer.OrdinalIgnoreCase);
            var planned = new HashSet<string>(distributionSet, StringComparer.OrdinalIgnoreCase);
            foreach (string name in MetadataNames) planned.Add(name);
            foreach (string name in InnoUninstallerNames) planned.Add(name);

            var entries = new List<TxnFileEntry>();
            int backedUp = 0;
            foreach (string relative in planned)
            {
                TxnFileEntry entry = CapturePlanned(payload, backupRoot, relative, distributionSet, ref backedUp);
                entries.Add(entry);
            }
            if (Directory.Exists(payload))
            {
                foreach (string file in SetupManagerCore.ListFilesFailClosedPublic(payload))
                {
                    string relative = Path.GetRelativePath(payload, file).Replace('\\', '/');
                    if (planned.Contains(relative)) continue;
                    if (SetupManagerCore.IsReparsePointPublic(file))
                        throw new IOException("Reparse point: " + relative);
                    entries.Add(new TxnFileEntry
                    {
                        RelativePath = relative,
                        Role = "foreign",
                        Action = "foreign",
                        PreSha256 = SetupManagerCore.Sha256HexPublic(file),
                        ExistedBefore = true
                    });
                }
            }

            var state = new InstallerTransactionState
            {
                Schema = SchemaVersion4,
                Phase = InstallerTxnContract.PhaseOpen,
                Kind = kind,
                OperationType = kind == "update" ? "update" : "install",
                TransactionId = Guid.NewGuid().ToString("N"),
                UserSid = InstallerTxnContract.CurrentUserSid(),
                PayloadRootAuthorized = payload,
                UserDataRootAuthorized = Path.GetFullPath(roots.UserDataRoot),
                LogicalState = InstallerTxnContract.LogicalPrepared,
                BackupRoot = backupRoot,
                OpenedUtc = DateTime.UtcNow.ToString("O"),
                BackedUpFileCount = backedUp,
                PayloadRoot = payload,
                DistributionSha256 = distributionSha,
                PayloadDirectoryExisted = Directory.Exists(payload),
                UninstallRegistryKey = uninstallRegistryKey?.Trim() ?? "",
                PreExistingDirectories = Directory.Exists(payload) ? ListRelativeDirectories(payload) : [],
                Entries = entries,
                MenusEnabledBefore = kind == "update" && MarkerMenusEnabled(roots),
                ExpectedVersion = ReadCandidateVersion(distributionManifestPath),
                DeclaredFilesHash = declaredFilesHash,
                TargetContentHash = distributionSha,
                CandidateIdentity = distributionSha + ":" + declaredFilesHash,
                Sparse = SparseTransactionIo.CaptureOrFail(sparseStore, sparseStore == null ? "unobserved" : "adapter")
            };
            if (state.Sparse != null)
            {
                state.Sparse.TransactionId = state.TransactionId;
                state.Sparse.UserSid = state.UserSid;
                state.Sparse.ExpectedExternalLocation = payload;
                state.Sparse.ObservationKind = "baseline";
                state.Sparse.CapturedUtc = state.OpenedUtc;
            }
            CaptureRegistry(state, registry, existedOnly: true);
            Directory.CreateDirectory(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots));
            string copyPath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), DistributionCopyFileName);
            File.Copy(distributionManifestPath, copyPath, true);
            if (!SetupManagerCore.Sha256HexPublic(copyPath).Equals(distributionSha, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Copia del manifesto di distribuzione non integra.");
            WriteState(roots, state);
            return new SetupOperationResult
            {
                Success = true,
                Message = "Transazione " + kind + " aperta; backup in " + backupRoot + " (" + backedUp + " file)."
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            TryDeleteBackupRoot(backupRoot);
            return Fail("Apertura transazione non riuscita: " + ex.Message, DiagnosticOf(ex));
        }
    }

    internal static SetupOperationResult EnsureUninstallTransaction(FlixInstallRoots roots, string snapshotRoot)
    {
        if (TryReadState(roots, out InstallerTransactionState? existing, out string existingError) && existing != null)
        {
            if (!string.IsNullOrEmpty(existingError))
                return Fail(existingError, "IoError");
            if (string.Equals(existing.Kind, "uninstall", StringComparison.OrdinalIgnoreCase)
                && IsUnresolvedPhase(existing.Phase))
                return new SetupOperationResult { Success = true, Idempotent = true, Message = "Transazione disinstallazione già aperta.", LogicalState = InstallerTxnContract.LogicalStateFromPhase(existing.Phase) };
            if (IsUnresolvedPhase(existing.Phase))
                return Fail("Transazione irrisolta incompatibile con l'avvio della disinstallazione.", "OwnershipConflict");
        }
        else if (!string.IsNullOrEmpty(existingError))
            return Fail(existingError, "IoError");

        if (string.IsNullOrWhiteSpace(snapshotRoot) || !Directory.Exists(snapshotRoot))
            return Fail("Snapshot disinstallazione assente.", "OwnershipConflict");
        var state = new InstallerTransactionState
        {
            Schema = SchemaVersion4,
            Phase = InstallerTxnContract.PhaseOpen,
            Kind = "uninstall",
            OperationType = "uninstall",
            TransactionId = Guid.NewGuid().ToString("N"),
            UserSid = InstallerTxnContract.CurrentUserSid(),
            LogicalState = InstallerTxnContract.LogicalPrepared,
            BackupRoot = Path.GetFullPath(snapshotRoot),
            PayloadRoot = Path.GetFullPath(roots.PayloadRoot),
            PayloadRootAuthorized = Path.GetFullPath(roots.PayloadRoot),
            UserDataRootAuthorized = Path.GetFullPath(roots.UserDataRoot),
            OpenedUtc = DateTime.UtcNow.ToString("O"),
            UninstallRegistryKey = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey,
            Entries = [],
            UninstallValues = [],
            PreExistingDirectories = Directory.Exists(roots.PayloadRoot) ? ListRelativeDirectories(roots.PayloadRoot) : [],
            Sparse = new SparseSnapshot
            {
                Captured = false,
                Verifiable = false,
                CaptureSource = "pending-observation",
                ObservationKind = "uninstall-baseline"
            }
        };
        WriteState(roots, state);
        return new SetupOperationResult { Success = true, Message = "Transazione disinstallazione aperta.", LogicalState = InstallerTxnContract.LogicalPrepared };
    }

    internal static SetupOperationResult CommitUninstall(FlixInstallRoots roots, ISparsePackageStore? sparseStore = null)
    {
        if (!TryReadState(roots, out InstallerTransactionState? state, out string readError) || state == null)
            return Fail(string.IsNullOrEmpty(readError) ? "Nessuna transazione disinstallazione da confermare." : readError, "TransactionMissing");
        if (!string.Equals(state.Kind, "uninstall", StringComparison.OrdinalIgnoreCase))
            return Fail("Commit uninstall rifiutato: transazione non di disinstallazione.", "OwnershipConflict");
        if (InstallerTxnContract.IsCommitPersistedPhase(state.Phase))
            return FinishCommittedCleanup(roots, state);
        ISparsePackageStore? store = sparseStore;
        string obsError = "";
        if (store == null)
            store = SparseObservationIo.TryOpen(roots, state, productionPath: true, expectedKind: "post-unregister", out obsError);
        if (store == null)
            return Fail("Commit uninstall rifiutato: osservazione sparse post-unregister assente. " + obsError + " Backup conservato.", "RecoveryRequired");
        SparseSnapshot actual = store.Capture();
        SparseTransactionIo.ValidateSnapshot(actual);
        if (actual.Packages.Count != 0)
            return Fail("Commit uninstall rifiutato: pacchetto sparse autorizzato ancora presente.", "RollbackIncomplete");
        state.PreviousPhase = state.Phase;
        state.Phase = InstallerTxnContract.PhaseCommitted;
        state.LogicalState = InstallerTxnContract.LogicalCommitted;
        state.CommitDecision = "accepted";
        state.CommitDecisionUtc = DateTime.UtcNow.ToString("O");
        state.ResidualsPending = true;
        state.CleanupCompleted = false;
        try { WriteState(roots, state); }
        catch (IOException ex)
        {
            return Fail("Persistenza commit disinstallazione non riuscita. Backup conservato. " + ex.Message, "IoError");
        }
        if (!TryReadState(roots, out InstallerTransactionState? reread, out string rereadError) || reread == null
            || !string.Equals(reread.CommitDecision, "accepted", StringComparison.OrdinalIgnoreCase))
            return Fail("Commit uninstall: persistenza ambigua. Nessun rollback automatico. " + rereadError, "RecoveryRequired");
        return new SetupOperationResult
        {
            Success = true,
            LogicalState = InstallerTxnContract.LogicalCommitted,
            Message = "Punto di non ritorno disinstallazione persistito. Cleanup e rimozione nativa Inno restano distinti."
        };
    }

    internal static bool TryReadTransaction(FlixInstallRoots roots, out InstallerTransactionState? state, out string error) =>
        TryReadState(roots, out state, out error);

    internal static SetupOperationResult FinalizeCommittedJournal(FlixInstallRoots roots)
    {
        if (!TryReadState(roots, out InstallerTransactionState? state, out string readError) || state == null)
            return Fail(string.IsNullOrEmpty(readError) ? "Nessuna transazione da finalizzare." : readError, "TransactionMissing");
        if (!InstallerTxnContract.IsCommitPersistedPhase(state.Phase)
            && !string.Equals(state.CommitDecision, "accepted", StringComparison.OrdinalIgnoreCase))
            return Fail("Finalizzazione rifiutata: commit non persistito.", "RecoveryRequired");
        state.ResidualsPending = false;
        try { WriteState(roots, state); }
        catch (IOException ex)
        {
            return Fail("Finalizzazione non persistita. Journal conservato. " + ex.Message, "CleanupIncomplete");
        }
        if (!TryReadState(roots, out InstallerTransactionState? reread, out _) || reread == null)
            return Fail("Finalizzazione: rilettura ambigua. Journal conservato.", "RecoveryRequired");
        return FinishCommittedCleanup(roots, reread);
    }

    internal static SetupOperationResult TryCompleteCommittedCleanup(FlixInstallRoots roots)
    {
        if (!TryReadState(roots, out InstallerTransactionState? state, out string readError) || state == null)
            return Fail(string.IsNullOrEmpty(readError) ? "Nessuna transazione da pulire." : readError, "TransactionMissing");
        if (!InstallerTxnContract.IsCommitPersistedPhase(state.Phase)
            && !string.Equals(state.CommitDecision, "accepted", StringComparison.OrdinalIgnoreCase))
            return Fail("Cleanup rifiutato: commit non persistito.", "RecoveryRequired");
        return FinishCommittedCleanup(roots, state);
    }

    internal static SetupOperationResult Seal(FlixInstallRoots roots, IRegistryStore? registry)
    {
        if (!TryReadState(roots, out InstallerTransactionState? state, out string readError) || state == null)
            return Fail(readError.Length == 0 ? "Nessuna transazione da sigillare." : readError, "TransactionMissing");
        if (!InstallerTxnContract.IsContractSchema(state.Schema))
            return Fail("La transazione aperta non è di uno schema contrattuale riconosciuto.", "OwnershipConflict");
        if (!FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(state.UninstallRegistryKey, out _, out string sealKeyError))
            return Fail("Stato transazione con chiave uninstall non valida: " + sealKeyError, "OwnershipConflict");
        if (registry == null)
            return Fail("Registro non disponibile per sigillo transazione schema 2.", "OwnershipConflict");
        if (string.Equals(state.Phase, "sealed", StringComparison.OrdinalIgnoreCase))
            return new SetupOperationResult { Success = true, Message = "Transazione già sigillata.", Idempotent = true };
        if (!string.Equals(state.Phase, "open", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(state.Phase, "seal-partial", StringComparison.OrdinalIgnoreCase))
            return Fail("Fase transazione non sigillabile: " + state.Phase, "RollbackIncomplete");
        if (!SameDirectory(state.PayloadRoot, roots.PayloadRoot))
            return Fail("La transazione appartiene a un altro payload.", "PathOutsideRoot");
        if (!TryValidateSchema2State(state, roots, requireBackup: true, out string sealStateError))
            return Fail(sealStateError, "OwnershipConflict");

        var errors = new List<string>();
        string diagnostic = "";
        try
        {
            string copyPath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), DistributionCopyFileName);
            if (!File.Exists(copyPath) || SetupManagerCore.IsReparsePointPublic(copyPath))
                throw new IOException("Copia del manifesto di distribuzione assente.");
            if (!SetupManagerCore.Sha256HexPublic(copyPath).Equals(state.DistributionSha256, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Copia del manifesto di distribuzione alterata.");
            foreach (TxnFileEntry entry in state.Entries!)
            {
                if (entry.Role == "foreign")
                {
                    if (!HashEqualsFile(roots.PayloadRoot, entry, entry.PreSha256))
                    {
                        errors.Add("File estraneo modificato prima del sigillo: " + entry.RelativePath);
                        diagnostic = Prefer(diagnostic, "OwnershipConflict");
                    }
                    continue;
                }
                if (!entry.ExistedBefore)
                {
                    string created = FullUnder(roots.PayloadRoot, entry.RelativePath);
                    if (!FileExistsRegular(created))
                    {
                        if (entry.Role == "distribution")
                        {
                            errors.Add("File previsto assente dopo la copia: " + entry.RelativePath);
                            diagnostic = Prefer(diagnostic, "RollbackIncomplete");
                        }
                        continue;
                    }
                    entry.PostSha256 = SetupManagerCore.Sha256HexPublic(created);
                    entry.Action = "created";
                    continue;
                }
                string full = FullUnder(roots.PayloadRoot, entry.RelativePath);
                if (!FileExistsRegular(full))
                {
                    errors.Add("File preesistente assente dopo la copia: " + entry.RelativePath);
                    diagnostic = Prefer(diagnostic, "RollbackIncomplete");
                    continue;
                }
                if (!BackupMatches(state, entry))
                {
                    errors.Add("Backup non integro: " + entry.RelativePath);
                    diagnostic = Prefer(diagnostic, "OwnershipConflict");
                    continue;
                }
                entry.PostSha256 = SetupManagerCore.Sha256HexPublic(full);
                entry.Action = entry.PostSha256.Equals(entry.PreSha256, StringComparison.OrdinalIgnoreCase) ? "unchanged" : "overwritten";
            }
            state.PreviousPhase = state.Phase;
            state.Phase = errors.Count == 0 ? InstallerTxnContract.PhaseSealed : InstallerTxnContract.PhaseSealPartial;
            state.LogicalState = errors.Count == 0 ? InstallerTxnContract.LogicalVerifying : InstallerTxnContract.LogicalRecoveryRequired;
            state.SealedUtc = DateTime.UtcNow.ToString("O");
            WriteState(roots, state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                state.PreviousPhase = state.Phase;
                state.Phase = InstallerTxnContract.PhaseSealPartial;
                state.LogicalState = InstallerTxnContract.LogicalRecoveryRequired;
                WriteState(roots, state);
            }
            catch (IOException) { }
            return Fail("Sigillo transazione non riuscito: " + ex.Message, DiagnosticOf(ex));
        }
        if (errors.Count > 0)
            return Fail(string.Join(" | ", errors), string.IsNullOrEmpty(diagnostic) ? "RollbackIncomplete" : diagnostic);
        return new SetupOperationResult { Success = true, Message = "Transazione sigillata (" + state.Entries!.Count + " voci)." };
    }

    internal static SetupOperationResult Commit(FlixInstallRoots roots, ISparsePackageStore? sparseStore = null, IRegistryStore? registry = null)
    {
        if (!TryReadState(roots, out InstallerTransactionState? state, out string readError) || state == null)
            return Fail(string.IsNullOrEmpty(readError) ? "Nessuna transazione da finalizzare. Percorso produttivo rifiuta lo stato assente." : readError,
                ReadFailureDiagnostic(readError));

        if (string.Equals(state.Schema, SchemaVersion, StringComparison.Ordinal))
            return CommitLegacy(roots, state);

        if (!InstallerTxnContract.IsContractSchema(state.Schema))
            return Fail("Commit rifiutato: schema transazione sconosciuto " + state.Schema + ". Backup conservato.", "OwnershipConflict");
        if (InstallerTxnContract.IsCommitPersistedPhase(state.Phase))
            return FinishCommittedCleanup(roots, state);
        if (!TryValidateSchema2State(state, roots, requireBackup: true, out string commitStateError))
            return Fail("Commit rifiutato: " + commitStateError, "OwnershipConflict");
        if (string.Equals(state.Phase, InstallerTxnContract.PhaseRolledBack, StringComparison.OrdinalIgnoreCase))
            return Fail("Commit rifiutato: transazione già in stato rolled-back. Backup e evidenze conservati se presenti.", "RollbackIncomplete");
        if (string.Equals(state.Phase, InstallerTxnContract.PhaseRecoveryRequired, StringComparison.OrdinalIgnoreCase))
            return Fail("Commit rifiutato: recovery irrisolto. Backup conservato.", "RecoveryRequired");
        if (string.Equals(state.Phase, InstallerTxnContract.PhaseOpen, StringComparison.OrdinalIgnoreCase))
            return Fail("Commit rifiutato: transazione non sigillata. Backup conservato.", "RollbackIncomplete");
        if (string.Equals(state.Phase, InstallerTxnContract.PhaseSealPartial, StringComparison.OrdinalIgnoreCase))
            return Fail("Commit rifiutato: il sigillo della transazione è incompleto. Backup conservato.", "RollbackIncomplete");
        if (!string.Equals(state.Phase, InstallerTxnContract.PhaseSealed, StringComparison.OrdinalIgnoreCase))
            return Fail("Commit rifiutato: fase non valida " + state.Phase + ". Backup conservato.", "RollbackIncomplete");
        if (!SameDirectory(state.PayloadRoot, roots.PayloadRoot))
            return Fail("Commit rifiutato: la transazione appartiene a un altro payload. Backup conservato.", "PathOutsideRoot");
        if (!TryVerifyCommitPostconditions(roots, state, sparseStore, registry, out string postError))
            return Fail("Commit rifiutato: postcondizioni non verificate. " + postError + " Backup conservato.", "RollbackIncomplete");

        state.PreviousPhase = state.Phase;
        state.Phase = InstallerTxnContract.PhaseCommitted;
        state.LogicalState = InstallerTxnContract.LogicalCommitted;
        state.CommitDecision = "accepted";
        state.CommitDecisionUtc = DateTime.UtcNow.ToString("O");
        state.CleanupCompleted = false;
        try { WriteState(roots, state); }
        catch (IOException ex)
        {
            return Fail("Persistenza della decisione di commit non riuscita. Stato precedente recuperabile se il journal è integro. Backup conservato. " + ex.Message, "IoError");
        }

        if (!TryReadState(roots, out InstallerTransactionState? reread, out string rereadError) || reread == null)
            return Fail("Commit: persistenza ambigua, rilettura journal fallita. Nessun rollback automatico. Backup conservato. " + rereadError, "RecoveryRequired");
        if (!string.Equals(reread.CommitDecision, "accepted", StringComparison.OrdinalIgnoreCase)
            || !InstallerTxnContract.IsCommitPersistedPhase(reread.Phase))
            return Fail("Commit: decisione persistita incongruente alla rilettura. Nessun rollback automatico. Backup conservato.", "RecoveryRequired");

        return FinishCommittedCleanup(roots, reread);
    }

    static SetupOperationResult FinishCommittedCleanup(FlixInstallRoots roots, InstallerTransactionState state)
    {
        if (!InstallerTxnContract.IsCommitPersistedPhase(state.Phase)
            && !string.Equals(state.CommitDecision, "accepted", StringComparison.OrdinalIgnoreCase))
            return Fail("Cleanup rifiutato: il commit non è persistito.", "RollbackIncomplete");

        state.PreviousPhase = state.Phase;
        state.Phase = InstallerTxnContract.PhaseCleanupPending;
        state.LogicalState = InstallerTxnContract.LogicalCleanupPending;
        try { WriteState(roots, state); }
        catch (IOException ex)
        {
            return Fail("Commit persistito ma stato CLEANUP_PENDING non scrivibile. Backup conservato. Nessun rollback. " + ex.Message, "CleanupIncomplete");
        }

        string backupRoot = state.BackupRoot;
        var errors = new List<string>();
        TryDeleteBackupRoot(backupRoot, errors);
        if (errors.Count > 0 || (!string.IsNullOrWhiteSpace(backupRoot) && Directory.Exists(backupRoot) && !SetupManagerCore.IsReparsePointPublic(backupRoot)))
        {
            state.LastError = string.Join(" | ", errors);
            try { WriteState(roots, state); } catch (IOException) { }
            return Fail("Commit persistito. Cleanup incompleto: backup ancora presente. Nessun rollback. " + state.LastError, "CleanupIncomplete");
        }
        PruneEphemeralBackupDirectories(roots, errors);
        if (errors.Count > 0)
        {
            state.LastError = string.Join(" | ", errors);
            try { WriteState(roots, state); } catch (IOException) { }
            return Fail("Commit persistito. Cleanup ephemeral incompleto. Nessun rollback. " + state.LastError, "CleanupIncomplete");
        }
        try
        {
            string copy = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), DistributionCopyFileName);
            if (File.Exists(copy)) SetupManagerCore.DeleteVerifiedFilePublic(copy, roots.UserDataRoot);
        }
        catch (IOException ex)
        {
            state.LastError = ex.Message;
            try { WriteState(roots, state); } catch (IOException) { }
            return Fail("Commit persistito. Evidenza manifesto non rimossa. Nessun rollback. " + ex.Message, "CleanupIncomplete");
        }

        if (state.ResidualsPending)
        {
            state.LastError = "Prune residui ancora dovuto.";
            try { WriteState(roots, state); } catch (IOException) { }
            return new SetupOperationResult
            {
                Success = false,
                Diagnostic = "ResidualsPending",
                ExitCode = InstallerTxnContract.ExitCleanupIncomplete,
                LogicalState = InstallerTxnContract.LogicalCleanupPending,
                Message = "Commit persistito. Journal conservato: il prune dei residui non è concluso. Nessun rollback."
                    + Environment.NewLine + "DIAGNOSTIC=ResidualsPending"
            };
        }

        state.CleanupCompleted = true;
        state.PreviousPhase = state.Phase;
        state.Phase = InstallerTxnContract.PhaseFinalized;
        state.LogicalState = InstallerTxnContract.LogicalFinalized;
        try { WriteState(roots, state); }
        catch (IOException ex)
        {
            return Fail("Commit persistito e backup rimosso ma finalizzazione journal non scritta. Nessun rollback. " + ex.Message, "CleanupIncomplete");
        }
        try { DeleteStateFile(roots); }
        catch (IOException ex)
        {
            return Fail("Commit persistito. Journal finalized non rimosso. Nessun rollback. " + ex.Message, "CleanupIncomplete");
        }
        return new SetupOperationResult
        {
            Success = true,
            ExitCode = InstallerTxnContract.ExitOk,
            LogicalState = InstallerTxnContract.LogicalFinalized,
            Message = "Transazione installazione finalizzata."
        };
    }

    static SetupOperationResult CommitLegacy(FlixInstallRoots roots, InstallerTransactionState state)
    {
        if (string.Equals(state.Phase, "rolled-back", StringComparison.OrdinalIgnoreCase))
            return new SetupOperationResult { Success = true, Message = "Transazione legacy già ripristinata.", Idempotent = true };
        var errors = new List<string>();
        if (!string.IsNullOrWhiteSpace(state.BackupRoot))
            TryDeleteBackupRoot(state.BackupRoot, errors);
        PruneEphemeralBackupDirectories(roots, errors);
        try { DeleteStateFile(roots); }
        catch (IOException ex) { errors.Add(ex.Message); }
        if (errors.Count > 0)
            return Fail("Commit transazione legacy incompleto: " + string.Join(" | ", errors), "PartialUninstall");
        return new SetupOperationResult { Success = true, Message = "Transazione installazione legacy finalizzata." };
    }

    internal static SetupOperationResult BeginRollbackAttempt(FlixInstallRoots roots, string? cliKey)
    {
        if (!TryReadState(roots, out InstallerTransactionState? state, out string readError) || state == null)
            return Fail(string.IsNullOrEmpty(readError) ? "Nessuna transazione da ripristinare." : readError, ReadFailureDiagnostic(readError));
        if (InstallerTxnContract.IsCommitPersistedPhase(state.Phase)
            || string.Equals(state.CommitDecision, "accepted", StringComparison.OrdinalIgnoreCase))
            return Fail("Rollback rifiutato: il commit è già persistito. Nessun tentativo di restore e nessuna compensazione.", "CleanupIncomplete");
        if (!InstallerTxnContract.IsContractSchema(state.Schema))
            return Fail("Rollback rifiutato: schema non contrattuale. Backup conservato.", "OwnershipConflict");
        SetupOperationResult? keyCheck = ValidateInstallerCliUninstallKey(roots, cliKey);
        if (keyCheck != null) return keyCheck;
        if (!TryValidateSchema2State(state, roots, requireBackup: true, out string stateError))
            return Fail("Rollback non autorizzato: " + stateError + " Backup conservato.", "OwnershipConflict");
        try { SparseObservationIo.WriteRestoreAttempt(roots, state); }
        catch (IOException ex)
        {
            return Fail("Tentativo di restore non persistito. Nessuna compensazione. " + ex.Message, "IoError");
        }
        return new SetupOperationResult
        {
            Success = true,
            ExitCode = InstallerTxnContract.ExitOk,
            Message = "Tentativo di restore autorizzato. Le compensazioni sparse precedono la verifica globale."
        };
    }

    internal static SetupOperationResult Rollback(FlixInstallRoots roots, IRegistryStore? registry, ISparsePackageStore? sparseStore = null)
    {
        if (SetupManagerCore.IsExecutingInsidePublic(roots.PayloadRoot))
            return Fail("Rollback rifiutato: il processo è caricato dal payload da ripristinare.", "CoreInsideTree");
        if (!TryReadState(roots, out InstallerTransactionState? state, out string readError) || state == null)
            return Fail(readError.Length == 0 ? "Nessuna transazione aperta da ripristinare." : readError, ReadFailureDiagnostic(readError));
        if (!InstallerTxnContract.IsContractSchema(state.Schema))
            return RollbackV1(roots, registry, state);
        if (!SameDirectory(state.PayloadRoot, roots.PayloadRoot))
            return Fail("La transazione appartiene a un altro payload.", "PathOutsideRoot");
        if (!FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(state.UninstallRegistryKey, out _, out string storedKeyError))
            return Fail("Stato transazione con chiave uninstall non valida: " + storedKeyError, "OwnershipConflict");
        if (registry == null)
            return Fail("Registro non disponibile per rollback transazione schema 2/3.", "RollbackIncomplete");
        if (InstallerTxnContract.IsCommitPersistedPhase(state.Phase)
            || string.Equals(state.CommitDecision, "accepted", StringComparison.OrdinalIgnoreCase))
            return Fail("Rollback rifiutato: il commit è già persistito. Nessun rollback automatico dopo commit.", "CleanupIncomplete");
        ClearRollbackVerdict(roots);
        if (string.Equals(state.Phase, InstallerTxnContract.PhaseRolledBack, StringComparison.OrdinalIgnoreCase))
            return VerifyAndFinish(roots, state, registry, alreadyMarked: true, sparseStore);
        if (string.Equals(state.Phase, InstallerTxnContract.PhaseRecoveryRequired, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(state.BackupRoot) && Directory.Exists(state.BackupRoot))
        {
            // Ripresa controllata da recovery: si ritenta la compensazione senza cancellare il journal.
        }

        try
        {
            state.PreviousPhase = state.Phase;
            state.Phase = InstallerTxnContract.PhaseRollingBack;
            state.LogicalState = InstallerTxnContract.LogicalRollingBack;
            state.RollingBackUtc = DateTime.UtcNow.ToString("O");
            WriteState(roots, state);
        }
        catch (IOException) { }

        if (string.IsNullOrWhiteSpace(state.BackupRoot) || !Directory.Exists(state.BackupRoot) || SetupManagerCore.IsReparsePointPublic(state.BackupRoot))
            return Fail("Backup transazione assente o non utilizzabile. Stato conservato.", "RollbackIncomplete");
        if (!TryValidateSchema2State(state, roots, requireBackup: true, out string rollbackStateError))
            return Fail(rollbackStateError + " Backup conservato.", "OwnershipConflict");

        var errors = new List<string>();
        string diagnostic = "";
        foreach (TxnFileEntry entry in state.Entries!)
        {
            try
            {
                ApplyRollbackEntry(roots, state, entry, errors, ref diagnostic);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add(entry.RelativePath + ": " + ex.Message);
                diagnostic = Prefer(diagnostic, DiagnosticOf(ex));
            }
        }
        try { ApplyRegistryRollback(roots, state, registry, errors, ref diagnostic); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add(ex.Message);
            diagnostic = Prefer(diagnostic, DiagnosticOf(ex));
        }
        try { ApplyMenuRecovery(roots, state, registry, errors, ref diagnostic); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add(ex.Message);
            diagnostic = Prefer(diagnostic, DiagnosticOf(ex));
        }
        try { ApplySparseRecovery(roots, state, sparseStore, errors, ref diagnostic); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add(ex.Message);
            diagnostic = Prefer(diagnostic, DiagnosticOf(ex));
        }
        if (errors.Count > 0)
        {
            bool sparseFailed = diagnostic == "RecoveryRequired" || errors.Exists(e => e.Contains("sparse", StringComparison.OrdinalIgnoreCase));
            state.PreviousPhase = state.Phase;
            state.Phase = sparseFailed ? InstallerTxnContract.PhaseRecoveryRequired : state.Phase;
            state.LogicalState = sparseFailed ? InstallerTxnContract.LogicalRecoveryRequired : state.LogicalState;
            state.LastError = string.Join(" | ", errors);
            try { WriteState(roots, state); } catch (IOException) { }
            return Fail("Rollback incompleto. Backup, journal e host di recovery conservati. " + string.Join(" | ", errors),
                sparseFailed ? "RecoveryRequired" : (string.IsNullOrEmpty(diagnostic) ? "RollbackIncomplete" : diagnostic));
        }
        return VerifyAndFinish(roots, state, registry, alreadyMarked: false, sparseStore);
    }

    internal static SetupOperationResult? ValidateInstallerCliUninstallKey(FlixInstallRoots roots, string? cliKey)
    {
        if (!TryReadState(roots, out InstallerTransactionState? state, out _) || state == null)
            return null;
        if (!InstallerTxnContract.IsContractSchema(state.Schema))
            return null;
        if (!FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(state.UninstallRegistryKey, out _, out string stateKeyError))
            return Fail("Stato transazione con chiave uninstall non valida: " + stateKeyError, "OwnershipConflict");
        if (string.IsNullOrWhiteSpace(cliKey))
            return Fail("Chiave uninstall installer FLIX obbligatoria assente.", "OwnershipConflict");
        if (!FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(cliKey, out _, out string cliError))
            return Fail(cliError, "OwnershipConflict");
        if (!FlixInstallerRegistryKeys.UninstallRegistryKeysMatch(state.UninstallRegistryKey, cliKey, out string mismatch))
            return Fail(mismatch, "OwnershipConflict");
        return null;
    }

    static SetupOperationResult RollbackV1(FlixInstallRoots roots, IRegistryStore? registry, InstallerTransactionState state)
    {
        if (!Directory.Exists(state.BackupRoot))
            return Fail("Backup transazione assente: " + state.BackupRoot, "PartialUninstall");
        try
        {
            var files = SetupManagerCore.ListBackedUpRelativePaths(state.BackupRoot);
            SetupManagerCore.RestoreOwnedPayloadPublic(files, roots.PayloadRoot, state.BackupRoot);
        }
        catch (IOException ex)
        {
            return Fail("Ripristino transazione fallito: " + ex.Message, "PartialUninstall");
        }

        string installExe = Path.Combine(roots.PayloadRoot, "Flix.exe");
        if (registry != null && File.Exists(installExe))
        {
            try
            {
                SetupManagerCore.DeactivateAllMenusPublic(installExe, registry);
                ExtensionTypeClassRegistry.Remove(registry);
            }
            catch (IOException ex)
            {
                return Fail("File ripristinati ma registro non ripulito: " + ex.Message, "MenuRegistration");
            }
        }
        return new SetupOperationResult { Success = true, Message = "Ripristino versione precedente da " + state.BackupRoot };
    }

    static void ApplyRollbackEntry(FlixInstallRoots roots, InstallerTransactionState state, TxnFileEntry entry, List<string> errors, ref string diagnostic)
    {
        if (entry.Role == "foreign")
        {
            if (!HashEqualsFile(roots.PayloadRoot, entry, entry.PreSha256))
            {
                errors.Add("File estraneo non integro: " + entry.RelativePath);
                diagnostic = Prefer(diagnostic, "OwnershipConflict");
            }
            return;
        }

        bool metadata = entry.Role == "install-metadata";
        string full = FullUnder(roots.PayloadRoot, entry.RelativePath);

        if (!entry.ExistedBefore)
        {
            if (!FileExistsRegular(full)) return;
            if (!metadata)
            {
                if (string.IsNullOrWhiteSpace(entry.PostSha256))
                {
                    errors.Add("Sigillo assente, file conservato: " + entry.RelativePath);
                    diagnostic = Prefer(diagnostic, "RollbackIncomplete");
                    return;
                }
                string current = SetupManagerCore.Sha256HexPublic(full);
                if (!current.Equals(entry.PostSha256, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add("Hash attuale non coincide con il sigillo, file conservato: " + entry.RelativePath);
                    diagnostic = Prefer(diagnostic, "OwnershipConflict");
                    return;
                }
            }
            if (!TryDeleteOwned(full, roots.PayloadRoot, out string deleteError, out string deleteDiagnostic))
            {
                errors.Add(deleteError);
                diagnostic = Prefer(diagnostic, deleteDiagnostic);
            }
            return;
        }

        if (!BackupMatches(state, entry))
        {
            errors.Add("Backup non integro, file non ripristinato: " + entry.RelativePath);
            diagnostic = Prefer(diagnostic, "OwnershipConflict");
            return;
        }
        if (FileExistsRegular(full))
        {
            string current = SetupManagerCore.Sha256HexPublic(full);
            bool already = current.Equals(entry.PreSha256, StringComparison.OrdinalIgnoreCase);
            bool stillOurs = string.IsNullOrWhiteSpace(entry.PostSha256)
                || current.Equals(entry.PostSha256, StringComparison.OrdinalIgnoreCase)
                || metadata;
            if (already) return;
            if (!stillOurs)
            {
                errors.Add("Contenuto non riconducibile alla transazione, file conservato: " + entry.RelativePath);
                diagnostic = Prefer(diagnostic, "OwnershipConflict");
                return;
            }
        }
        RestoreBackup(state, entry, full);
        if (!HashEqualsFile(roots.PayloadRoot, entry, entry.PreSha256))
        {
            errors.Add("Verifica post-ripristino fallita: " + entry.RelativePath);
            diagnostic = Prefer(diagnostic, "RollbackIncomplete");
        }
    }

    static SetupOperationResult VerifyAndFinish(FlixInstallRoots roots, InstallerTransactionState state, IRegistryStore? registry, bool alreadyMarked, ISparsePackageStore? sparseStore)
    {
        var errors = new List<string>();
        string diagnostic = "";
        foreach (TxnFileEntry entry in state.Entries ?? [])
        {
            string full = FullUnder(roots.PayloadRoot, entry.RelativePath);
            if (entry.Role == "foreign" || entry.ExistedBefore)
            {
                if (!HashEqualsFile(roots.PayloadRoot, entry, entry.PreSha256))
                {
                    errors.Add("Verifica payload fallita: " + entry.RelativePath);
                    diagnostic = Prefer(diagnostic, "RollbackIncomplete");
                }
                continue;
            }
            if (FileExistsRegular(full))
            {
                errors.Add("File creato ancora presente: " + entry.RelativePath);
                diagnostic = Prefer(diagnostic, "RollbackIncomplete");
            }
        }
        if (!FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(state.UninstallRegistryKey, out _, out string verifyKeyError))
        {
            errors.Add("Chiave uninstall nello stato non valida: " + verifyKeyError);
            diagnostic = Prefer(diagnostic, "OwnershipConflict");
        }
        else if (registry == null)
        {
            errors.Add("Registro non disponibile per verifica post-rollback obbligatoria.");
            diagnostic = Prefer(diagnostic, "RollbackIncomplete");
        }
        else
        {
            bool exists = registry.KeyExists(state.UninstallRegistryKey);
            if (!state.UninstallKeyExisted && exists)
            {
                errors.Add("Registrazione uninstall ancora presente.");
                diagnostic = Prefer(diagnostic, "RollbackIncomplete");
            }
            if (state.UninstallKeyExisted && !exists)
            {
                errors.Add("Registrazione uninstall di aggiornamento assente.");
                diagnostic = Prefer(diagnostic, "RollbackIncomplete");
            }
            if (state.UninstallKeyExisted && exists)
            {
                try
                {
                    UninstallRegistrySnapshotIo.ValidateSnapshotEntries(state.UninstallValues);
                    UninstallRegistrySnapshotIo.VerifyRestoredKey(registry, state.UninstallRegistryKey, state.UninstallValues!, allowAdditionalValues: true);
                }
                catch (IOException ex)
                {
                    errors.Add(ex.Message);
                    diagnostic = Prefer(diagnostic, "RollbackIncomplete");
                }
            }
        }
        try { VerifySparsePostcondition(roots, state, sparseStore, expectedKind: "post-restore"); }
        catch (IOException ex)
        {
            errors.Add(ex.Message);
            diagnostic = Prefer(diagnostic, "RecoveryRequired");
        }
        if (state.MenusEnabledBefore && !MarkerMenusEnabled(roots))
        {
            errors.Add("Menu preesistenti assenti dopo il rollback. Rollback complessivo incompleto; backup conservato.");
            diagnostic = Prefer(diagnostic, "MenuRegistration");
        }
        if (errors.Count > 0)
        {
            bool recovery = diagnostic == "RecoveryRequired";
            state.PreviousPhase = state.Phase;
            if (recovery)
            {
                state.Phase = InstallerTxnContract.PhaseRecoveryRequired;
                state.LogicalState = InstallerTxnContract.LogicalRecoveryRequired;
            }
            state.LastError = string.Join(" | ", errors);
            try { WriteState(roots, state); } catch (IOException) { }
            return Fail("Rollback non verificato. Stato e backup conservati. " + string.Join(" | ", errors),
                string.IsNullOrEmpty(diagnostic) ? "RollbackIncomplete" : diagnostic);
        }

        try { RemoveCreatedEmptyDirectories(roots.PayloadRoot, state); }
        catch (IOException ex)
        {
            return Fail("File ripristinati ma directory non ripulite: " + ex.Message + " Stato e backup conservati.", "RollbackIncomplete");
        }

        if (!alreadyMarked)
        {
            state.PreviousPhase = state.Phase;
            state.Phase = InstallerTxnContract.PhaseRolledBack;
            state.LogicalState = InstallerTxnContract.LogicalRolledBack;
            state.RolledBackUtc = DateTime.UtcNow.ToString("O");
            try { WriteState(roots, state); }
            catch (IOException ex)
            {
                return Fail("Ripristino verificato ma stato non aggiornato. Backup conservato: " + ex.Message, "IoError");
            }
        }

        var deleteErrors = new List<string>();
        TryDeleteBackupRoot(state.BackupRoot, deleteErrors);
        if (deleteErrors.Count > 0 || (!string.IsNullOrWhiteSpace(state.BackupRoot) && Directory.Exists(state.BackupRoot)))
            return Fail("Postcondizioni verificate e stato rolled-back ma backup non rimosso. " + string.Join(" | ", deleteErrors), "RollbackIncomplete");

        WriteRollbackVerdict(roots, "ROLLED_BACK");
        return new SetupOperationResult
        {
            Success = true,
            Idempotent = alreadyMarked,
            ExitCode = InstallerTxnContract.ExitOk,
            LogicalState = InstallerTxnContract.LogicalRolledBack,
            Message = alreadyMarked
                ? "Rollback già verificato."
                : "Rollback verificato. Payload ricondotto allo stato pre-transazione."
        };
    }

    static void ApplyRegistryRollback(FlixInstallRoots roots, InstallerTransactionState state, IRegistryStore? registry, List<string> errors, ref string diagnostic)
    {
        if (!FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(state.UninstallRegistryKey, out _, out string keyError))
        {
            errors.Add("Chiave uninstall nello stato non valida: " + keyError);
            diagnostic = Prefer(diagnostic, "OwnershipConflict");
            return;
        }
        if (registry == null)
        {
            errors.Add("Registro non disponibile per rollback registrazione uninstall.");
            diagnostic = Prefer(diagnostic, "RollbackIncomplete");
            return;
        }
        bool exists = registry.KeyExists(state.UninstallRegistryKey);
        if (!state.UninstallKeyExisted)
        {
            if (!exists) return;
            if (!UninstallKeyOwnedByPayload(roots, registry, state.UninstallRegistryKey))
            {
                errors.Add("Registrazione uninstall non di proprietà di questa transazione. Non rimossa.");
                diagnostic = Prefer(diagnostic, "OwnershipConflict");
                return;
            }
            if (registry.SubKeys(state.UninstallRegistryKey).Count > 0)
            {
                errors.Add("La chiave uninstall ha sottochiavi. Non rimossa.");
                diagnostic = Prefer(diagnostic, "OwnershipConflict");
                return;
            }
            foreach (string name in registry.ValueNames(state.UninstallRegistryKey))
            {
                if (OwnedUninstallValueNames.Contains(name)) continue;
                errors.Add("Valore registry estraneo sopravvenuto, chiave non rimossa: " + name);
                diagnostic = Prefer(diagnostic, "OwnershipConflict");
                return;
            }
            registry.DeleteKey(state.UninstallRegistryKey);
            return;
        }
        if (!exists)
        {
            errors.Add("Chiave uninstall preesistente assente.");
            diagnostic = Prefer(diagnostic, "RollbackIncomplete");
            return;
        }
        try { UninstallRegistrySnapshotIo.ValidateSnapshotEntries(state.UninstallValues); }
        catch (IOException ex)
        {
            errors.Add(ex.Message);
            diagnostic = Prefer(diagnostic, "RollbackIncomplete");
            return;
        }
        foreach (RegistryValueSnapshot value in state.UninstallValues!)
            UninstallRegistrySnapshotIo.RestoreValue(registry, state.UninstallRegistryKey, value);
        try { UninstallRegistrySnapshotIo.VerifyRestoredKey(registry, state.UninstallRegistryKey, state.UninstallValues!, allowAdditionalValues: true); }
        catch (IOException ex)
        {
            errors.Add(ex.Message);
            diagnostic = Prefer(diagnostic, "RollbackIncomplete");
        }
    }

    static bool UninstallKeyOwnedByPayload(FlixInstallRoots roots, IRegistryStore registry, string key)
    {
        string name = registry.Read(key, "DisplayName") ?? "";
        string uninstall = registry.Read(key, "UninstallString") ?? "";
        string location = registry.Read(key, "InstallLocation") ?? "";
        string expectedExe = Path.Combine(roots.PayloadRoot, "unins000.exe");
        if (!name.Equals("FLIX", StringComparison.Ordinal)) return false;
        if (uninstall.IndexOf(expectedExe, StringComparison.OrdinalIgnoreCase) < 0) return false;
        if (string.IsNullOrWhiteSpace(location)) return true;
        return SameDirectory(location.Trim().Trim('"'), roots.PayloadRoot);
    }

    static void CaptureRegistry(InstallerTransactionState state, IRegistryStore? registry, bool existedOnly)
    {
        _ = existedOnly;
        if (!FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(state.UninstallRegistryKey, out _, out string keyError))
            throw new IOException("Chiave uninstall obbligatoria non valida nello stato: " + keyError);
        if (registry == null)
            throw new IOException("Registro non disponibile per snapshot registrazione uninstall.");
        state.UninstallKeyExisted = registry.KeyExists(state.UninstallRegistryKey);
        state.UninstallValues = [];
        if (!state.UninstallKeyExisted) return;
        UninstallRegistrySnapshotIo.CaptureKey(registry, state.UninstallRegistryKey, state.UninstallValues);
        UninstallRegistrySnapshotIo.ValidateSnapshotEntries(state.UninstallValues);
    }

    static TxnFileEntry CapturePlanned(string payload, string backupRoot, string relative, IReadOnlySet<string> distribution, ref int backedUp)
    {
        if (!SetupManagerCore.TrySafeRelativePublic(payload, relative, out string full, out string error))
            throw new IOException(error);
        string role = RoleFor(relative, distribution);
        bool exists = FileExistsRegular(full);
        var entry = new TxnFileEntry
        {
            RelativePath = relative.Replace('\\', '/'),
            Role = role,
            ExistedBefore = exists,
            Action = exists ? "overwrite-planned" : "create-planned"
        };
        if (!exists) return entry;
        if (SetupManagerCore.IsReparsePointPublic(full))
            throw new IOException("Reparse point: " + relative);
        entry.PreSha256 = SetupManagerCore.Sha256HexPublic(full);
        entry.BackupRelative = entry.RelativePath;
        if (!SetupManagerCore.TrySafeRelativePublic(backupRoot, entry.BackupRelative, out string backup, out string backupError))
            throw new IOException(backupError);
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        File.Copy(full, backup, true);
        string copied = SetupManagerCore.Sha256HexPublic(backup);
        if (!copied.Equals(entry.PreSha256, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Backup non integro: " + relative);
        backedUp++;
        return entry;
    }

    static string RoleFor(string relative, IReadOnlySet<string> distribution)
    {
        string norm = relative.Replace('\\', '/');
        if (distribution.Contains(norm)) return "distribution";
        if (MetadataNames.Contains(norm, StringComparer.OrdinalIgnoreCase)) return "install-metadata";
        if (InnoUninstallerNames.Contains(norm, StringComparer.OrdinalIgnoreCase)) return "inno-uninstaller";
        return "distribution";
    }

    static List<string> ReadDistributionFiles(string path)
    {
        DistributionManifestDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize<DistributionManifestDocument>(File.ReadAllText(path), JsonOptions());
        }
        catch (JsonException ex)
        {
            throw new IOException("Manifesto di distribuzione corrotto: " + ex.Message);
        }
        if (doc == null || !string.Equals(doc.Schema, DistributionSchema, StringComparison.Ordinal))
            throw new IOException("Schema del manifesto di distribuzione non valido.");
        var files = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in doc.Files ?? [])
        {
            string relative = (raw ?? "").Replace('\\', '/').Trim();
            if (!seen.Add(relative)) throw new IOException("Percorso duplicato nel manifesto di distribuzione: " + relative);
            files.Add(relative);
        }
        return files;
    }

    static bool BackupMatches(InstallerTransactionState state, TxnFileEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.BackupRelative) || string.IsNullOrWhiteSpace(entry.PreSha256)) return false;
        if (!SetupManagerCore.TrySafeRelativePublic(state.BackupRoot, entry.BackupRelative, out string backup, out _)) return false;
        if (!FileExistsRegular(backup)) return false;
        try { return SetupManagerCore.Sha256HexPublic(backup).Equals(entry.PreSha256, StringComparison.OrdinalIgnoreCase); }
        catch (IOException) { return false; }
    }

    static void RestoreBackup(InstallerTransactionState state, TxnFileEntry entry, string destination)
    {
        if (!SetupManagerCore.TrySafeRelativePublic(state.BackupRoot, entry.BackupRelative, out string backup, out string error))
            throw new IOException(error);
        if (SetupManagerCore.IsReparsePointPublic(backup) || (File.Exists(destination) && SetupManagerCore.IsReparsePointPublic(destination)))
            throw new IOException("Reparse point durante il ripristino: " + entry.RelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (File.Exists(destination))
        {
            FileAttributes attrs = File.GetAttributes(destination);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(destination, attrs & ~FileAttributes.ReadOnly);
        }
        File.Copy(backup, destination, true);
    }

    static bool TryDeleteOwned(string full, string root, out string error, out string diagnostic)
    {
        error = "";
        diagnostic = "";
        if (!FileExistsRegular(full)) return true;
        if (!SetupManagerCore.TryOpenExclusivePublic(full, out error, out diagnostic)) return false;
        try
        {
            SetupManagerCore.DeleteVerifiedFilePublic(full, root);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            diagnostic = DiagnosticOf(ex);
            return false;
        }
    }

    static bool HashEqualsFile(string root, TxnFileEntry entry, string expected)
    {
        if (!SetupManagerCore.TrySafeRelativePublic(root, entry.RelativePath, out string full, out _)) return false;
        if (!FileExistsRegular(full)) return false;
        if (SetupManagerCore.IsReparsePointPublic(full)) return false;
        try { return SetupManagerCore.Sha256HexPublic(full).Equals(expected, StringComparison.OrdinalIgnoreCase); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    static string FullUnder(string root, string relative)
    {
        if (!SetupManagerCore.TrySafeRelativePublic(root, relative, out string full, out string error))
            throw new IOException(error);
        return full;
    }

    static bool FileExistsRegular(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            return !SetupManagerCore.IsReparsePointPublic(path);
        }
        catch (IOException) { return false; }
    }

    static List<string> ListRelativeDirectories(string root)
    {
        var list = new List<string>();
        var stack = new Stack<string>();
        stack.Push(Path.GetFullPath(root));
        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            foreach (string child in Directory.EnumerateDirectories(dir))
            {
                if (SetupManagerCore.IsReparsePointPublic(child))
                    throw new IOException("Reparse point: " + child);
                list.Add(Path.GetRelativePath(root, child).Replace('\\', '/'));
                stack.Push(child);
            }
        }
        return list;
    }

    static void RemoveCreatedEmptyDirectories(string payload, InstallerTransactionState state)
    {
        if (!Directory.Exists(payload) || SetupManagerCore.IsReparsePointPublic(payload)) return;
        var keep = new HashSet<string>(state.PreExistingDirectories ?? [], StringComparer.OrdinalIgnoreCase);
        var found = ListRelativeDirectories(payload);
        foreach (string relative in found.OrderByDescending(item => item.Length))
        {
            if (keep.Contains(relative)) continue;
            if (!SetupManagerCore.TrySafeRelativePublic(payload, relative, out string full, out _)) continue;
            if (!Directory.Exists(full) || SetupManagerCore.IsReparsePointPublic(full)) continue;
            if (Directory.EnumerateFileSystemEntries(full).Any()) continue;
            Directory.Delete(full, false);
        }
        if (!state.PayloadDirectoryExisted && !Directory.EnumerateFileSystemEntries(payload).Any())
            Directory.Delete(payload, false);
    }

    static bool TryValidateSchema2State(InstallerTransactionState state, FlixInstallRoots roots, bool requireBackup, out string error)
    {
        error = "";
        if (!InstallerTxnContract.IsContractSchema(state.Schema))
        {
            error = "Schema transazione non è un contratto riconosciuto (2/3).";
            return false;
        }
        if (string.IsNullOrWhiteSpace(state.Phase))
        {
            error = "Fase transazione assente.";
            return false;
        }
        if (!FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(state.UninstallRegistryKey, out _, out string keyError))
        {
            error = "Chiave uninstall obbligatoria assente o non valida: " + keyError;
            return false;
        }
        if (state.Entries == null)
        {
            error = "Stato incompleto: Entries assente (non viene coercizzato a lista vuota).";
            return false;
        }
        if (state.UninstallValues == null)
        {
            error = "Stato incompleto: UninstallValues assente (non viene coercizzato a lista vuota).";
            return false;
        }
        if (state.PreExistingDirectories == null)
        {
            error = "Stato incompleto: PreExistingDirectories assente.";
            return false;
        }
        if (state.Sparse == null)
        {
            error = "Stato incompleto: snapshot sparse assente.";
            return false;
        }
        try { SparseTransactionIo.ValidateSnapshot(state.Sparse); }
        catch (IOException ex)
        {
            error = ex.Message;
            return false;
        }
        if (requireBackup)
        {
            if (string.IsNullOrWhiteSpace(state.BackupRoot) || !Directory.Exists(state.BackupRoot) || SetupManagerCore.IsReparsePointPublic(state.BackupRoot))
            {
                error = "Backup transazione assente o non utilizzabile.";
                return false;
            }
        }
        if (!string.IsNullOrWhiteSpace(state.PayloadRoot) && !SameDirectory(state.PayloadRoot, roots.PayloadRoot))
        {
            error = "PayloadRoot nello stato non coincide con il payload corrente.";
            return false;
        }
        return true;
    }

    static bool MarkerMenusEnabled(FlixInstallRoots roots)
    {
        string path = FlixInstallLayout.ProductMarkerPath(roots);
        if (!FileExistsRegular(path)) return false;
        try
        {
            var marker = JsonSerializer.Deserialize<FlixInstallMarker>(File.ReadAllText(path), JsonOptions());
            return marker != null && marker.ContextMenusEnabled;
        }
        catch (JsonException) { return false; }
        catch (IOException) { return false; }
    }

    static void ApplyMenuRecovery(FlixInstallRoots roots, InstallerTransactionState state, IRegistryStore registry, List<string> errors, ref string diagnostic)
    {
        if (state.MenusEnabledBefore) return;
        string exe = Path.Combine(roots.PayloadRoot, "Flix.exe");
        if (!ContextMenuNext.IsLaboratoryPath(exe) && !ContextMenuNext.IsStableInstallPath(exe))
            return;
        try
        {
            SetupManagerCore.DeactivateAllMenusPublic(exe, registry);
            ExtensionTypeClassRegistry.Remove(registry);
        }
        catch (IOException ex)
        {
            errors.Add("Recupero menu/estensioni non riuscito: " + ex.Message);
            diagnostic = Prefer(diagnostic, "MenuRegistration");
        }
    }

    static void ApplySparseRecovery(FlixInstallRoots roots, InstallerTransactionState state, ISparsePackageStore? sparseStore, List<string> errors, ref string diagnostic)
    {
        if (state.Sparse == null || !state.Sparse.Verifiable)
        {
            errors.Add("Snapshot sparse non verificabile. Rollback complessivo incompleto; backup conservato.");
            diagnostic = Prefer(diagnostic, "RecoveryRequired");
            return;
        }
        if (sparseStore == null)
        {
            ISparsePackageStore? evidence = SparseObservationIo.TryOpen(roots, state, productionPath: true, expectedKind: "post-restore", out string evidenceError);
            if (evidence == null)
            {
                errors.Add("Restore sparse non verificabile: " + evidenceError + " Compensazione parziale sicura soltanto; RECOVERY_REQUIRED.");
                diagnostic = Prefer(diagnostic, "RecoveryRequired");
                return;
            }
            try { VerifyCapturedMatchesBaseline(state, evidence.Capture()); }
            catch (IOException ex)
            {
                errors.Add(ex.Message);
                diagnostic = Prefer(diagnostic, "RecoveryRequired");
            }
            return;
        }
        try { SparseTransactionIo.Restore(sparseStore, state.Sparse); }
        catch (IOException ex)
        {
            errors.Add(ex.Message);
            diagnostic = Prefer(diagnostic, "RecoveryRequired");
        }
    }

    static void VerifySparsePostcondition(FlixInstallRoots roots, InstallerTransactionState state, ISparsePackageStore? sparseStore, string expectedKind)
    {
        if (state.Sparse == null || !state.Sparse.Captured || !state.Sparse.Verifiable)
            throw new IOException("Stato sparse non verificabile. Rollback complessivo incompleto.");
        ISparsePackageStore? store = sparseStore;
        if (store == null)
        {
            store = SparseObservationIo.TryOpen(roots, state, productionPath: true, expectedKind, out string evidenceError);
            if (store == null)
                throw new IOException("Osservazione sparse assente o non qualificabile. Flag ChangedByTransaction ignorato. " + evidenceError);
        }
        SparseSnapshot actual = store.Capture();
        SparseTransactionIo.ValidateSnapshot(actual);
        if (sparseStore == null)
        {
            if (string.IsNullOrWhiteSpace(state.OpenedUtc)
                || !DateTimeOffset.TryParse(state.OpenedUtc, out DateTimeOffset opened)
                || !DateTimeOffset.TryParse(actual.CapturedUtc, out DateTimeOffset observed)
                || observed < opened)
                throw new IOException("Osservazione sparse precedente all'apertura della transazione o non correlata. Post-restore non osservato.");
        }
        if (SparseObservationIo.IsSimulatedCaptureSource(actual.CaptureSource) && sparseStore == null)
            throw new IOException("Evidenza sparse simulata rifiutata dal percorso produttivo.");
        if (!string.IsNullOrWhiteSpace(state.UserSid) && !string.IsNullOrWhiteSpace(actual.UserSid)
            && !actual.UserSid.Equals(state.UserSid, StringComparison.OrdinalIgnoreCase))
            throw new IOException("SID utente osservato diverso da quello della transazione.");
        VerifyCapturedMatchesBaseline(state, actual);
    }

    static void VerifyCapturedMatchesBaseline(InstallerTransactionState state, SparseSnapshot actual)
    {
        if (!SparseTransactionIo.SnapshotsMatch(state.Sparse!, actual))
            throw new IOException("Postcondizione sparse diversa dallo snapshot pre-transazione.");
    }

    static bool TryVerifyCommitPostconditions(FlixInstallRoots roots, InstallerTransactionState state, ISparsePackageStore? sparseStore, IRegistryStore? registry, out string error)
    {
        error = "";
        foreach (TxnFileEntry entry in state.Entries ?? [])
        {
            string full = FullUnder(roots.PayloadRoot, entry.RelativePath);
            if (entry.Role == "foreign")
            {
                if (!HashEqualsFile(roots.PayloadRoot, entry, entry.PreSha256))
                {
                    error = "Commit rifiutato: file estraneo alterato " + entry.RelativePath;
                    return false;
                }
                continue;
            }
            if (entry.Role == "distribution"
                && string.Equals(entry.Action, "create-planned", StringComparison.OrdinalIgnoreCase)
                && !entry.ExistedBefore
                && string.IsNullOrWhiteSpace(entry.PostSha256))
            {
                error = "Commit rifiutato: file previsto non sigillato " + entry.RelativePath;
                return false;
            }
            if (entry.Role == "distribution")
            {
                if (!FileExistsRegular(full))
                {
                    error = "Commit rifiutato: file di distribuzione assente " + entry.RelativePath;
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(entry.PostSha256))
                {
                    string actualHash = SetupManagerCore.Sha256HexPublic(full);
                    if (!actualHash.Equals(entry.PostSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "Commit rifiutato: hash SHA256 non conforme per " + entry.RelativePath;
                        return false;
                    }
                }
            }
            else if ((entry.Role == "install-metadata" || entry.Role == "inno-uninstaller")
                && !string.IsNullOrWhiteSpace(entry.PostSha256)
                && FileExistsRegular(full))
            {
                string actualHash = SetupManagerCore.Sha256HexPublic(full);
                if (!actualHash.Equals(entry.PostSha256, StringComparison.OrdinalIgnoreCase))
                {
                    error = "Commit rifiutato: hash SHA256 non conforme per " + entry.RelativePath;
                    return false;
                }
            }
        }

        string marker = FlixInstallLayout.ProductMarkerPath(roots);
        string manifest = FlixInstallLayout.PayloadManifestPath(roots);
        bool markerExists = FileExistsRegular(marker);
        bool manifestExists = FileExistsRegular(manifest);
        if (markerExists != manifestExists)
        {
            error = "Commit rifiutato: marker e manifesto di ownership incoerenti.";
            return false;
        }
        if (markerExists)
        {
            var markerDoc = SetupManagerCore.ReadMarkerPublic(roots);
            if (markerDoc == null || !string.Equals(markerDoc.Product, "FLIX", StringComparison.OrdinalIgnoreCase))
            {
                error = "Commit rifiutato: marker di prodotto non coerente.";
                return false;
            }
            if (!string.IsNullOrWhiteSpace(state.ExpectedVersion)
                && !string.IsNullOrWhiteSpace(markerDoc.PayloadVersion)
                && !markerDoc.PayloadVersion.Equals(state.ExpectedVersion, StringComparison.OrdinalIgnoreCase))
            {
                error = "Commit rifiutato: versione marker diversa da quella attesa.";
                return false;
            }
        }

        string versionFile = Path.Combine(roots.PayloadRoot, "flix-package-version.txt");
        if (FileExistsRegular(versionFile) && !string.IsNullOrWhiteSpace(state.ExpectedVersion))
        {
            string actualVersion = File.ReadAllText(versionFile).Trim();
            if (!actualVersion.Equals(state.ExpectedVersion, StringComparison.OrdinalIgnoreCase))
            {
                error = "Commit rifiutato: versione payload diversa da quella attesa.";
                return false;
            }
        }

        if (string.IsNullOrWhiteSpace(state.UninstallRegistryKey))
        {
            error = "Commit rifiutato: chiave uninstall obbligatoria assente nello stato.";
            return false;
        }
        if (registry == null || !registry.KeyExists(state.UninstallRegistryKey))
        {
            error = "Commit rifiutato: chiave uninstall obbligatoria assente.";
            return false;
        }

        if (state.Sparse == null || !state.Sparse.Verifiable)
        {
            error = "Commit rifiutato: snapshot sparse non verificabile.";
            return false;
        }
        ISparsePackageStore? store = sparseStore;
        if (store == null)
        {
            store = SparseObservationIo.TryOpen(roots, state, productionPath: true, expectedKind: "post-register", out string evidenceError);
            if (store == null)
            {
                error = "Commit rifiutato: osservazione sparse di commit assente o non qualificabile. " + evidenceError;
                return false;
            }
        }
        try
        {
            SparseSnapshot actual = store.Capture();
            SparseTransactionIo.ValidateSnapshot(actual);
            if (SparseObservationIo.IsSimulatedCaptureSource(actual.CaptureSource) && sparseStore == null)
            {
                error = "Commit rifiutato: evidenza sparse simulata rifiutata dal percorso produttivo.";
                return false;
            }
            if (!string.IsNullOrWhiteSpace(state.UserSid) && !string.IsNullOrWhiteSpace(actual.UserSid)
                && !actual.UserSid.Equals(state.UserSid, StringComparison.OrdinalIgnoreCase))
            {
                error = "Commit rifiutato: SID utente sparse diverso.";
                return false;
            }
            if (!string.IsNullOrWhiteSpace(actual.ExternalLocationStatus)
                && actual.ExternalLocationStatus.Equals("not-observable", StringComparison.OrdinalIgnoreCase)
                && actual.Packages.Count > 0)
            {
                error = "Commit rifiutato: ExternalLocation non osservabile.";
                return false;
            }
        }
        catch (IOException ex)
        {
            error = ex.Message;
            return false;
        }
        return true;
    }

    static readonly HashSet<string> OwnedUninstallValueNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "DisplayName", "UninstallString", "QuietUninstallString", "InstallLocation", "DisplayIcon",
        "Publisher", "DisplayVersion", "EstimatedSize", "NoModify", "NoRepair", "InstallDate",
        "URLInfoAbout", "HelpLink", "Inno Setup: Setup Version", "Inno Setup: App Path", "Inno Setup: Icon Index",
        "Inno Setup: User", "Inno Setup: Selected Tasks", "Inno Setup: Deselected Tasks", "Inno Setup: Language"
    };

    static bool JournalArtifactsExist(FlixInstallRoots roots)
    {
        string dir = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
        if (!Directory.Exists(dir)) return false;
        string primary = Path.Combine(dir, StateFileName);
        if (File.Exists(primary) || File.Exists(primary + ".bak")) return true;
        return Directory.EnumerateFiles(dir, "active-transaction.gen.*.json").Any();
    }

    static bool IsAuthorizedResume(InstallerTransactionState existing, string distributionSha, string declaredFilesHash, string payload, string userData, string? resumeTransactionId)
    {
        if (string.IsNullOrWhiteSpace(resumeTransactionId) || string.IsNullOrWhiteSpace(existing.TransactionId)) return false;
        if (!resumeTransactionId.Equals(existing.TransactionId, StringComparison.OrdinalIgnoreCase)) return false;
        if (!InstallerTxnContract.IsContractSchema(existing.Schema)) return false;
        if (!distributionSha.Equals(existing.DistributionSha256 ?? "", StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(existing.DeclaredFilesHash)
            && !existing.DeclaredFilesHash.Equals(declaredFilesHash, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!SameDirectory(existing.PayloadRoot, payload)) return false;
        if (!string.IsNullOrWhiteSpace(existing.UserDataRootAuthorized) && !SameDirectory(existing.UserDataRootAuthorized, userData))
            return false;
        if (!string.IsNullOrWhiteSpace(existing.UserSid)
            && !existing.UserSid.Equals(InstallerTxnContract.CurrentUserSid(), StringComparison.OrdinalIgnoreCase))
            return false;
        return existing.Phase.Equals(InstallerTxnContract.PhaseOpen, StringComparison.OrdinalIgnoreCase)
            || existing.Phase.Equals(InstallerTxnContract.PhaseSealed, StringComparison.OrdinalIgnoreCase);
    }

    static string DeclaredFilesDigest(IReadOnlyList<string> files)
    {
        string canonical = string.Join("\n", files.OrderBy(file => file, StringComparer.OrdinalIgnoreCase));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    static string ReadCandidateVersion(string manifestPath)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        if (doc.RootElement.TryGetProperty("PayloadVersion", out JsonElement version)
            && version.ValueKind == JsonValueKind.String)
            return version.GetString()?.Trim() ?? "";
        return "";
    }

    static void ClearRollbackVerdict(FlixInstallRoots roots)
    {
        string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), RollbackVerdictFileName);
        if (!File.Exists(path) || SetupManagerCore.IsReparsePointPublic(path)) return;
        SetupManagerCore.DeleteVerifiedFilePublic(path, roots.UserDataRoot);
    }

    static void WriteRollbackVerdict(FlixInstallRoots roots, string verdict)
    {
        string dir = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, RollbackVerdictFileName), verdict + Environment.NewLine);
    }

    internal static void RecordUninstallIntentions(FlixInstallRoots roots, bool removePreferences, bool removeLogs, bool removeOwnedUserData)
    {
        if (!TryReadState(roots, out InstallerTransactionState? state, out _) || state == null) return;
        if (!string.Equals(state.Kind, "uninstall", StringComparison.OrdinalIgnoreCase)) return;
        state.RemovePreferencesIntended = removePreferences;
        state.RemoveLogsIntended = removeLogs;
        state.RemoveOwnedUserDataIntended = removeOwnedUserData;
        state.ResidualsPending = true;
        WriteState(roots, state);
    }

    internal static SetupOperationResult AdmitRecoveryHost(FlixInstallRoots roots, string destination)
    {
        if (string.IsNullOrWhiteSpace(destination))
            return Fail("Recovery-host: destinazione assente.", "PathOutsideRoot");
        string dest = Path.GetFullPath(destination);
        string allowed = Path.GetFullPath(Path.Combine(roots.UserDataRoot, "installer-transaction", "recovery-host"));
        if (!dest.Equals(allowed, StringComparison.OrdinalIgnoreCase))
            return Fail("Recovery-host fuori dal contenimento autorizzato.", "PathOutsideRoot");
        if (SetupManagerCore.IsReparsePointPublic(dest) || (Directory.Exists(Path.GetDirectoryName(dest)!) && SetupManagerCore.IsReparsePointPublic(Path.GetDirectoryName(dest)!)))
            return Fail("Recovery-host su reparse point.", "ReparsePoint");
        if (!TryReadState(roots, out InstallerTransactionState? state, out string error))
            return Fail("Recovery-host non sostituibile: journal non determinabile. " + error, "RecoveryRequired");
        if (Directory.Exists(dest))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(dest, "*", SearchOption.AllDirectories))
            {
                if (SetupManagerCore.IsReparsePointPublic(entry))
                    return Fail("Reparse point dentro il recovery-host.", "ReparsePoint");
                if (Path.GetFileName(entry).StartsWith("FOREIGN", StringComparison.OrdinalIgnoreCase))
                    return Fail("Recovery-host contiene una risorsa estranea: " + Path.GetFileName(entry), "OwnershipConflict");
            }
            bool ownedMarker = File.Exists(Path.Combine(dest, ".flix-recovery-host-owned.json"));
            if (!ownedMarker && Directory.EnumerateFileSystemEntries(dest).Any())
                return Fail("Recovery-host esistente senza marcatore di ownership. Non viene sovrascritto.", "OwnershipConflict");
            if (state != null && IsUnresolvedPhase(state.Phase))
                return Fail("Recovery-host non sostituibile mentre una transazione è irrisolta.", "OwnershipConflict");
        }
        return new SetupOperationResult { Success = true, Message = "Recovery-host ammissibile." };
    }

    static string ReadExpectedVersion(string payloadRoot)
    {
        string path = Path.Combine(payloadRoot, "flix-package-version.txt");
        return FileExistsRegular(path) ? File.ReadAllText(path).Trim() : "";
    }

    static bool IsUnresolvedPhase(string? phase) => InstallerTxnContract.IsUnresolvedPhase(phase);

    static bool IsActivePhase(string? phase) => IsUnresolvedPhase(phase);

    internal static bool IsTerminalPhase(string? phase) =>
        phase != null && (phase.Equals(InstallerTxnContract.PhaseRolledBack, StringComparison.OrdinalIgnoreCase)
            || phase.Equals(InstallerTxnContract.PhaseFinalized, StringComparison.OrdinalIgnoreCase));

    static bool IsNested(string left, string right)
    {
        string a = left.TrimEnd(Path.DirectorySeparatorChar);
        string b = right.TrimEnd(Path.DirectorySeparatorChar);
        return a.StartsWith(b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || b.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    static bool SameDirectory(string left, string right) =>
        Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Equals(Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    static string Prefer(string current, string next)
    {
        if (string.IsNullOrEmpty(next)) return current;
        if (string.IsNullOrEmpty(current)) return next;
        int Rank(string value) => value switch
        {
            "FileLocked" => 6,
            "ReparsePoint" => 5,
            "PathOutsideRoot" => 4,
            "CoreInsideTree" => 4,
            "OwnershipConflict" => 3,
            "RecoveryRequired" => 3,
            "RollbackIncomplete" => 2,
            "CleanupIncomplete" => 2,
            _ => 1
        };
        return Rank(next) > Rank(current) ? next : current;
    }

    static string DiagnosticOf(Exception ex)
    {
        if (ex.Message.Contains("Reparse", StringComparison.OrdinalIgnoreCase)) return "ReparsePoint";
        if (ex.Message.Contains("fuori root", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("traversal", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("assoluto", StringComparison.OrdinalIgnoreCase))
            return "PathOutsideRoot";
        int code = ex.HResult & 0xFFFF;
        if (code is 32 or 33) return "FileLocked";
        return ex is UnauthorizedAccessException ? "AccessDenied" : "IoError";
    }

    static SetupOperationResult Fail(string message, string diagnostic) =>
        new()
        {
            Success = false,
            Diagnostic = diagnostic,
            ExitCode = InstallerTxnContract.ExitFromDiagnostic(diagnostic, success: false),
            LogicalState = diagnostic == "RecoveryRequired"
                ? InstallerTxnContract.LogicalRecoveryRequired
                : diagnostic == "CleanupIncomplete"
                    ? InstallerTxnContract.LogicalCleanupPending
                    : "",
            Message = message + Environment.NewLine + "DIAGNOSTIC=" + diagnostic
        };

    internal static void PruneEphemeralBackupDirectories(FlixInstallRoots roots, ICollection<string>? errors = null)
    {
        string backup = FlixInstallLayout.BackupDirectory(roots);
        if (!Directory.Exists(backup) || SetupManagerCore.IsReparsePointPublic(backup)) return;
        string? activeRoot = null;
        if (TryReadState(roots, out InstallerTransactionState? open, out _) && open != null && IsActivePhase(open.Phase))
            activeRoot = Path.GetFullPath(open.BackupRoot);

        foreach (string dir in Directory.EnumerateDirectories(backup))
        {
            string name = Path.GetFileName(dir);
            if (!name.StartsWith("pre-configure-", StringComparison.OrdinalIgnoreCase)
                && !name.StartsWith("pre-update-", StringComparison.OrdinalIgnoreCase)
                && !name.StartsWith("pre-overwrite-", StringComparison.OrdinalIgnoreCase))
                continue;
            if (activeRoot != null && string.Equals(Path.GetFullPath(dir), activeRoot, StringComparison.OrdinalIgnoreCase))
                continue;
            TryDeleteBackupRoot(dir, errors);
        }
    }

    internal static void PlanResidualCleanup(FlixInstallRoots roots, ICollection<string> deleteFiles, ICollection<string> errors)
    {
        if (HasUnresolvedTransaction(roots))
        {
            errors.Add("Pulizia residui rifiutata: journal transazionale ancora irrisolto.");
            return;
        }
        string backup = FlixInstallLayout.BackupDirectory(roots);
        if (!Directory.Exists(backup) || SetupManagerCore.IsReparsePointPublic(backup))
            return;
        foreach (string file in Directory.EnumerateFiles(backup, "*", SearchOption.AllDirectories))
            FlixOwnership.PlanOwnedUserResidualFile(roots, file, deleteFiles, errors);
        string txn = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
        if (Directory.Exists(txn) && !SetupManagerCore.IsReparsePointPublic(txn))
        {
            foreach (string file in Directory.EnumerateFiles(txn, "*", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(file);
                if (name.Equals(StateFileName, StringComparison.OrdinalIgnoreCase)
                    || name.Equals(StateFileName + ".bak", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("active-transaction.gen.", StringComparison.OrdinalIgnoreCase)
                    || name.Equals(SparseObservationIo.ObservationFileName, StringComparison.OrdinalIgnoreCase))
                    continue;
                FlixOwnership.PlanOwnedUserResidualFile(roots, file, deleteFiles, errors);
            }
        }
    }

    static void WriteState(FlixInstallRoots roots, InstallerTransactionState state)
    {
        state.JournalGeneration = Math.Max(1, state.JournalGeneration + 1);
        state.LogicalState = string.IsNullOrWhiteSpace(state.LogicalState)
            ? InstallerTxnContract.LogicalStateFromPhase(state.Phase)
            : state.LogicalState;
        string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), StateFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        InstallerTransactionJournal.JournalWriteResult written = InstallerTransactionJournal.WriteDurable(
            path, JsonSerializer.Serialize(state, JsonOptions()), state.JournalGeneration);
        if (!written.PrimaryPersisted)
            throw new IOException(string.IsNullOrWhiteSpace(written.Error) ? "Journal non persistito." : written.Error);
    }

    static void DeleteStateFile(FlixInstallRoots roots)
    {
        string dir = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
        foreach (string name in new[] { StateFileName, StateFileName + ".bak", StateFileName + ".tmp" })
        {
            string path = Path.Combine(dir, name);
            if (!File.Exists(path)) continue;
            SetupManagerCore.DeleteVerifiedFilePublic(path, roots.UserDataRoot);
        }
        if (!Directory.Exists(dir) || SetupManagerCore.IsReparsePointPublic(dir)) return;
        foreach (string gen in Directory.EnumerateFiles(dir, "active-transaction.gen.*.json"))
            SetupManagerCore.DeleteVerifiedFilePublic(gen, roots.UserDataRoot);
    }

    static string ReadFailureDiagnostic(string readError)
    {
        if (string.IsNullOrEmpty(readError)) return "TransactionMissing";
        if (readError.Contains("non determinabile", StringComparison.OrdinalIgnoreCase)
            || readError.Contains("divergenti", StringComparison.OrdinalIgnoreCase)
            || readError.Contains("corrotto", StringComparison.OrdinalIgnoreCase)
            || readError.Contains("illeggibile", StringComparison.OrdinalIgnoreCase))
            return "RecoveryRequired";
        return "IoError";
    }

    static bool TryReadState(FlixInstallRoots roots, out InstallerTransactionState? state, out string error)
    {
        state = null;
        error = "";
        string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), StateFileName);
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return true;
        if (SetupManagerCore.IsReparsePointPublic(path))
        {
            error = "Stato transazione è un reparse point.";
            return false;
        }
        string raw;
        try
        {
            raw = InstallerTransactionJournal.ReadAuthoritative(path, out _);
            state = JsonSerializer.Deserialize<InstallerTransactionState>(raw, JsonOptions());
        }
        catch (IOException ex)
        {
            error = "Stato transazione illeggibile: " + ex.Message;
            return false;
        }
        catch (JsonException ex)
        {
            error = "Stato transazione corrotto: " + ex.Message;
            return false;
        }
        if (state == null
            || (!string.Equals(state.Schema, SchemaVersion, StringComparison.Ordinal)
                && !InstallerTxnContract.IsContractSchema(state.Schema)))
        {
            error = "Stato transazione non valido o schema sconosciuto.";
            state = null;
            return false;
        }
        return true;
    }

    static void TryDeleteBackupRoot(string backupRoot, ICollection<string>? errors = null)
    {
        try { SetupManagerCore.TryDeleteDirectoryPublic(backupRoot); }
        catch (IOException ex) { errors?.Add(ex.Message); }
    }

    static JsonSerializerOptions JsonOptions() => new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
}
