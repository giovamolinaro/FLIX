using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Flix;

internal enum EngineAvailabilityKind
{
    CompatiblePresent,
    ExternalPresent,
    FlixOwned,
    Absent,
    Incompatible,
    AcquisitionDisabled,
    AcquisitionNotAuthorized,
    UnqualifiedSource
}

internal enum ConversionReadiness
{
    Immediate,
    NeedsAcquisition,
    Unsupported
}

internal readonly record struct EngineStatus(
    string EngineId,
    EngineAvailabilityKind Kind,
    string? ExecutablePath,
    bool OwnedByFlix,
    string Detail);

internal readonly record struct EngineAcquisitionOutcome(
    bool Success,
    string Message,
    bool Simulated,
    bool RollbackPerformed);

internal interface IEngineAcquisitionProgress
{
    void ReportPhase(string status, string? detail, int? percent);
    void SetCancelLocked(bool locked, string? reason);
}

internal static class ConversionPlanner
{
    internal static ConversionReadiness Classify(string path, string format, out string[] missingEngineIds)
    {
        missingEngineIds = [];
        var catalog = M7MenuCatalogIdentity.VisibilityEngines;
        var entry = ContextMenuCatalog.ForFile(path, catalog)
            .FirstOrDefault(e => e.TargetFormat.Equals(format, StringComparison.OrdinalIgnoreCase));
        if (entry == null) return ConversionReadiness.Unsupported;

        var detected = EngineRuntime.DetectedSnapshot;
        if (Policy.Outputs([path], detected.Pandoc, detected.Office, detected.Ffmpeg)
            .Contains(entry.TargetFormat, StringComparer.OrdinalIgnoreCase))
            return ConversionReadiness.Immediate;

        missingEngineIds = MissingEngines(path, entry.TargetFormat, detected);
        return missingEngineIds.Length > 0 ? ConversionReadiness.NeedsAcquisition : ConversionReadiness.Unsupported;
    }

    internal static string[] MissingEngines(string path, string format, ContextMenuCatalog.EngineSnapshot detected)
    {
        var missing = new List<string>();
        if (!detected.Pandoc && Policy.Outputs([path], true, detected.Office, detected.Ffmpeg).Contains(format, StringComparer.OrdinalIgnoreCase))
            missing.Add("pandoc");
        if (!detected.Office && Policy.Outputs([path], detected.Pandoc, true, detected.Ffmpeg).Contains(format, StringComparer.OrdinalIgnoreCase))
            missing.Add("libreoffice");
        if (!detected.Ffmpeg && Policy.Outputs([path], detected.Pandoc, detected.Office, true).Contains(format, StringComparer.OrdinalIgnoreCase))
            missing.Add("ffmpeg");
        return missing.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static bool IsCatalogFormat(string path, string format) =>
        ContextMenuCatalog.ForFile(path, M7MenuCatalogIdentity.VisibilityEngines)
            .Any(e => e.TargetFormat.Equals(format, StringComparison.OrdinalIgnoreCase));
}

internal static class EngineManager
{
    const long MaxDownloadBytes = 512L * 1024 * 1024;
    const long MaxExtractBytes = 768L * 1024 * 1024;
    static readonly TimeSpan AcquisitionCeiling = TimeSpan.FromMinutes(6);
    static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(3);
    static readonly SemaphoreSlim Gate = new(1, 1);

    internal static bool IsRealAcquisitionEnabled(string engineId)
    {
        EngineCatalogEntry? entry = TryCatalogEntry(engineId);
        return entry is { AcquisitionEnabled: true };
    }

