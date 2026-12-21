using System.IO;
using System.Text.Json;

namespace Flix;

/// <summary>
/// Protocollo di osservazione sparse. L'esistenza di un JSON non è prova.
/// In produzione l'osservazione deve provenire da Windows, essere associata alla transazione
/// e distinguere atteso da osservato.
/// </summary>
internal sealed class SparseObservationDocument
{
    public string Schema { get; set; } = InstallerTxnContract.ObservationSchema;
    public string TransactionId { get; set; } = "";
    public string RestoreAttemptId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string CaptureSource { get; set; } = "";
    public string UserSid { get; set; } = "";
    public string CapturedUtc { get; set; } = "";
    public string EnumerationStatus { get; set; } = "";
    public string ExpectedExternalLocation { get; set; } = "";
    public string? ObservedExternalLocation { get; set; }
    public string ExternalLocationStatus { get; set; } = "not-observable";
    public bool Simulated { get; set; }
    public bool Verifiable { get; set; }
    public string? EnumerationError { get; set; }
    public List<SparsePackageRecord> Packages { get; set; } = [];
}

internal sealed class EvidenceSparsePackageStore : ISparsePackageStore
{
    readonly SparseSnapshot snapshot;

    internal EvidenceSparsePackageStore(SparseSnapshot snapshot)
    {
        this.snapshot = snapshot;
    }

    public SparseSnapshot Capture() => SparseTransactionIo.CloneSnapshot(snapshot);

    public void RemoveExact(string packageFullName) =>
        throw new IOException("Lo store di evidenza sparse è in sola lettura: restore non eseguito da questo adapter.");

    public void AddExact(SparsePackageRecord package) =>
        throw new IOException("Lo store di evidenza sparse è in sola lettura: restore non eseguito da questo adapter.");
}

internal static class SparseObservationIo
{
    internal const string ObservationFileName = "sparse-observation.json";
    internal const string AttemptFileName = "restore-attempt.json";

