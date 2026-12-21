using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Flix;

internal enum FlixPathOwnershipKind
{
    PayloadOwned,
    AcquiredOwned,
    ExternalForeign,
    Modified,
    Ambiguous,
    Unknown
}

internal enum EngineTransactionPhase
{
    Pending,
    Staged,
    Verified,
    Activated,
    Committed,
    CleanupPending,
    Closed
}

internal sealed class FlixAcquiredFileEntry
{
    [JsonPropertyName("relativePath")]
    public string RelativePath { get; init; } = "";

    [JsonPropertyName("sha256")]
    public string Sha256 { get; init; } = "";
}

internal sealed class FlixAcquiredEngineEntry
{
    [JsonPropertyName("engineId")]
    public string EngineId { get; init; } = "";

    [JsonPropertyName("version")]
    public string Version { get; init; } = "";

    [JsonPropertyName("origin")]
    public string Origin { get; init; } = "flix-acquisition";

    [JsonPropertyName("publisher")]
    public string? Publisher { get; init; }

    [JsonPropertyName("license")]
    public string? License { get; init; }

    [JsonPropertyName("acquiredUtc")]
    public string AcquiredUtc { get; init; } = "";

    [JsonPropertyName("archiveSha256")]
    public string? ArchiveSha256 { get; init; }

    [JsonPropertyName("catalogSchemaVersion")]
    public int CatalogSchemaVersion { get; init; } = 1;

    [JsonPropertyName("transactionState")]
    public string TransactionState { get; init; } = "committed";

    [JsonPropertyName("files")]
    public List<FlixAcquiredFileEntry> Files { get; init; } = [];
}

internal sealed class FlixAcquiredEnginesManifest
{
    [JsonPropertyName("product")]
    public string Product { get; init; } = "FLIX";

    [JsonPropertyName("schemaVersion")]
    public string SchemaVersion { get; init; } = "2";

    [JsonPropertyName("engines")]
    public List<FlixAcquiredEngineEntry> Engines { get; init; } = [];
}

internal sealed class FlixEngineTransactionRecord
{
    [JsonPropertyName("engineId")]
    public string EngineId { get; init; } = "";

    [JsonPropertyName("phase")]
    public string Phase { get; init; } = EngineTransactionPhase.Pending.ToString();

    [JsonPropertyName("stagingPath")]
    public string? StagingPath { get; init; }

    [JsonPropertyName("packagePath")]
    public string? PackagePath { get; init; }

    [JsonPropertyName("targetRelativePath")]
    public string? TargetRelativePath { get; init; }

    [JsonPropertyName("archiveSha256")]
    public string? ArchiveSha256 { get; init; }

    [JsonPropertyName("binarySha256")]
    public string? BinarySha256 { get; init; }

    [JsonPropertyName("version")]
    public string? Version { get; init; }

    [JsonPropertyName("publisher")]
    public string? Publisher { get; init; }

    [JsonPropertyName("license")]
    public string? License { get; init; }

    [JsonPropertyName("catalogSchemaVersion")]
    public int CatalogSchemaVersion { get; init; }

    [JsonPropertyName("origin")]
    public string? Origin { get; init; }

    [JsonPropertyName("verifiedFiles")]
    public List<FlixAcquiredFileEntry> VerifiedFiles { get; init; } = [];

    [JsonPropertyName("failureReason")]
    public string? FailureReason { get; init; }

    [JsonPropertyName("integrityFailed")]
    public bool IntegrityFailed { get; init; }

    [JsonPropertyName("updatedUtc")]
    public string UpdatedUtc { get; init; } = "";
}

internal readonly record struct EngineRecoveryResult(
    bool TransactionPresent,
    bool Committed,
    bool EngineUsable,
    bool EvidencePreserved,
    string Diagnostic);

internal static class FlixOwnership
{
    static readonly Regex DistributionManifestPattern = new(@"^MANIFEST-SHA256-build-\d+\.txt$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Sha256HexPattern = new("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);
    static readonly HashSet<string> TrustedOrigins = new(StringComparer.OrdinalIgnoreCase)
    {
        "flix-acquisition",
        "flix-acquisition-simulated",
        "legacy-marker-migration"
    };

    internal static string Sha256HexFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    internal static string Sha256HexBytes(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    internal static FlixPathOwnershipKind ClassifyRelativePath(string relative, FlixInstallRoots roots)
    {
        string norm = NormalizeRelative(relative);
        if (IsDistributionMetadata(norm)) return FlixPathOwnershipKind.PayloadOwned;
        if (!norm.StartsWith("tools/", StringComparison.OrdinalIgnoreCase)
            && !norm.Equals("tools", StringComparison.OrdinalIgnoreCase))
        {
            return FlixPathOwnershipKind.PayloadOwned;
        }

        FlixAcquiredEnginesManifest? inventory = TryLoadInventory(roots);
        if (inventory != null)
        {
            foreach (FlixAcquiredEngineEntry engine in inventory.Engines)
            {
                FlixAcquiredFileEntry? file = engine.Files.FirstOrDefault(f =>
                    norm.Equals(NormalizeRelative(f.RelativePath), StringComparison.OrdinalIgnoreCase));
                if (file == null) continue;
                if (!TryResolveOwnedEngineFile(roots, norm, out string full)) return FlixPathOwnershipKind.Ambiguous;
                if (!File.Exists(full)) return FlixPathOwnershipKind.Ambiguous;
                string actual = Sha256HexFile(full);
                return actual.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase)
                    ? FlixPathOwnershipKind.AcquiredOwned
                    : FlixPathOwnershipKind.Modified;
            }
        }

        EngineCatalogEntry? catalog = CatalogForToolPath(norm);
        if (catalog?.OwnershipMarkerRelativePath != null)
        {
            string markerRel = NormalizeRelative(catalog.OwnershipMarkerRelativePath);
            if (TryResolveOwnedEngineFile(roots, markerRel, out string markerPath) && File.Exists(markerPath))
            {
                if (string.Equals(norm, NormalizeRelative(catalog.InstallRelativePath ?? ""), StringComparison.OrdinalIgnoreCase)
                    || string.Equals(norm, markerRel, StringComparison.OrdinalIgnoreCase))
                    return FlixPathOwnershipKind.Ambiguous;
            }
        }

        if (norm.Contains(".flix-owned", StringComparison.OrdinalIgnoreCase))
            return FlixPathOwnershipKind.Ambiguous;

        string? installRel = catalog?.InstallRelativePath;
        if (installRel != null
            && norm.Equals(NormalizeRelative(installRel), StringComparison.OrdinalIgnoreCase)
            && TryResolveOwnedEngineFile(roots, norm, out string leftover)
            && File.Exists(leftover))
            return FlixPathOwnershipKind.Ambiguous;

        return FlixPathOwnershipKind.ExternalForeign;
    }