    internal static EngineStatus Inspect(string engineId, FlixInstallRoots? roots = null)
    {
        FlixInstallRoots layout = roots ?? FlixInstallLayout.DetectOrDefault();
        EngineCatalogEntry? entry = TryCatalogEntry(engineId);
        if (entry == null)
            return new EngineStatus(engineId, EngineAvailabilityKind.Incompatible, null, false, "Motore sconosciuto nel catalogo.");

        if (FlixOwnership.TryResolveVerifiedExecutable(engineId, layout, out string verified))
            return new EngineStatus(engineId, EngineAvailabilityKind.FlixOwned, verified, true, "Motore posseduto da FLIX.");

        string? acquiredUnverified = ResolveUnderAcquired(engineId, layout);
        if (acquiredUnverified != null)
            return new EngineStatus(engineId, EngineAvailabilityKind.Incompatible, null, false,
                "Motore acquisito presente ma non verificato. Utilizzo impedito.");

        string? path = ResolveExecutable(engineId) ?? ResolveUnderPayloadTools(engineId, layout);
        if (path != null)
        {
            if (FlixOwnership.IsUnderAcquiredEngines(path, layout))
                return new EngineStatus(engineId, EngineAvailabilityKind.Incompatible, null, false,
                    "Motore acquisito non verificato. Utilizzo impedito.");
            if (IsUnderPayloadTools(path, layout))
                return new EngineStatus(engineId, EngineAvailabilityKind.ExternalPresent, path, false, "Motore esterno compatibile nella cartella tools.");
            return new EngineStatus(engineId, EngineAvailabilityKind.CompatiblePresent, path, false, "Motore esterno compatibile.");
        }

        if (engineId.Equals("libreoffice", StringComparison.OrdinalIgnoreCase))
            return new EngineStatus(engineId, EngineAvailabilityKind.Absent, null, false,
                "LibreOffice non rilevato. Acquisizione di sistema non gestita nel pacchetto FLIX.");

        if (!entry.AcquisitionEnabled)
        {
            if (string.IsNullOrEmpty(entry.DownloadUrl))
                return new EngineStatus(engineId, EngineAvailabilityKind.UnqualifiedSource, null, false,
                    "Fonte non qualificata o acquisizione disabilitata nel catalogo.");
            return new EngineStatus(engineId, EngineAvailabilityKind.AcquisitionDisabled, null, false,
                "Acquisizione non attiva per questo motore.");
        }

        return new EngineStatus(engineId, EngineAvailabilityKind.Absent, null, false, "Motore assente.");
    }

    internal static async Task<EngineAcquisitionOutcome> EnsureAvailableAsync(
        string engineId,
        bool userConsented,
        IEngineAcquisitionProgress progress,
        CancellationToken token,
        FlixInstallRoots? roots = null,
        bool simulateOnly = true,
        string? localPackagePath = null)
    {
        FlixInstallRoots layout = roots ?? FlixInstallLayout.DetectOrDefault();
        FlixOwnership.RecoverPendingAcquisitions(layout);
        ConversionDiagnostics.Log("engine.detect", new { engineId, payload = layout.PayloadRoot });
        var status = Inspect(engineId, layout);
        ConversionDiagnostics.Log("engine.detect.result", new { engineId, kind = status.Kind.ToString(), path = status.ExecutablePath, owned = status.OwnedByFlix });
        if (status.Kind == EngineAvailabilityKind.Absent)
            EngineDiagnostics.Log(engineId, EngineDiagnosticKind.AcquisitionRequired, status.Detail);
        if (status.Kind is EngineAvailabilityKind.CompatiblePresent or EngineAvailabilityKind.ExternalPresent
            or EngineAvailabilityKind.FlixOwned)
        {
            progress.ReportPhase(MenuProgressWindow.PrerequisiteStatus, status.Detail, 68);
            return new EngineAcquisitionOutcome(true, status.Detail, false, false);
        }

        if (engineId.Equals("libreoffice", StringComparison.OrdinalIgnoreCase))
            return new EngineAcquisitionOutcome(false,
                "Per questa conversione serve LibreOffice installato nel sistema. FLIX non sostituisce installazioni di sistema.", false, false);

        if (!userConsented)
        {
            EngineDiagnostics.Log(engineId, EngineDiagnosticKind.UserNotAuthorized);
            return new EngineAcquisitionOutcome(false, EngineDiagnostics.UserMessage(EngineDiagnosticKind.UserNotAuthorized), false, false);
        }

        EngineCatalogEntry? entry = TryCatalogEntry(engineId);
        if (entry == null)
            return new EngineAcquisitionOutcome(false, "Motore non presente nel catalogo.", false, false);

        if (!entry.AcquisitionEnabled && localPackagePath == null)
        {
            if (simulateOnly)
                return await SimulateAcquisitionAsync(engineId, entry, progress, token, layout).ConfigureAwait(false);
            return new EngineAcquisitionOutcome(false, "Acquisizione disabilitata (fonte non qualificata o mandato).", false, false);
        }

        using var ceiling = CancellationTokenSource.CreateLinkedTokenSource(token);
        ceiling.CancelAfter(AcquisitionCeiling);
        CancellationToken work = ceiling.Token;

        progress.ReportPhase(MenuProgressWindow.WaitingEngineStatus, "Motore: " + entry.DisplayName, 8);
        string? acquisitionId = ConversionDiagnostics.Current?.BeginAcquisition(engineId);
        ConversionDiagnostics.Log("engine.mutex.wait", new { engineId, acquisitionId });
        EngineMutexHold? hold = await SetupCoordination.TryWaitEngineAsync(work).ConfigureAwait(false);
        if (hold == null)
        {
            ConversionDiagnostics.Log("engine.mutex.busy", new { engineId, userCancel = token.IsCancellationRequested, acquisitionId });
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            if (!work.IsCancellationRequested)
            {
                EngineDiagnostics.Log(engineId, EngineDiagnosticKind.ComponentInUse);
                ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(EngineDiagnosticKind.ComponentInUse));
                return new EngineAcquisitionOutcome(false, EngineDiagnostics.UserMessage(EngineDiagnosticKind.ComponentInUse), simulateOnly, false);
            }
            throw new TimeoutException("Attesa del motore scaduta.");
        }