    internal static string PathFor(FlixInstallRoots roots) =>
        System.IO.Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), ObservationFileName);

    internal static bool IsProductionCaptureSource(string? source)
    {
        if (string.IsNullOrWhiteSpace(source)) return false;
        return source.Equals("windows-appx", StringComparison.OrdinalIgnoreCase)
            || source.Equals("appx", StringComparison.OrdinalIgnoreCase)
            || source.Equals("powershell", StringComparison.OrdinalIgnoreCase)
            || source.Equals("winrt-packagemanager", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsSimulatedCaptureSource(string? source) =>
        source != null
        && (source.Equals("simulate", StringComparison.OrdinalIgnoreCase)
            || source.Equals("simulated", StringComparison.OrdinalIgnoreCase)
            || source.Equals("memory", StringComparison.OrdinalIgnoreCase)
            || source.Equals("csharp-empty", StringComparison.OrdinalIgnoreCase));

    internal static SparseSnapshot ToSnapshot(SparseObservationDocument doc)
    {
        return new SparseSnapshot
        {
            Captured = string.Equals(doc.EnumerationStatus, "success-empty", StringComparison.OrdinalIgnoreCase)
                || string.Equals(doc.EnumerationStatus, "success-found", StringComparison.OrdinalIgnoreCase),
            Verifiable = doc.Verifiable,
            EnumerationError = doc.EnumerationError,
            IdentityName = SparsePackageIdentity.AuthorizedName,
            AuthorizedPackageFamilyName = SparsePackageIdentity.ObservedPackageFamilyName,
            CaptureSource = doc.CaptureSource,
            ChangedByTransaction = false,
            TransactionId = doc.TransactionId,
            UserSid = doc.UserSid,
            ExpectedExternalLocation = doc.ExpectedExternalLocation,
            ExternalLocationStatus = doc.ExternalLocationStatus,
            ObservationKind = doc.Kind,
            CapturedUtc = doc.CapturedUtc,
            Packages = doc.Packages ?? []
        };
    }

    internal static ISparsePackageStore? TryOpen(
        FlixInstallRoots roots,
        InstallerTransaction.InstallerTransactionState state,
        bool productionPath,
        string expectedKind,
        out string error)
    {
        error = "";
        string path = PathFor(roots);
        if (!File.Exists(path))
        {
            error = "Evidenza di osservazione sparse assente.";
            return null;
        }
        if (SetupManagerCore.IsReparsePointPublic(path))
        {
            error = "Evidenza sparse è un reparse point.";
            return null;
        }

        SparseObservationDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize<SparseObservationDocument>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException ex)
        {
            error = "Evidenza sparse non decodificabile: " + ex.Message;
            return null;
        }
        if (doc == null)
        {
            error = "Evidenza sparse vuota.";
            return null;
        }
        if (!string.Equals(doc.Schema, InstallerTxnContract.ObservationSchema, StringComparison.Ordinal))
        {
            error = "Schema evidenza sparse non valido.";
            return null;
        }
        if (string.IsNullOrWhiteSpace(doc.TransactionId)
            || string.IsNullOrWhiteSpace(state.TransactionId)
            || !doc.TransactionId.Equals(state.TransactionId, StringComparison.OrdinalIgnoreCase))
        {
            error = "Evidenza sparse non associata alla transazione corrente.";
            return null;
        }
        if (!string.IsNullOrWhiteSpace(expectedKind)
            && !doc.Kind.Equals(expectedKind, StringComparison.OrdinalIgnoreCase))
        {
            error = "Evidenza sparse di tipo inatteso (atteso=" + expectedKind + ", effettivo=" + doc.Kind + ").";
            return null;
        }
        if (productionPath)
        {
            if (doc.Simulated || IsSimulatedCaptureSource(doc.CaptureSource))
            {
                error = "Evidenza sparse simulata rifiutata dal percorso produttivo.";
                return null;
            }
            if (!IsProductionCaptureSource(doc.CaptureSource))
            {
                error = "Fonte di cattura sparse non produttiva: " + doc.CaptureSource;
                return null;
            }
        }
        if (!string.IsNullOrWhiteSpace(state.UserSid)
            && !string.IsNullOrWhiteSpace(doc.UserSid)
            && !doc.UserSid.Equals(state.UserSid, StringComparison.OrdinalIgnoreCase))
        {
            error = "SID utente dell'osservazione sparse diverso da quello della transazione.";
            return null;
        }
        if (string.Equals(doc.EnumerationStatus, "failed", StringComparison.OrdinalIgnoreCase)
            || !doc.Verifiable)
        {
            error = "Enumerazione sparse non verificabile: " + (doc.EnumerationError ?? doc.EnumerationStatus);
            return null;
        }
        if (string.Equals(doc.EnumerationStatus, "success-empty", StringComparison.OrdinalIgnoreCase)
            && (doc.Packages == null || doc.Packages.Count == 0))
        {
            doc.Verifiable = true;
        }
        else if (string.Equals(doc.EnumerationStatus, "success-found", StringComparison.OrdinalIgnoreCase)
            && doc.Packages != null && doc.Packages.Count > 0)
        {
            doc.Verifiable = true;
        }
        else
        {
            error = "Stato enumerazione sparse incongruente con i pacchetti osservati.";
            return null;
        }

        if (string.IsNullOrWhiteSpace(doc.CapturedUtc))
        {
            error = "Evidenza sparse senza timestamp.";
            return null;
        }
        if (doc.Packages != null)
        {
            foreach (SparsePackageRecord package in doc.Packages)
            {
                if (package.ExternalLocationStatus.Equals("observed", StringComparison.OrdinalIgnoreCase)
                    && string.IsNullOrWhiteSpace(package.ExternalLocation))
                {
                    error = "ExternalLocation osservata assente.";
                    return null;
                }
                if (!string.IsNullOrWhiteSpace(package.ExternalLocation)
                    && !string.IsNullOrWhiteSpace(doc.ExpectedExternalLocation)
                    && package.ExternalLocation.Equals(doc.ExpectedExternalLocation, StringComparison.OrdinalIgnoreCase)
                    && !package.ExternalLocationStatus.Equals("observed", StringComparison.OrdinalIgnoreCase))
                {
                    error = "ExternalLocation attesa usata come osservazione.";
                    return null;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(state.OpenedUtc)
            && DateTimeOffset.TryParse(state.OpenedUtc, out DateTimeOffset opened)
            && DateTimeOffset.TryParse(doc.CapturedUtc, out DateTimeOffset captured)
            && captured < opened)
        {
            error = "Evidenza sparse obsoleta rispetto all'apertura della transazione.";
            return null;
        }
        if (string.Equals(expectedKind, "post-restore", StringComparison.OrdinalIgnoreCase)
            && !TryMatchRestoreAttempt(roots, state, doc, out error))
            return null;

        SparseSnapshot snapshot = ToSnapshot(doc);
        try { SparseTransactionIo.ValidateSnapshot(snapshot); }
        catch (IOException ex)
        {
            error = ex.Message;
            return null;
        }
        return new EvidenceSparsePackageStore(snapshot);
    }

    internal static void WriteRestoreAttempt(FlixInstallRoots roots, InstallerTransaction.InstallerTransactionState state)
    {
        string dir = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
        Directory.CreateDirectory(dir);
        if (SetupManagerCore.IsReparsePointPublic(dir))
            throw new IOException("Directory journal è un reparse point.");
        var attempt = new RestoreAttemptDocument
        {
            Schema = InstallerTxnContract.RestoreAttemptSchema,
            TransactionId = state.TransactionId,
            AttemptId = Guid.NewGuid().ToString("N"),
            UserSid = string.IsNullOrWhiteSpace(state.UserSid) ? InstallerTxnContract.CurrentUserSid() : state.UserSid,
            StartedUtc = DateTime.UtcNow.ToString("O"),
            Operation = "install-rollback",
            PayloadRoot = state.PayloadRoot
        };
        string path = Path.Combine(dir, AttemptFileName);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(attempt));
        if (File.Exists(path)) File.Replace(tmp, path, null);
        else File.Move(tmp, path);
    }

    static bool TryMatchRestoreAttempt(
        FlixInstallRoots roots,
        InstallerTransaction.InstallerTransactionState state,
        SparseObservationDocument doc,
        out string error)
    {
        error = "";
        string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), AttemptFileName);
        if (!File.Exists(path) || SetupManagerCore.IsReparsePointPublic(path))
        {
            error = "Tentativo di restore assente. La posteriorità rispetto all'apertura non qualifica il post-restore.";
            return false;
        }
        RestoreAttemptDocument? attempt;
        try
        {
            attempt = JsonSerializer.Deserialize<RestoreAttemptDocument>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException ex)
        {
            error = "Tentativo di restore non decodificabile: " + ex.Message;
            return false;
        }
        if (attempt == null
            || !string.Equals(attempt.Schema, InstallerTxnContract.RestoreAttemptSchema, StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(attempt.AttemptId)
            || !string.Equals(attempt.Operation, "install-rollback", StringComparison.Ordinal))
        {
            error = "Tentativo di restore non valido.";
            return false;
        }
        if (!attempt.TransactionId.Equals(state.TransactionId, StringComparison.OrdinalIgnoreCase)
            || !doc.RestoreAttemptId.Equals(attempt.AttemptId, StringComparison.OrdinalIgnoreCase))
        {
            error = "Osservazione non correlata al tentativo di restore corrente.";
            return false;
        }
        if (!string.IsNullOrWhiteSpace(attempt.UserSid)
            && !string.IsNullOrWhiteSpace(doc.UserSid)
            && !doc.UserSid.Equals(attempt.UserSid, StringComparison.OrdinalIgnoreCase))
        {
            error = "SID dell'osservazione diverso da quello del tentativo di restore.";
            return false;
        }
        if (!DateTimeOffset.TryParse(attempt.StartedUtc, out DateTimeOffset started)
            || !DateTimeOffset.TryParse(doc.CapturedUtc, out DateTimeOffset captured)
            || captured < started)
        {
            error = "Osservazione precedente al tentativo di restore.";
            return false;
        }
        string payload = (state.PayloadRoot ?? "").TrimEnd('\\', '/');
        string expectedRoot = (doc.ExpectedExternalLocation ?? "").TrimEnd('\\', '/');
        if (string.IsNullOrWhiteSpace(expectedRoot)
            || string.IsNullOrWhiteSpace(payload)
            || !expectedRoot.Equals(payload, StringComparison.OrdinalIgnoreCase))
        {
            error = "Radice osservata non coincidente con il payload autorizzato.";
            return false;
        }
        return true;
    }
}

internal sealed class RestoreAttemptDocument
{
    public string Schema { get; set; } = InstallerTxnContract.RestoreAttemptSchema;
    public string TransactionId { get; set; } = "";
    public string AttemptId { get; set; } = "";
    public string UserSid { get; set; } = "";
    public string StartedUtc { get; set; } = "";
    public string Operation { get; set; } = "";
    public string PayloadRoot { get; set; } = "";
}