    internal static bool IsToolsForeignPreserved(string relative, FlixInstallRoots roots)
    {
        FlixPathOwnershipKind kind = ClassifyRelativePath(relative, roots);
        return kind is FlixPathOwnershipKind.ExternalForeign or FlixPathOwnershipKind.Modified
            or FlixPathOwnershipKind.Ambiguous or FlixPathOwnershipKind.Unknown;
    }

    internal static bool IsPayloadDistributionOwned(string relative, FlixInstallRoots roots)
    {
        FlixPathOwnershipKind kind = ClassifyRelativePath(relative, roots);
        return kind == FlixPathOwnershipKind.PayloadOwned;
    }

    internal static bool IsDistributionManifestOwned(string relative) =>
        DistributionManifestPattern.IsMatch(NormalizeRelative(relative));

    internal static bool IsManagedInstallMetadata(string relative)
    {
        string norm = NormalizeRelative(relative);
        return norm.Equals(FlixInstallLayout.PayloadManifestFileName, StringComparison.OrdinalIgnoreCase)
            || norm.Equals(FlixInstallLayout.ProductMarkerFileName, StringComparison.OrdinalIgnoreCase)
            || norm.Equals(FlixInstallLayout.AcquiredEnginesManifestFileName, StringComparison.OrdinalIgnoreCase)
            || norm.Equals(FlixInstallLayout.AcquiredEnginesPendingFileName, StringComparison.OrdinalIgnoreCase)
            || norm.StartsWith(FlixInstallLayout.OwnershipDirectoryName + "/", StringComparison.OrdinalIgnoreCase)
            || norm.StartsWith(FlixInstallLayout.AcquiredEnginesDirectoryName + "/", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsEngineAuthoritativelyOwned(string engineId, FlixInstallRoots roots) =>
        TryResolveVerifiedExecutable(engineId, roots, out _);

    internal static bool TryResolveVerifiedExecutable(string engineId, FlixInstallRoots roots, out string path)
    {
        path = "";
        FlixAcquiredEngineEntry? engine = TryFindCommittedEngine(roots, engineId);
        if (engine == null) return false;
        EngineCatalogEntry? catalog = TryCatalogEntry(engineId);
        string? relative = catalog?.InstallRelativePath
            ?? engine.Files.FirstOrDefault(f => f.RelativePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))?.RelativePath;
        if (string.IsNullOrEmpty(relative)) return false;
        if (!EngineMatchesPersistedHashes(roots, engine, out _)) return false;
        if (!TryResolveOwnedEngineFile(roots, relative, out string full) || !File.Exists(full)) return false;
        path = full;
        return true;
    }

    internal static bool IsPathVerifiedOwned(string engineId, string fullPath, FlixInstallRoots roots)
    {
        if (!TryResolveVerifiedExecutable(engineId, roots, out string verified)) return false;
        return Path.GetFullPath(verified).Equals(Path.GetFullPath(fullPath), StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsUnderAcquiredEngines(string fullPath, FlixInstallRoots roots)
    {
        string root = Path.GetFullPath(FlixInstallLayout.AcquiredEnginesRoot(roots))
            .TrimEnd(Path.DirectorySeparatorChar);
        string full = Path.GetFullPath(fullPath);
        return full.Equals(root, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    internal static string ContainmentRootFor(FlixInstallRoots roots, string fullPath)
    {
        string full = Path.GetFullPath(fullPath);
        string acquired = Path.GetFullPath(FlixInstallLayout.AcquiredEnginesRoot(roots));
        string ownership = Path.GetFullPath(FlixInstallLayout.OwnershipDirectory(roots));
        string user = Path.GetFullPath(roots.UserDataRoot);
        if (IsInside(acquired, full)) return acquired;
        if (IsInside(ownership, full)) return ownership;
        if (IsInside(user, full)) return user;
        return Path.GetFullPath(roots.PayloadRoot);
    }

    internal static void PlanOwnedUserResidualFile(FlixInstallRoots roots, string path, ICollection<string> deleteFiles, ICollection<string> errors) =>
        PreflightOwnedUserFile(roots, path, deleteFiles, errors);

    internal static void PlanOwnedUserResiduals(FlixInstallRoots roots, ICollection<string> deleteFiles, ICollection<string> errors, bool includeLogs)
    {
        InstallerTransaction.PlanResidualCleanup(roots, deleteFiles, errors);
        PlanAcquiredDeletions(roots, deleteFiles, errors);
        string placement = Path.Combine(roots.UserDataRoot, "menu-window-placement.json");
        PreflightOwnedUserFile(roots, placement, deleteFiles, errors);
        string backup = Path.Combine(FlixInstallLayout.OwnershipDirectory(roots), FlixInstallLayout.RegistryBackupFileName);
        PreflightOwnedUserFile(roots, backup, deleteFiles, errors);
        string prefs = FlixInstallLayout.PreferencesPath(roots);
        PreflightOwnedUserFile(roots, prefs, deleteFiles, errors);
        if (includeLogs)
        {
            string logsDir = FlixInstallLayout.LogsDirectory(roots);
            if (Directory.Exists(logsDir) && !EnginePaths.IsReparsePoint(logsDir))
            {
                foreach (string name in new[] { "events.jsonl", "events.jsonl.previous" })
                    PreflightOwnedUserFile(roots, Path.Combine(logsDir, name), deleteFiles, errors);
            }
        }
        string guidePending = Path.Combine(FlixInstallLayout.OwnershipDirectory(roots), ExplorerMenuPlacementGuide.PendingFileName);
        PreflightOwnedUserFile(roots, guidePending, deleteFiles, errors);
        string staging = FlixInstallLayout.StagingDirectory(roots);
        if (Directory.Exists(staging) && !EnginePaths.IsReparsePoint(staging))
        {
            foreach (string file in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
                PreflightOwnedUserFile(roots, file, deleteFiles, errors);
        }
    }

    static void PreflightOwnedUserFile(FlixInstallRoots roots, string path, ICollection<string> deleteFiles, ICollection<string> errors)
    {
        if (!File.Exists(path) || EnginePaths.IsReparsePoint(path)) return;
        string userRoot = Path.GetFullPath(roots.UserDataRoot).TrimEnd(Path.DirectorySeparatorChar);
        string full = Path.GetFullPath(path);
        if (!full.StartsWith(userRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && !full.Equals(userRoot, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add("Percorso dati utente fuori root: " + path);
            return;
        }
        if (!ReparseFreeAncestors(userRoot, Path.GetDirectoryName(full)))
        {
            errors.Add("Reparse point su dati utente: " + path);
            return;
        }
        if (IsUnderAcquiredEngines(full, roots) || IsInside(Path.GetFullPath(FlixInstallLayout.OwnershipDirectory(roots)), full))
        {
            deleteFiles.Add(full);
            return;
        }
        if (string.Equals(Path.GetFileName(full), "menu-window-placement.json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(full), FlixInstallLayout.PreferencesFileName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(full), FlixInstallLayout.RegistryBackupFileName, StringComparison.OrdinalIgnoreCase))
            deleteFiles.Add(full);
    }

    static bool ReparseFreeAncestors(string root, string? directory)
    {
        if (string.IsNullOrEmpty(directory)) return true;
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        string current = Path.GetFullPath(directory);
        while (current.Length >= fullRoot.Length)
        {
            if (Directory.Exists(current) && EnginePaths.IsReparsePoint(current)) return false;
            if (string.Equals(current, fullRoot, StringComparison.OrdinalIgnoreCase)) break;
            current = Path.GetDirectoryName(current) ?? "";
        }
        return true;
    }

    internal static void PlanAcquiredDeletions(FlixInstallRoots roots, ICollection<string> deleteFiles, ICollection<string> errors)
    {
        FlixAcquiredEnginesManifest? inventory = TryLoadInventory(roots);
        if (inventory == null) return;
        foreach (FlixAcquiredEngineEntry engine in inventory.Engines)
        {
            foreach (FlixAcquiredFileEntry file in engine.Files)
            {
                if (!TryResolveOwnedEngineFile(roots, file.RelativePath, out string full))
                {
                    errors.Add("Percorso motore non valido: " + file.RelativePath);
                    continue;
                }
                if (!File.Exists(full))
                    continue;
                if (EnginePaths.IsReparsePoint(full))
                {
                    errors.Add("Reparse point sul motore: " + file.RelativePath);
                    continue;
                }
                string actual = Sha256HexFile(full);
                if (!actual.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add("Conflitto di ownership motore, file preservato: " + file.RelativePath);
                    continue;
                }
                deleteFiles.Add(full);
            }
        }
        string manifest = FlixInstallLayout.AcquiredEnginesManifestPath(roots);
        if (File.Exists(manifest) && !EnginePaths.IsReparsePoint(manifest))
            deleteFiles.Add(manifest);
        string pending = FlixInstallLayout.AcquiredEnginesPendingPath(roots);
        if (File.Exists(pending) && !EnginePaths.IsReparsePoint(pending))
            deleteFiles.Add(pending);
        string legacyManifest = FlixInstallLayout.LegacyAcquiredEnginesManifestPath(roots);
        if (File.Exists(legacyManifest) && !EnginePaths.IsReparsePoint(legacyManifest))
            deleteFiles.Add(legacyManifest);
        string legacyPending = FlixInstallLayout.LegacyAcquiredEnginesPendingPath(roots);
        if (File.Exists(legacyPending) && !EnginePaths.IsReparsePoint(legacyPending))
            deleteFiles.Add(legacyPending);
    }

    internal static bool AnyCommittedAcquiredFilesRemain(FlixInstallRoots roots)
    {
        FlixAcquiredEnginesManifest? inventory = TryLoadInventory(roots);
        if (inventory == null) return false;
        foreach (FlixAcquiredEngineEntry engine in inventory.Engines)
        {
            foreach (FlixAcquiredFileEntry file in engine.Files)
            {
                if (!TryResolveOwnedEngineFile(roots, file.RelativePath, out string full)) continue;
                if (!File.Exists(full)) continue;
                try
                {
                    string actual = Sha256HexFile(full);
                    if (actual.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch (IOException) { return true; }
            }
        }
        return false;
    }

    internal static void ReconcileObsoleteDistributionFiles(FlixInstallRoots roots, string sourcePayload)
    {
        string destManifest = FlixInstallLayout.PayloadManifestPath(roots);
        if (!File.Exists(destManifest)) return;
        FlixPayloadManifest? previous;
        try
        {
            previous = JsonSerializer.Deserialize<FlixPayloadManifest>(File.ReadAllText(destManifest), JsonRead())
                ?? throw new IOException("Manifesto precedente non valido.");
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return;
        }

        var sourceOwned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string sourceManifest = Path.Combine(sourcePayload, FlixInstallLayout.PayloadManifestFileName);
        if (File.Exists(sourceManifest))
        {
            try
            {
                FlixPayloadManifest? source = JsonSerializer.Deserialize<FlixPayloadManifest>(File.ReadAllText(sourceManifest), JsonRead());
                if (source?.Files != null)
                {
                    foreach (FlixPayloadFileEntry entry in source.Files.Where(f => f.Owned))
                        sourceOwned.Add(NormalizeRelative(entry.RelativePath));
                }
            }
            catch (JsonException) { }
        }

        foreach (FlixPayloadFileEntry entry in previous.Files.Where(f => f.Owned && !IsManagedInstallMetadata(f.RelativePath)))
        {
            string norm = NormalizeRelative(entry.RelativePath);
            if (sourceOwned.Contains(norm)) continue;
            if (!IsDistributionManifestOwned(norm) && !norm.StartsWith("MANIFEST-SHA256", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!TryPath(roots.PayloadRoot, norm, out string full)) continue;
            if (!File.Exists(full) || EnginePaths.IsReparsePoint(full)) continue;
            if (string.IsNullOrWhiteSpace(entry.Sha256)) continue;
            string actual = Sha256HexFile(full);
            if (!actual.Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase)) continue;
            try { SetupManagerCore.DeleteVerifiedFilePublic(full, roots.PayloadRoot); }
            catch (IOException) { }
        }
    }

    internal static void MigrateLegacyAcquiredEngines(FlixInstallRoots roots)
    {
        RelocateLegacyOwnershipMetadata(roots);
        FlixAcquiredEnginesManifest inventory = TryLoadInventory(roots) ?? new FlixAcquiredEnginesManifest();
        bool changed = false;
        EngineCatalogDocument catalog;
        try { catalog = EngineCatalogContract.Load(); }
        catch (IOException) { return; }

        foreach (EngineCatalogEntry entry in catalog.Engines)
        {
            if (string.IsNullOrEmpty(entry.InstallRelativePath)) continue;
            if (inventory.Engines.Any(e => e.EngineId.Equals(entry.Id, StringComparison.OrdinalIgnoreCase)))
            {
                if (RelocateLegacyEngineFiles(roots, entry, inventory.Engines.First(e => e.EngineId.Equals(entry.Id, StringComparison.OrdinalIgnoreCase))))
                    changed = true;
                continue;
            }
            if (string.IsNullOrEmpty(entry.OwnershipMarkerRelativePath)) continue;
            string markerRel = NormalizeRelative(entry.OwnershipMarkerRelativePath);
            string installRel = NormalizeRelative(entry.InstallRelativePath);
            if (!TryFindLegacyOrCurrent(roots, markerRel, out string markerPath) || !File.Exists(markerPath)) continue;
            if (!TryFindLegacyOrCurrent(roots, installRel, out string exePath) || !File.Exists(exePath)) continue;

            if (!TryRelocateFileToAcquiredRoot(roots, installRel, exePath, out string destExe, out string? moveError))
            {
                if (moveError != null) continue;
            }
            else exePath = destExe;
            if (!TryRelocateFileToAcquiredRoot(roots, markerRel, markerPath, out string destMarker, out _))
                destMarker = markerPath;

            var files = new List<FlixAcquiredFileEntry>
            {
                new() { RelativePath = installRel, Sha256 = Sha256HexFile(exePath) }
            };
            if (File.Exists(destMarker))
                files.Add(new FlixAcquiredFileEntry { RelativePath = markerRel, Sha256 = Sha256HexFile(destMarker) });

            inventory.Engines.Add(new FlixAcquiredEngineEntry
            {
                EngineId = entry.Id,
                Version = entry.Version,
                Publisher = entry.Publisher,
                License = entry.License,
                AcquiredUtc = DateTimeOffset.UtcNow.ToString("O"),
                CatalogSchemaVersion = catalog.SchemaVersion,
                TransactionState = "committed-legacy-migrated",
                Origin = "legacy-marker-migration",
                Files = files
            });
            changed = true;
        }

        if (changed)
            SaveInventory(roots, inventory);
    }

    internal static void RecordTransaction(FlixInstallRoots roots, FlixEngineTransactionRecord record)
    {
        string path = FlixInstallLayout.AcquiredEnginesPendingPath(roots);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(record, JsonWrite()));
        string legacy = FlixInstallLayout.LegacyAcquiredEnginesPendingPath(roots);
        try
        {
            if (File.Exists(legacy) && !EnginePaths.IsReparsePoint(legacy)
                && !Path.GetFullPath(legacy).Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                File.Delete(legacy);
        }
        catch (IOException) { }
    }

    internal static void ClearTransaction(FlixInstallRoots roots)
    {
        foreach (string path in new[]
        {
            FlixInstallLayout.AcquiredEnginesPendingPath(roots),
            FlixInstallLayout.LegacyAcquiredEnginesPendingPath(roots)
        })
        {
            try
            {
                if (File.Exists(path) && !EnginePaths.IsReparsePoint(path))
                    File.Delete(path);
            }
            catch (IOException) { }
        }
    }

    internal static FlixEngineTransactionRecord? TryReadTransaction(FlixInstallRoots roots) =>
        TryReadTransaction(roots, out _);

    internal static FlixEngineTransactionRecord? TryReadTransaction(FlixInstallRoots roots, out bool corrupt)
    {
        corrupt = false;
        foreach (string path in new[]
        {
            FlixInstallLayout.AcquiredEnginesPendingPath(roots),
            FlixInstallLayout.LegacyAcquiredEnginesPendingPath(roots)
        })
        {
            if (!File.Exists(path)) continue;
            try
            {
                return JsonSerializer.Deserialize<FlixEngineTransactionRecord>(File.ReadAllText(path), JsonRead());
            }
            catch (JsonException)
            {
                corrupt = true;
                return null;
            }
        }
        return null;
    }

    internal static bool TryCommitVerifiedAcquisition(
        FlixInstallRoots roots,
        FlixEngineTransactionRecord txn,
        EngineCatalogEntry catalogEntry,
        bool simulated,
        out string diagnostic)
    {
        if (!TryVerifyActivatedTransaction(roots, txn, catalogEntry, out diagnostic, out List<FlixAcquiredFileEntry> expected))
            return false;

        FlixAcquiredEnginesManifest inventory = TryLoadInventory(roots) ?? new FlixAcquiredEnginesManifest();
        inventory.Engines.RemoveAll(e => e.EngineId.Equals(txn.EngineId, StringComparison.OrdinalIgnoreCase));
        inventory.Engines.Add(new FlixAcquiredEngineEntry
        {
            EngineId = txn.EngineId,
            Version = catalogEntry.Version,
            Publisher = catalogEntry.Publisher,
            License = catalogEntry.License,
            AcquiredUtc = DateTimeOffset.UtcNow.ToString("O"),
            ArchiveSha256 = FirstNonEmpty(txn.ArchiveSha256, catalogEntry.ExpectedHashes.GetValueOrDefault("archiveSha256")),
            CatalogSchemaVersion = catalogEntryEqualsSchema(catalogEntry),
            TransactionState = simulated ? "committed-simulated" : "committed",
            Origin = simulated ? "flix-acquisition-simulated" : FirstNonEmpty(txn.Origin, "flix-acquisition")!,
            Files = expected
        });
        SaveInventory(roots, inventory);
        ClearTransaction(roots);
        diagnostic = "committed";
        return true;
    }

    internal static void CommitAcquisition(
        FlixInstallRoots roots,
        string engineId,
        EngineCatalogEntry catalogEntry,
        string? archiveSha256,
        string? binarySha256,
        bool simulated)
    {
        FlixEngineTransactionRecord? existing = TryReadTransaction(roots);
        var files = existing?.VerifiedFiles is { Count: > 0 }
            ? existing.VerifiedFiles
            : BuildFallbackVerifiedFiles(catalogEntry, binarySha256);
        var txn = new FlixEngineTransactionRecord
        {
            EngineId = engineId,
            Phase = EngineTransactionPhase.Activated.ToString(),
            ArchiveSha256 = archiveSha256 ?? existing?.ArchiveSha256,
            BinarySha256 = binarySha256 ?? existing?.BinarySha256,
            Version = catalogEntry.Version,
            Publisher = catalogEntry.Publisher,
            License = catalogEntry.License,
            CatalogSchemaVersion = catalogEntryEqualsSchema(catalogEntry),
            Origin = simulated ? "flix-acquisition-simulated" : "flix-acquisition",
            TargetRelativePath = catalogEntry.InstallRelativePath,
            VerifiedFiles = files,
            StagingPath = existing?.StagingPath,
            PackagePath = existing?.PackagePath,
            UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
        };
        if (!TryCommitVerifiedAcquisition(roots, txn, catalogEntry, simulated, out string diagnostic))
            throw new IOException("Commit acquisizione rifiutato: " + diagnostic);
    }

    internal static EngineRecoveryResult RecoverPendingAcquisitions(FlixInstallRoots roots)
    {
        RelocateLegacyOwnershipMetadata(roots);
        FlixEngineTransactionRecord? txn = TryReadTransaction(roots, out bool corrupt);
        if (corrupt)
        {
            Evidence.Log("engine.recovery.corrupt", new { pending = FlixInstallLayout.AcquiredEnginesPendingPath(roots) });
            return new EngineRecoveryResult(true, false, false, true, "Transazione corrotta: evidenze preservate, nessun commit.");
        }
        if (txn == null)
            return new EngineRecoveryResult(false, false, false, false, "Nessuna transazione pending.");

        if (string.IsNullOrWhiteSpace(txn.EngineId) || !Enum.TryParse(txn.Phase, true, out EngineTransactionPhase phase))
        {
            PreserveFailure(roots, txn, "Transazione incoerente: identità o fase assente.");
            return new EngineRecoveryResult(true, false, false, true, "Transazione incoerente: evidenze preservate, nessun commit.");
        }

        EngineCatalogEntry? entry = TryCatalogEntry(txn.EngineId);
        if (phase is EngineTransactionPhase.Pending or EngineTransactionPhase.Staged
            or EngineTransactionPhase.Verified)
        {
            if (entry == null)
            {
                SafeCleanupStaging(roots, txn.StagingPath);
                ClearTransaction(roots);
                return new EngineRecoveryResult(true, false, false, false,
                    "Interruzione pre-attivazione con catalogo assente: staging rimosso.");
            }
        }
        else if (entry == null)
        {
            PreserveFailure(roots, txn, "Motore assente dal catalogo: " + txn.EngineId);
            return new EngineRecoveryResult(true, false, false, true, "Catalogo: motore sconosciuto, nessun commit.");
        }

        if (phase is EngineTransactionPhase.Pending or EngineTransactionPhase.Staged
            or EngineTransactionPhase.Verified)
        {
            if (phase == EngineTransactionPhase.Verified
                && HasPersistedExpectedFiles(txn)
                && FilesAlreadyActivated(roots, txn, entry, out _))
            {
                return CompleteActivatedRecovery(roots, txn, entry);
            }

            SafeCleanupStaging(roots, txn.StagingPath);
            ClearTransaction(roots);
            return new EngineRecoveryResult(true, false, false, false,
                "Interruzione pre-attivazione: staging rimosso, transazione chiusa.");
        }

        if (phase is EngineTransactionPhase.Activated or EngineTransactionPhase.Committed
            or EngineTransactionPhase.CleanupPending)
        {
            return CompleteActivatedRecovery(roots, txn, entry);
        }

        SafeCleanupStaging(roots, txn.StagingPath);
        ClearTransaction(roots);
        return new EngineRecoveryResult(true, false, false, false, "Fase chiusa: pending rimosso.");
    }

    internal static ContextMenuSyncResolution ResolveContextMenuActivation(
        FlixInstallRoots roots,
        IRegistryStore? registry,
        string executable,
        bool explicitUserRequest)
    {
        bool prefs = ReadPreferencesContextMenus(roots);
        var marker = SetupManagerCore.ReadMarkerPublic(roots);
        bool markerEnabled = marker?.ContextMenusEnabled ?? false;
        bool markerPresent = marker != null;
        bool registryActive = registry != null && ContextMenuNext.HasRegisteredMenus(registry, executable);

        if (explicitUserRequest)
        {
            return new ContextMenuSyncResolution(
                RegisterMenus: true,
                MarkerEnabled: true,
                RequiresExplicitEnable: false,
                Reason: "richiesta-esplicita");
        }

        if (markerPresent && !markerEnabled)
        {
            return new ContextMenuSyncResolution(
                RegisterMenus: false,
                MarkerEnabled: false,
                RequiresExplicitEnable: true,
                Reason: "marker-disattivato");
        }

        if (markerPresent && !markerEnabled && prefs && !registryActive)
        {
            return new ContextMenuSyncResolution(
                RegisterMenus: false,
                MarkerEnabled: false,
                RequiresExplicitEnable: true,
                Reason: "legacy-prefs-marker-incoerente");
        }

        if (!prefs)
        {
            return new ContextMenuSyncResolution(
                RegisterMenus: false,
                MarkerEnabled: false,
                RequiresExplicitEnable: false,
                Reason: "preferenze-disattivate");
        }

        if (markerPresent)
        {
            return new ContextMenuSyncResolution(
                RegisterMenus: markerEnabled,
                MarkerEnabled: markerEnabled,
                RequiresExplicitEnable: !markerEnabled,
                Reason: markerEnabled ? "marker-attivo" : "marker-disattivo");
        }

        return new ContextMenuSyncResolution(
            RegisterMenus: prefs,
            MarkerEnabled: prefs,
            RequiresExplicitEnable: false,
            Reason: "preferenze");
    }

    internal static bool ReadPreferencesContextMenus(FlixInstallRoots roots)
    {
        string path = FlixInstallLayout.PreferencesPath(roots);
        if (!File.Exists(path)) return true;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("contextMenus", out JsonElement prop) && prop.ValueKind == JsonValueKind.False)
                return false;
        }
        catch (JsonException) { }
        return true;
    }

    internal static void SynchronizeMenuMarker(FlixInstallRoots roots, bool enabled) =>
        SetupManagerCore.WriteMarkerPublic(roots, enabled);

    static EngineRecoveryResult CompleteActivatedRecovery(
        FlixInstallRoots roots,
        FlixEngineTransactionRecord txn,
        EngineCatalogEntry entry)
    {
        bool simulated = string.Equals(txn.Origin, "flix-acquisition-simulated", StringComparison.OrdinalIgnoreCase);
        if (!TryCommitVerifiedAcquisition(roots, txn, entry, simulated, out string diagnostic))
        {
            PreserveFailure(roots, txn, diagnostic);
            SafeCleanupStaging(roots, txn.StagingPath);
            Evidence.Log("engine.recovery.rejected", new { engineId = txn.EngineId, diagnostic });
            return new EngineRecoveryResult(true, false, false, true, diagnostic);
        }

        SafeCleanupStaging(roots, txn.StagingPath);
        return new EngineRecoveryResult(true, true, true, false, "Recovery committed dopo riverifica.");
    }

    static bool TryVerifyActivatedTransaction(
        FlixInstallRoots roots,
        FlixEngineTransactionRecord txn,
        EngineCatalogEntry catalogEntry,
        out string diagnostic,
        out List<FlixAcquiredFileEntry> expected)
    {
        expected = [];
        diagnostic = "";

        if (string.IsNullOrWhiteSpace(txn.EngineId)
            || !txn.EngineId.Equals(catalogEntry.Id, StringComparison.OrdinalIgnoreCase))
        {
            diagnostic = "Identità motore non coincidente con il catalogo.";
            return false;
        }

        int catalogSchema = catalogEntryEqualsSchema(catalogEntry);
        if (txn.CatalogSchemaVersion != 0 && txn.CatalogSchemaVersion != catalogSchema)
        {
            diagnostic = "Versione schema catalogo non coincidente.";
            return false;
        }

        if (!string.IsNullOrEmpty(txn.Version)
            && !txn.Version.Equals(catalogEntry.Version, StringComparison.OrdinalIgnoreCase))
        {
            diagnostic = "Versione motore non coincidente con il catalogo.";
            return false;
        }

        if (!string.IsNullOrEmpty(txn.Origin) && !TrustedOrigins.Contains(txn.Origin))
        {
            diagnostic = "Provenienza non attendibile: " + txn.Origin;
            return false;
        }

        string? catalogArchive = catalogEntry.ExpectedHashes.GetValueOrDefault("archiveSha256");
        if (!string.IsNullOrEmpty(catalogArchive) && !string.IsNullOrEmpty(txn.ArchiveSha256)
            && !catalogArchive.Equals(txn.ArchiveSha256, StringComparison.OrdinalIgnoreCase))
        {
            diagnostic = "Hash archivio transazione non allineato al catalogo.";
            return false;
        }

        expected = ResolveExpectedFiles(txn, catalogEntry, out string? expectedError);
        if (expectedError != null)
        {
            diagnostic = expectedError;
            expected = [];
            return false;
        }

        string? catalogBinary = catalogEntry.ExpectedHashes.GetValueOrDefault("binarySha256");
        bool pinBinaryToCatalog = string.Equals(txn.Origin, "flix-acquisition", StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrEmpty(txn.ArchiveSha256)
                && !string.Equals(txn.Origin, "flix-acquisition-simulated", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(txn.Origin, "legacy-marker-migration", StringComparison.OrdinalIgnoreCase));
        if (pinBinaryToCatalog
            && !string.IsNullOrEmpty(catalogBinary)
            && !string.IsNullOrEmpty(catalogEntry.InstallRelativePath))
        {
            FlixAcquiredFileEntry? exe = expected.FirstOrDefault(f =>
                NormalizeRelative(f.RelativePath).Equals(NormalizeRelative(catalogEntry.InstallRelativePath), StringComparison.OrdinalIgnoreCase));
            if (exe == null || !catalogBinary.Equals(exe.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                diagnostic = "Hash binario atteso assente o non allineato al catalogo.";
                return false;
            }
        }

        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (FlixAcquiredFileEntry file in expected)
            allowed.Add(NormalizeRelative(file.RelativePath));
        FlixAcquiredEnginesManifest? inventory = TryLoadInventory(roots);
        if (inventory != null)
        {
            foreach (FlixAcquiredEngineEntry other in inventory.Engines)
            {
                if (other.EngineId.Equals(txn.EngineId, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (FlixAcquiredFileEntry file in other.Files)
                    allowed.Add(NormalizeRelative(file.RelativePath));
            }
        }

        foreach (FlixAcquiredFileEntry file in expected)
        {
            if (!IsValidSha256(file.Sha256))
            {
                diagnostic = "Hash atteso non valido: " + file.RelativePath;
                return false;
            }
            if (!TryPath(FlixInstallLayout.AcquiredEnginesRoot(roots), file.RelativePath, out string full))
            {
                diagnostic = "Percorso motore fuori contenimento: " + file.RelativePath;
                return false;
            }
            if (!File.Exists(full))
            {
                diagnostic = "File atteso mancante: " + file.RelativePath;
                return false;
            }
            if (EnginePaths.IsReparsePoint(full) || HasReparseAncestor(FlixInstallLayout.AcquiredEnginesRoot(roots), full))
            {
                diagnostic = "Reparse point sul motore: " + file.RelativePath;
                return false;
            }
            string actual = Sha256HexFile(full);
            if (!actual.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                diagnostic = "Hash file non coincidente con il valore persistito: " + file.RelativePath;
                return false;
            }
        }

        if (HasUnexpectedEngineFiles(roots, allowed, out string unexpected))
        {
            diagnostic = "File inatteso nell'albero motori acquisiti: " + unexpected;
            return false;
        }

        diagnostic = "verified";
        return true;
    }

    static List<FlixAcquiredFileEntry> ResolveExpectedFiles(
        FlixEngineTransactionRecord txn,
        EngineCatalogEntry catalogEntry,
        out string? error)
    {
        error = null;
        if (txn.VerifiedFiles is { Count: > 0 })
        {
            var list = new List<FlixAcquiredFileEntry>();
            foreach (FlixAcquiredFileEntry file in txn.VerifiedFiles)
            {
                if (string.IsNullOrWhiteSpace(file.RelativePath) || !IsValidSha256(file.Sha256))
                {
                    error = "Inventario atteso incompleto o hash atteso assente.";
                    return [];
                }
                list.Add(new FlixAcquiredFileEntry
                {
                    RelativePath = NormalizeRelative(file.RelativePath),
                    Sha256 = file.Sha256.ToLowerInvariant()
                });
            }
            return list;
        }

        if (string.IsNullOrEmpty(txn.BinarySha256) || !IsValidSha256(txn.BinarySha256))
        {
            error = "Hash atteso assente.";
            return [];
        }

        string relative = catalogEntry.InstallRelativePath ?? txn.TargetRelativePath ?? "";
        if (string.IsNullOrWhiteSpace(relative))
        {
            error = "Percorso motore atteso assente.";
            return [];
        }

        return
        [
            new FlixAcquiredFileEntry
            {
                RelativePath = NormalizeRelative(relative),
                Sha256 = txn.BinarySha256.ToLowerInvariant()
            }
        ];
    }

    static List<FlixAcquiredFileEntry> BuildFallbackVerifiedFiles(EngineCatalogEntry catalogEntry, string? binarySha256)
    {
        var files = new List<FlixAcquiredFileEntry>();
        if (!string.IsNullOrEmpty(catalogEntry.InstallRelativePath) && IsValidSha256(binarySha256))
        {
            files.Add(new FlixAcquiredFileEntry
            {
                RelativePath = NormalizeRelative(catalogEntry.InstallRelativePath),
                Sha256 = binarySha256!.ToLowerInvariant()
            });
        }
        return files;
    }

    static bool HasPersistedExpectedFiles(FlixEngineTransactionRecord txn) =>
        (txn.VerifiedFiles is { Count: > 0 } && txn.VerifiedFiles.All(f => IsValidSha256(f.Sha256)))
        || IsValidSha256(txn.BinarySha256);

    static bool FilesAlreadyActivated(
        FlixInstallRoots roots,
        FlixEngineTransactionRecord txn,
        EngineCatalogEntry entry,
        out string diagnostic)
    {
        return TryVerifyActivatedTransaction(roots, txn, entry, out diagnostic, out _);
    }

    static void PreserveFailure(FlixInstallRoots roots, FlixEngineTransactionRecord txn, string reason)
    {
        var failed = new FlixEngineTransactionRecord
        {
            EngineId = txn.EngineId,
            Phase = txn.Phase,
            StagingPath = txn.StagingPath,
            PackagePath = txn.PackagePath,
            TargetRelativePath = txn.TargetRelativePath,
            ArchiveSha256 = txn.ArchiveSha256,
            BinarySha256 = txn.BinarySha256,
            Version = txn.Version,
            Publisher = txn.Publisher,
            License = txn.License,
            CatalogSchemaVersion = txn.CatalogSchemaVersion,
            Origin = txn.Origin,
            VerifiedFiles = txn.VerifiedFiles,
            FailureReason = reason,
            IntegrityFailed = true,
            UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
        };
        RecordTransaction(roots, failed);
    }

    static void SafeCleanupStaging(FlixInstallRoots roots, string? stagingPath)
    {
        if (string.IsNullOrWhiteSpace(stagingPath) || !Directory.Exists(stagingPath)) return;
        string stagingRoot = Path.GetFullPath(FlixInstallLayout.StagingDirectory(roots))
            .TrimEnd(Path.DirectorySeparatorChar);
        string full = Path.GetFullPath(stagingPath);
        if (!(full.Equals(stagingRoot, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(stagingRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            return;
        if (EnginePaths.IsReparsePoint(full) || HasReparseAncestor(stagingRoot, full)) return;
        try { Directory.Delete(full, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static bool HasUnexpectedEngineFiles(FlixInstallRoots roots, HashSet<string> allowedRelative, out string unexpected)
    {
        unexpected = "";
        string root = FlixInstallLayout.AcquiredEnginesRoot(roots);
        if (!Directory.Exists(root)) return false;
        foreach (string file in EnumerateFilesNoFollow(root))
        {
            string rel = NormalizeRelative(Path.GetRelativePath(root, file));
            if (allowedRelative.Contains(rel)) continue;
            unexpected = rel;
            return true;
        }
        return false;
    }

    static IEnumerable<string> EnumerateFilesNoFollow(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            if (EnginePaths.IsReparsePoint(dir)) continue;
            IEnumerable<string> entries;
            try { entries = Directory.EnumerateFileSystemEntries(dir); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            foreach (string entry in entries)
            {
                if (EnginePaths.IsReparsePoint(entry)) continue;
                FileAttributes attrs;
                try { attrs = File.GetAttributes(entry); }
                catch (IOException) { continue; }
                if ((attrs & FileAttributes.Directory) != 0) stack.Push(entry);
                else yield return entry;
            }
        }
    }

    static FlixAcquiredEngineEntry? TryFindCommittedEngine(FlixInstallRoots roots, string engineId)
    {
        FlixAcquiredEnginesManifest? inventory = TryLoadInventory(roots);
        return inventory?.Engines.FirstOrDefault(e =>
            e.EngineId.Equals(engineId, StringComparison.OrdinalIgnoreCase)
            && e.TransactionState.StartsWith("committed", StringComparison.OrdinalIgnoreCase));
    }

    static bool EngineMatchesPersistedHashes(FlixInstallRoots roots, FlixAcquiredEngineEntry engine, out string diagnostic)
    {
        diagnostic = "";
        if (engine.Files.Count == 0)
        {
            diagnostic = "Inventario motore senza file.";
            return false;
        }
        foreach (FlixAcquiredFileEntry file in engine.Files)
        {
            if (!IsValidSha256(file.Sha256))
            {
                diagnostic = "Hash inventario non valido.";
                return false;
            }
            if (!TryResolveOwnedEngineFile(roots, file.RelativePath, out string full) || !File.Exists(full))
            {
                diagnostic = "File inventario assente.";
                return false;
            }
            if (EnginePaths.IsReparsePoint(full))
            {
                diagnostic = "Reparse point.";
                return false;
            }
            if (!Sha256HexFile(full).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                diagnostic = "Hash inventario non coincidente.";
                return false;
            }
        }
        return true;
    }

    static void RelocateLegacyOwnershipMetadata(FlixInstallRoots roots)
    {
        MoveLegacyFile(
            FlixInstallLayout.LegacyAcquiredEnginesManifestPath(roots),
            FlixInstallLayout.AcquiredEnginesManifestPath(roots));
        MoveLegacyFile(
            FlixInstallLayout.LegacyAcquiredEnginesPendingPath(roots),
            FlixInstallLayout.AcquiredEnginesPendingPath(roots));
    }

    static void MoveLegacyFile(string source, string dest)
    {
        if (!File.Exists(source) || Path.GetFullPath(source).Equals(Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        if (!File.Exists(dest))
        {
            try { File.Move(source, dest); }
            catch (IOException) { }
            return;
        }
        try
        {
            if (!EnginePaths.IsReparsePoint(source)) File.Delete(source);
        }
        catch (IOException) { }
    }

    static bool RelocateLegacyEngineFiles(FlixInstallRoots roots, EngineCatalogEntry entry, FlixAcquiredEngineEntry engine)
    {
        bool moved = false;
        foreach (FlixAcquiredFileEntry file in engine.Files)
        {
            if (!TryFindLegacyOrCurrent(roots, file.RelativePath, out string current) || !File.Exists(current))
                continue;
            if (IsUnderAcquiredEngines(current, roots)) continue;
            if (TryRelocateFileToAcquiredRoot(roots, file.RelativePath, current, out _, out _))
                moved = true;
        }
        if (!string.IsNullOrEmpty(entry.InstallRelativePath))
        {
            if (TryFindLegacyOrCurrent(roots, entry.InstallRelativePath, out string exe) && File.Exists(exe)
                && !IsUnderAcquiredEngines(exe, roots)
                && TryRelocateFileToAcquiredRoot(roots, entry.InstallRelativePath, exe, out _, out _))
                moved = true;
        }
        return moved;
    }

    static bool TryFindLegacyOrCurrent(FlixInstallRoots roots, string relative, out string full)
    {
        if (TryPath(FlixInstallLayout.AcquiredEnginesRoot(roots), relative, out full) && File.Exists(full))
            return true;
        return TryPath(roots.PayloadRoot, relative, out full) && File.Exists(full);
    }

    static bool TryRelocateFileToAcquiredRoot(
        FlixInstallRoots roots,
        string relative,
        string source,
        out string dest,
        out string? error)
    {
        error = null;
        dest = source;
        if (!TryPath(FlixInstallLayout.AcquiredEnginesRoot(roots), relative, out dest))
        {
            error = "Percorso acquisizione non contenuto.";
            return false;
        }
        if (Path.GetFullPath(source).Equals(Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            return true;
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        if (File.Exists(dest))
        {
            error = "Destinazione già presente.";
            return false;
        }
        try
        {
            File.Move(source, dest);
            return true;
        }
        catch (IOException ex)
        {
            error = ex.Message;
            dest = source;
            return false;
        }
    }

    static bool TryResolveOwnedEngineFile(FlixInstallRoots roots, string relative, out string full)
    {
        if (TryPath(FlixInstallLayout.AcquiredEnginesRoot(roots), relative, out full) && File.Exists(full))
            return true;
        return TryPath(roots.PayloadRoot, relative, out full) && File.Exists(full);
    }

    static FlixAcquiredEnginesManifest? TryLoadInventory(FlixInstallRoots roots)
    {
        foreach (string path in new[]
        {
            FlixInstallLayout.AcquiredEnginesManifestPath(roots),
            FlixInstallLayout.LegacyAcquiredEnginesManifestPath(roots)
        })
        {
            if (!File.Exists(path)) continue;
            try
            {
                FlixAcquiredEnginesManifest? manifest = JsonSerializer.Deserialize<FlixAcquiredEnginesManifest>(File.ReadAllText(path), JsonRead());
                if (manifest == null || !string.Equals(manifest.Product, "FLIX", StringComparison.Ordinal)
                    || !string.Equals(manifest.SchemaVersion, "2", StringComparison.Ordinal))
                    continue;
                return manifest;
            }
            catch (JsonException) { }
        }
        return null;
    }

    static void SaveInventory(FlixInstallRoots roots, FlixAcquiredEnginesManifest manifest)
    {
        string path = FlixInstallLayout.AcquiredEnginesManifestPath(roots);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(manifest, JsonWrite()));
        string legacy = FlixInstallLayout.LegacyAcquiredEnginesManifestPath(roots);
        try
        {
            if (File.Exists(legacy) && !EnginePaths.IsReparsePoint(legacy)
                && !Path.GetFullPath(legacy).Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                File.Delete(legacy);
        }
        catch (IOException) { }
    }

    static EngineCatalogEntry? CatalogForToolPath(string norm)
    {
        try
        {
            return EngineCatalogContract.Load().Engines.FirstOrDefault(e =>
                !string.IsNullOrEmpty(e.InstallRelativePath)
                && norm.Equals(NormalizeRelative(e.InstallRelativePath), StringComparison.OrdinalIgnoreCase));
        }
        catch (IOException) { return null; }
    }

    static EngineCatalogEntry? TryCatalogEntry(string engineId)
    {
        try
        {
            return EngineCatalogContract.Load().Engines
                .FirstOrDefault(e => e.Id.Equals(engineId, StringComparison.OrdinalIgnoreCase));
        }
        catch (IOException) { return null; }
    }

    static int catalogEntryEqualsSchema(EngineCatalogEntry _)
    {
        try { return EngineCatalogContract.Load().SchemaVersion; }
        catch (IOException) { return 1; }
    }

    static bool TryPath(string root, string relative, out string full)
    {
        full = "";
        if (string.IsNullOrWhiteSpace(relative)) return false;
        string norm = relative.Replace('/', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(norm)) return false;
        foreach (string segment in norm.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment is "." or "..") return false;
        }
        full = Path.GetFullPath(Path.Combine(Path.GetFullPath(root), norm));
        string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        return full.Equals(rootFull, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    static bool HasReparseAncestor(string root, string path)
    {
        string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        string current = Path.GetFullPath(path);
        while (IsInside(rootFull, current))
        {
            if (EnginePaths.IsReparsePoint(current)) return true;
            if (current.Equals(rootFull, StringComparison.OrdinalIgnoreCase)) break;
            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || parent.Equals(current, StringComparison.OrdinalIgnoreCase)) break;
            current = parent;
        }
        return false;
    }

    static bool IsInside(string root, string path)
    {
        string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string pathFull = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return pathFull.Equals(rootFull, StringComparison.OrdinalIgnoreCase)
            || pathFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsDistributionMetadata(string norm) =>
        IsManagedInstallMetadata(norm);

    static bool IsValidSha256(string? value) =>
        !string.IsNullOrWhiteSpace(value) && Sha256HexPattern.IsMatch(value);

    static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    static string NormalizeRelative(string relative) => relative.Replace('\\', '/').TrimStart('/');

    static JsonSerializerOptions JsonRead() => new() { PropertyNameCaseInsensitive = true };
    static JsonSerializerOptions JsonWrite() => new() { WriteIndented = true };
}

internal readonly record struct ContextMenuSyncResolution(
    bool RegisterMenus,
    bool MarkerEnabled,
    bool RequiresExplicitEnable,
    string Reason);