        using (hold)
        {
            ConversionDiagnostics.Log("engine.mutex.acquired", new { engineId, acquisitionId });
            await Gate.WaitAsync(work).ConfigureAwait(false);
            try
            {
                status = Inspect(engineId, layout);
                if (status.Kind is EngineAvailabilityKind.CompatiblePresent or EngineAvailabilityKind.ExternalPresent
                    or EngineAvailabilityKind.FlixOwned)
                {
                    progress.ReportPhase(MenuProgressWindow.PreparingConversionStatus, status.Detail, 68);
                    ConversionDiagnostics.Current?.EndAcquisition(engineId, true, null);
                    return new EngineAcquisitionOutcome(true, status.Detail, false, false);
                }

                progress.ReportPhase(MenuProgressWindow.PrerequisiteStatus, "Verifica prerequisiti per " + entry.DisplayName + ".", 12);
                string staging = Path.Combine(FlixInstallLayout.StagingDirectory(layout), "engine-" + engineId + "-" + Guid.NewGuid().ToString("N"));
                bool preserveStaging = false;
                Directory.CreateDirectory(staging);
                FlixOwnership.RecordTransaction(layout, new FlixEngineTransactionRecord
                {
                    EngineId = engineId,
                    Phase = EngineTransactionPhase.Pending.ToString(),
                    StagingPath = staging,
                    UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
                });
                try
                {
                    string packagePath;
                    if (!string.IsNullOrEmpty(localPackagePath))
                    {
                        packagePath = Path.GetFullPath(localPackagePath);
                        progress.ReportPhase(MenuProgressWindow.IntegrityStatus, "Pacchetto locale: " + entry.DisplayName, 52);
                    }
                    else if (simulateOnly)
                    {
                        return await SimulateAcquisitionAsync(engineId, entry, progress, work, layout).ConfigureAwait(false);
                    }
                    else
                    {
                        progress.SetCancelLocked(false, null);
                        progress.ReportPhase(MenuProgressWindow.DownloadStatus, "Motore: " + entry.DisplayName, 15);
                        ConversionDiagnostics.Log("engine.download.start", new { engineId, host = SafeHost(entry.DownloadUrl) });
                        packagePath = await DownloadQualifiedAsync(entry, staging, progress, work).ConfigureAwait(false);
                        ConversionDiagnostics.Log("engine.download.end", new { engineId, bytes = new FileInfo(packagePath).Length });
                    }

                    FlixOwnership.RecordTransaction(layout, new FlixEngineTransactionRecord
                    {
                        EngineId = engineId,
                        Phase = EngineTransactionPhase.Staged.ToString(),
                        StagingPath = staging,
                        PackagePath = packagePath,
                        TargetRelativePath = entry.InstallRelativePath,
                        UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
                    });

                    work.ThrowIfCancellationRequested();
                    progress.ReportPhase(MenuProgressWindow.IntegrityStatus, "Motore: " + entry.DisplayName, 52);
                    if (!VerifyPackage(packagePath, entry, out string integrityError))
                    {
                        ConversionDiagnostics.Log("engine.hash.result", new { engineId, ok = false, error = integrityError });
                        EngineDiagnostics.Log(engineId, EngineDiagnosticKind.HashInvalid, integrityError);
                        ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(EngineDiagnosticKind.HashInvalid));
                        return new EngineAcquisitionOutcome(false, integrityError, simulateOnly, true);
                    }
                    ConversionDiagnostics.Log("engine.hash.result", new { engineId, ok = true });
                    string? archiveHash = entry.ExpectedHashes.GetValueOrDefault("archiveSha256");
                    var prepared = PrepareEnginePackage(engineId, entry, packagePath, staging, work);
                    if (!prepared.Success)
                    {
                        ConversionDiagnostics.Log("engine.install", new { engineId, ok = false, message = prepared.Message });
                        var prepKind = EngineDiagnostics.FromMessage(prepared.Message);
                        EngineDiagnostics.Log(engineId, prepKind, prepared.Message);
                        ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(prepKind));
                        return new EngineAcquisitionOutcome(false, prepared.Message, simulateOnly, prepared.RollbackPerformed);
                    }

                    var verifiedFiles = BuildVerifiedFiles(entry, prepared.PreparedExe!, prepared.BinarySha256!, prepared.MarkerText);
                    var verifiedTxn = BuildTransaction(
                        engineId, entry, EngineTransactionPhase.Verified, staging, packagePath,
                        archiveHash, prepared.BinarySha256, verifiedFiles, simulateOnly);
                    FlixOwnership.RecordTransaction(layout, verifiedTxn);

                    progress.ReportPhase(MenuProgressWindow.InstallStatus, "Motore: " + entry.DisplayName, 62);
                    var install = ActivatePreparedEngine(engineId, entry, prepared.PreparedExe!, prepared.MarkerText, layout, work, progress);
                    if (!install.Success)
                    {
                        ConversionDiagnostics.Log("engine.install", new { engineId, ok = false, message = install.Message });
                        var installKind = EngineDiagnostics.FromMessage(install.Message);
                        EngineDiagnostics.Log(engineId, installKind, install.Message);
                        ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(installKind));
                        return new EngineAcquisitionOutcome(false, install.Message, simulateOnly, install.RollbackPerformed);
                    }
                    ConversionDiagnostics.Log("engine.install", new { engineId, ok = true });
                    var activatedTxn = BuildTransaction(
                        engineId, entry, EngineTransactionPhase.Activated, staging, packagePath,
                        archiveHash, prepared.BinarySha256, verifiedFiles, simulateOnly);
                    FlixOwnership.RecordTransaction(layout, activatedTxn);
                    if (!FlixOwnership.TryCommitVerifiedAcquisition(layout, activatedTxn, entry, simulateOnly, out string commitError))
                    {
                        ConversionDiagnostics.Log("engine.commit.rejected", new { engineId, error = commitError });
                        EngineDiagnostics.Log(engineId, EngineDiagnosticKind.TransactionIncomplete, commitError);
                        ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(EngineDiagnosticKind.TransactionIncomplete));
                        preserveStaging = true;
                        return new EngineAcquisitionOutcome(false, commitError, simulateOnly, false);
                    }

                    if (entry.InstallRelativePath != null)
                        EngineRuntime.RegisterOwnedTool(entry.InstallRelativePath, layout);
                    EngineRuntime.Refresh();
                    if (entry.InstallRelativePath != null && ResolveExecutable(engineId) == null)
                        EngineRuntime.RegisterOwnedTool(entry.InstallRelativePath, layout);
                    ConversionDiagnostics.Log("engine.snapshot.refresh", new { engineId, present = ResolveExecutable(engineId) != null });

                    progress.SetCancelLocked(false, null);
                    progress.ReportPhase(MenuProgressWindow.PreparingConversionStatus, "Motore pronto: " + entry.DisplayName, 68);
                    ConversionDiagnostics.Current?.EndAcquisition(engineId, true, null);
                    return new EngineAcquisitionOutcome(true, install.Message, simulateOnly, false);
                }
                catch (OperationCanceledException)
                {
                    ConversionDiagnostics.Log("engine.acquire.cancel", new { engineId, user = token.IsCancellationRequested });
                    EngineDiagnostics.Log(engineId, EngineDiagnosticKind.Cancelled);
                    ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(EngineDiagnosticKind.Cancelled));
                    throw;
                }
                catch (TimeoutException ex)
                {
                    ConversionDiagnostics.Log("engine.acquire.timeout", new { engineId, error = ex.Message });
                    EngineDiagnostics.Log(engineId, EngineDiagnosticKind.Timeout, ex.Message);
                    ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(EngineDiagnosticKind.Timeout));
                    throw;
                }
                catch (Exception ex) when (ex is IOException or HttpRequestException or UnauthorizedAccessException or ArgumentOutOfRangeException or ArgumentException)
                {
                    ConversionDiagnostics.Log("engine.acquire.exception", new { engineId, type = ex.GetType().Name, error = ex.Message });
                    var kind = EngineDiagnostics.FromException(ex);
                    EngineDiagnostics.Log(engineId, kind, ex.Message);
                    ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(kind));
                    string message = kind == EngineDiagnosticKind.Unknown ? ex.Message : EngineDiagnostics.UserMessage(kind);
                    return new EngineAcquisitionOutcome(false, message, simulateOnly, true);
                }
                finally
                {
                    if (!preserveStaging) CleanupStaging(staging);
                    ConversionDiagnostics.Log("engine.cleanup", new { engineId, staging, preserved = preserveStaging });
                }
            }
            finally
            {
                Gate.Release();
            }
        }
    }

    static string SafeHost(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return "";
        return uri.Host;
    }

    static async Task<EngineAcquisitionOutcome> SimulateAcquisitionAsync(
        string engineId,
        EngineCatalogEntry entry,
        IEngineAcquisitionProgress progress,
        CancellationToken token,
        FlixInstallRoots roots)
    {
        progress.ReportPhase(MenuProgressWindow.DownloadStatus, "Download simulato (nessun trasferimento rete).", 28);
        await Task.Delay(15, token).ConfigureAwait(false);
        progress.ReportPhase(MenuProgressWindow.IntegrityStatus, "Verifica integrità simulata.", 52);

        string? relative = entry.InstallRelativePath;
        if (relative == null)
        {
            ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(EngineDiagnosticKind.Incompatible));
            return new EngineAcquisitionOutcome(false, "Simulazione non applicabile a " + engineId + ".", true, false);
        }

        byte[] payload = EncodingPayload(engineId);
        string exeHash = FlixOwnership.Sha256HexBytes(payload);
        string? markerText = null;
        string? markerRel = entry.OwnershipMarkerRelativePath;
        if (markerRel != null)
        {
            var marker = new
            {
                engine = engineId,
                version = entry.Version,
                simulated = true,
                acquiredUtc = DateTimeOffset.UtcNow.ToString("O")
            };
            markerText = JsonSerializer.Serialize(marker);
        }

        var verifiedFiles = BuildVerifiedFiles(entry, null, exeHash, markerText);
        string staging = Path.Combine(FlixInstallLayout.StagingDirectory(roots), "engine-" + engineId + "-sim-" + Guid.NewGuid().ToString("N"));
        var verifiedTxn = BuildTransaction(
            engineId, entry, EngineTransactionPhase.Verified, staging, null, null, exeHash, verifiedFiles, true);
        FlixOwnership.RecordTransaction(roots, verifiedTxn);

        string target = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await File.WriteAllBytesAsync(target, payload, token).ConfigureAwait(false);
        if (markerRel != null && markerText != null)
        {
            string markerPath = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), markerRel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
            await File.WriteAllTextAsync(markerPath, markerText, token).ConfigureAwait(false);
        }

        progress.ReportPhase(MenuProgressWindow.InstallStatus, "Installazione simulata completata.", 62);
        var activatedTxn = BuildTransaction(
            engineId, entry, EngineTransactionPhase.Activated, staging, null, null, exeHash, verifiedFiles, true);
        FlixOwnership.RecordTransaction(roots, activatedTxn);
        if (!FlixOwnership.TryCommitVerifiedAcquisition(roots, activatedTxn, entry, true, out string commitError))
        {
            EngineDiagnostics.Log(engineId, EngineDiagnosticKind.TransactionIncomplete, commitError);
            ConversionDiagnostics.Current?.EndAcquisition(engineId, false, EngineDiagnostics.Code(EngineDiagnosticKind.TransactionIncomplete));
            return new EngineAcquisitionOutcome(false, commitError, true, false);
        }
        EngineRuntime.RegisterOwnedTool(relative, roots);
        EngineRuntime.Refresh();
        ConversionDiagnostics.Current?.EndAcquisition(engineId, true, null);
        return new EngineAcquisitionOutcome(true, "Acquisizione simulata di " + entry.DisplayName + ".", true, false);
    }

    static byte[] EncodingPayload(string engineId)
    {
        // Stub eseguibile minimo per test (non viene eseguito nei test automatici di acquisizione).
        var data = new byte[64];
        data[0] = 0x4D;
        data[1] = 0x5A;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), (uint)engineId.GetHashCode(StringComparison.Ordinal));
        return data;
    }

    static async Task<string> DownloadQualifiedAsync(
        EngineCatalogEntry entry,
        string staging,
        IEngineAcquisitionProgress progress,
        CancellationToken token)
    {
        string? url = null;
#if FLIX_LAB
        url = Environment.GetEnvironmentVariable("FLIX_TEST_DOWNLOAD_URL");
#endif
        if (string.IsNullOrWhiteSpace(url)) url = entry.DownloadUrl;
        if (string.IsNullOrEmpty(url))
            throw new IOException("URL download assente.");
        string target = Path.Combine(staging, "download.bin");
        var hops = new List<Uri>();
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { Timeout = DownloadTimeout };
        Uri current = new(url);
        for (int hop = 0; hop <= 5; hop++)
        {
            token.ThrowIfCancellationRequested();
            if (current.Scheme != Uri.UriSchemeHttps)
                throw new IOException("Solo HTTPS consentito.");
            if (!entry.AllowedHosts.Any(h => current.Host.Equals(h, StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Host non autorizzato: " + current.Host);

            using var response = await client.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and <= 399)
            {
                Uri? next = response.Headers.Location;
                if (next == null) throw new IOException("Redirect senza destinazione.");
                if (!next.IsAbsoluteUri) next = new Uri(current, next);
                hops.Add(next);
                if (!EngineCatalogContract.ValidateRedirectChain(current, hops, entry))
                    throw new IOException("Catena di redirect non autorizzata.");
                current = next;
                continue;
            }
            response.EnsureSuccessStatusCode();
            long? len = response.Content.Headers.ContentLength;
            if (len > MaxDownloadBytes) throw new IOException("Download oltre il limite consentito.");
            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await using var file = File.Create(target);
            byte[] buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > MaxDownloadBytes) throw new IOException("Download oltre il limite consentito.");
                await file.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                if (len > 0)
                {
                    int raw = (int)Math.Clamp(total * 100 / len.Value, 0, 99);
                    int pct = 12 + raw * 38 / 100;
                    progress.ReportPhase(MenuProgressWindow.DownloadStatus, "Motore: " + entry.DisplayName, pct);
                }
            }
            return target;
        }
        throw new IOException("Troppi redirect.");
    }

    internal static bool VerifyPackage(string path, EngineCatalogEntry entry, out string error)
    {
        error = "";
        if (!File.Exists(path)) { error = "Pacchetto assente."; return false; }
        if (entry.ExpectedHashes.TryGetValue("archiveSha256", out string? archiveHash))
        {
            string actual = Sha256File(path);
            if (!archiveHash.Equals(actual, StringComparison.OrdinalIgnoreCase))
            {
                error = "Hash archivio non conforme.";
                return false;
            }
        }
        if (entry.ExpectedHashes.TryGetValue("binarySha256", out string? binaryHash)
            && entry.PackageType.Equals("binary", StringComparison.OrdinalIgnoreCase))
        {
            string actual = Sha256File(path);
            if (!binaryHash.Equals(actual, StringComparison.OrdinalIgnoreCase))
            {
                error = "Hash binario non conforme.";
                return false;
            }
        }
        return true;
    }

    static (bool Success, string Message, bool RollbackPerformed, string? PreparedExe, string? MarkerText, string? BinarySha256) PrepareEnginePackage(
        string engineId,
        EngineCatalogEntry entry,
        string packagePath,
        string staging,
        CancellationToken token)
    {
        string? relative = entry.InstallRelativePath;
        if (relative == null)
            return (false, "Percorso di installazione non definito.", false, null, null, null);

        string extractTarget = Path.Combine(staging, "prepared", Path.GetFileName(relative));
        Directory.CreateDirectory(Path.GetDirectoryName(extractTarget)!);
        try
        {
            switch (entry.PackageType.ToLowerInvariant())
            {
                case "zip":
                    ExtractZipSafe(packagePath, staging, extractTarget, token);
                    break;
                case "binary":
                    token.ThrowIfCancellationRequested();
                    File.Copy(packagePath, extractTarget, true);
                    break;
                default:
                    return (false, "Tipo pacchetto non supportato: " + entry.PackageType, false, null, null, null);
            }

            string stagedHash = Sha256File(extractTarget);
            string? catalogBinary = entry.ExpectedHashes.GetValueOrDefault("binarySha256");
            if (!string.IsNullOrEmpty(catalogBinary)
                && !catalogBinary.Equals(stagedHash, StringComparison.OrdinalIgnoreCase))
                return (false, "Hash binario post-estrazione non conforme.", false, null, null, null);

            string binarySha = catalogBinary ?? stagedHash;
            string? markerText = null;
            if (!string.IsNullOrEmpty(entry.OwnershipMarkerRelativePath))
            {
                var marker = new
                {
                    engine = engineId,
                    version = entry.Version,
                    publisher = entry.Publisher,
                    license = entry.License,
                    acquiredUtc = DateTimeOffset.UtcNow.ToString("O")
                };
                markerText = JsonSerializer.Serialize(marker);
            }
            return (true, "Preparazione completata.", false, extractTarget, markerText, binarySha);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, ex.Message, false, null, null, null);
        }
    }

    static (bool Success, string Message, bool RollbackPerformed) ActivatePreparedEngine(
        string engineId,
        EngineCatalogEntry entry,
        string preparedExe,
        string? markerText,
        FlixInstallRoots roots,
        CancellationToken token,
        IEngineAcquisitionProgress progress)
    {
        string? relative = entry.InstallRelativePath;
        if (relative == null)
            return (false, "Percorso di installazione non definito.", false);

        string target = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), relative.Replace('/', Path.DirectorySeparatorChar));
        string? backup = null;
        try
        {
            token.ThrowIfCancellationRequested();
            progress.SetCancelLocked(true, "Installazione motore in corso: sezione non interrompibile.");
            backup = File.Exists(target) ? target + ".rollback-" + Guid.NewGuid().ToString("N") : null;
            if (backup != null) File.Move(target, backup, false);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(preparedExe, target, true);
            if (!string.IsNullOrEmpty(entry.OwnershipMarkerRelativePath) && markerText != null)
            {
                string markerPath = Path.Combine(
                    FlixInstallLayout.AcquiredEnginesRoot(roots),
                    entry.OwnershipMarkerRelativePath.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
                File.WriteAllText(markerPath, markerText);
            }
            try { if (backup != null) File.Delete(backup); } catch (IOException) { }
            return (true, "Installazione completata.", false);
        }
        catch (OperationCanceledException)
        {
            if (backup != null) RollbackFile(backup, target);
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            bool rolled = backup != null && RollbackFile(backup, target);
            return (false, ex.Message, rolled);
        }
    }

    static List<FlixAcquiredFileEntry> BuildVerifiedFiles(
        EngineCatalogEntry entry,
        string? preparedExe,
        string binarySha256,
        string? markerText)
    {
        var files = new List<FlixAcquiredFileEntry>();
        if (!string.IsNullOrEmpty(entry.InstallRelativePath))
        {
            files.Add(new FlixAcquiredFileEntry
            {
                RelativePath = entry.InstallRelativePath.Replace('\\', '/').TrimStart('/'),
                Sha256 = binarySha256.ToLowerInvariant()
            });
        }
        if (!string.IsNullOrEmpty(entry.OwnershipMarkerRelativePath) && markerText != null)
        {
            files.Add(new FlixAcquiredFileEntry
            {
                RelativePath = entry.OwnershipMarkerRelativePath.Replace('\\', '/').TrimStart('/'),
                Sha256 = FlixOwnership.Sha256HexBytes(Encoding.UTF8.GetBytes(markerText))
            });
        }
        return files;
    }

    static FlixEngineTransactionRecord BuildTransaction(
        string engineId,
        EngineCatalogEntry entry,
        EngineTransactionPhase phase,
        string? staging,
        string? packagePath,
        string? archiveSha256,
        string? binarySha256,
        List<FlixAcquiredFileEntry> verifiedFiles,
        bool simulated) =>
        new()
        {
            EngineId = engineId,
            Phase = phase.ToString(),
            StagingPath = staging,
            PackagePath = packagePath,
            TargetRelativePath = entry.InstallRelativePath,
            ArchiveSha256 = archiveSha256,
            BinarySha256 = binarySha256,
            Version = entry.Version,
            Publisher = entry.Publisher,
            License = entry.License,
            CatalogSchemaVersion = EngineCatalogContract.Load().SchemaVersion,
            Origin = simulated ? "flix-acquisition-simulated" : "flix-acquisition",
            VerifiedFiles = verifiedFiles,
            UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
        };

    static void ExtractZipSafe(string zipPath, string staging, string targetExecutable, CancellationToken token = default)
    {
        string extractRoot = Path.Combine(staging, "extract");
        Directory.CreateDirectory(extractRoot);
        long total = 0;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(entry.Name)) continue;
            string dest = Path.GetFullPath(Path.Combine(extractRoot, entry.FullName));
            if (!dest.StartsWith(Path.GetFullPath(extractRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && !dest.Equals(Path.GetFullPath(extractRoot), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Archivio con path traversal rifiutato.");
            if (EnginePaths.IsReparsePoint(dest)) throw new IOException("Reparse point nell'archivio rifiutato.");
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            total += entry.Length;
            if (total > MaxExtractBytes) throw new IOException("Estrazione oltre il limite consentito.");
            entry.ExtractToFile(dest, true);
        }
        string? exe = Directory.EnumerateFiles(extractRoot, Path.GetFileName(targetExecutable), SearchOption.AllDirectories).FirstOrDefault();
        if (exe == null) throw new IOException("Eseguibile atteso non trovato nell'archivio.");
        File.Copy(exe, targetExecutable, true);
    }

    static bool RollbackFile(string backup, string target)
    {
        try
        {
            if (File.Exists(target)) File.Delete(target);
            File.Move(backup, target, false);
            return true;
        }
        catch (IOException) { return false; }
    }

    static void CleanupStaging(string staging)
    {
        try
        {
            if (!Directory.Exists(staging) || EnginePaths.IsReparsePoint(staging)) return;
            var files = new List<string>();
            var dirs = new List<string>();
            var stack = new Stack<string>();
            stack.Push(staging);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                if (EnginePaths.IsReparsePoint(dir)) return;
                dirs.Add(dir);
                foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
                {
                    if (EnginePaths.IsReparsePoint(entry)) return;
                    if ((File.GetAttributes(entry) & FileAttributes.Directory) != 0) stack.Push(entry);
                    else files.Add(entry);
                }
            }
            foreach (string file in files)
            {
                FileAttributes attrs = File.GetAttributes(file);
                if ((attrs & FileAttributes.ReadOnly) != 0) File.SetAttributes(file, attrs & ~FileAttributes.ReadOnly);
                File.Delete(file);
            }
            foreach (string dir in dirs.OrderByDescending(item => item.Length))
            {
                if (dir.Equals(staging, StringComparison.OrdinalIgnoreCase)) continue;
                if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir, false);
            }
            if (!Directory.EnumerateFileSystemEntries(staging).Any()) Directory.Delete(staging, false);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static string? ResolveExecutable(string engineId) => engineId.ToLowerInvariant() switch
    {
        "pandoc" => EngineRuntime.Pandoc,
        "ffmpeg" => EngineRuntime.Ffmpeg,
        "libreoffice" => EngineRuntime.Office,
        _ => null
    };

    static string? ResolveUnderAcquired(string engineId, FlixInstallRoots roots)
    {
        string? file = EngineFileName(engineId);
        if (file == null) return null;
        string owned = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools", file);
        return File.Exists(owned) ? owned : null;
    }

    static string? ResolveUnderPayloadTools(string engineId, FlixInstallRoots roots)
    {
        string? file = EngineFileName(engineId);
        if (file == null) return null;
        string candidate = Path.Combine(roots.PayloadRoot, "tools", file);
        return File.Exists(candidate) ? candidate : null;
    }

    static string? EngineFileName(string engineId) => engineId.ToLowerInvariant() switch
    {
        "pandoc" => "pandoc.exe",
        "ffmpeg" => "ffmpeg.exe",
        _ => null
    };

    static bool IsUnderPayloadTools(string path, FlixInstallRoots roots)
    {
        string tools = Path.Combine(roots.PayloadRoot, "tools");
        return Path.GetFullPath(path).StartsWith(Path.GetFullPath(tools), StringComparison.OrdinalIgnoreCase);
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

    internal static string Sha256Hex(byte[] data)
    {
        byte[] hash = SHA256.HashData(data);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    internal static string Sha256File(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    internal static bool TryBuildTraversalFixtureZip(string zipPath)
    {
        try
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
            using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            var entry = archive.CreateEntry("../escape/pandoc.exe");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("bad");
            return true;
        }
        catch (IOException) { return false; }
    }

    internal static bool ExtractZipRejectsTraversal(string zipPath)
    {
        string staging = Path.Combine(Path.GetTempPath(), "flix-zip-" + Guid.NewGuid().ToString("N"));
        try
        {
            ExtractZipSafe(zipPath, staging, Path.Combine(staging, "pandoc.exe"), CancellationToken.None);
            return false;
        }
        catch (IOException) { return true; }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch (IOException) { }
        }
    }
}

internal static class EnginePaths
{
    internal static bool IsReparsePoint(string path)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return false;
            var attrs = File.GetAttributes(path);
            return (attrs & FileAttributes.ReparsePoint) != 0;
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }
}