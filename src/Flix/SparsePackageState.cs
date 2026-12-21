using System.IO;
using System.Linq;
using System.Text.Json;

namespace Flix;

/// <summary>
/// Snapshot sparse pre-transazione. L'identità autorizzata è il Name MSIX, non il thumbprint del certificato.
/// PublisherId/PFN osservato in VM: Flix.ShellModern.Candidate.06C_vfzsx7f9pq3aw.
/// </summary>
internal static class SparsePackageIdentity
{
    internal const string AuthorizedName = "Flix.ShellModern.Candidate.06C";
    internal const string ObservedPackageFamilyName = "Flix.ShellModern.Candidate.06C_vfzsx7f9pq3aw";
    internal const string AuthorizedVersion = "1.0.8.0";
    internal const string CertificateThumbprint = "16B8325FB634A9C5F497E7159531B8EED4CB3239";
}

internal sealed class SparsePackageRecord
{
    public string Name { get; set; } = "";
    public string PackageFamilyName { get; set; } = "";
    public string PackageFullName { get; set; } = "";
    public string Version { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string User { get; set; } = "";
    public string? InstallLocation { get; set; }
    public string? ExternalLocation { get; set; }
    public string ExternalLocationStatus { get; set; } = "not-observable";
}

internal sealed class SparseSnapshot
{
    public bool Captured { get; set; }
    public bool Verifiable { get; set; }
    public string? EnumerationError { get; set; }
    public string IdentityName { get; set; } = SparsePackageIdentity.AuthorizedName;
    public string AuthorizedPackageFamilyName { get; set; } = SparsePackageIdentity.ObservedPackageFamilyName;
    public string CaptureSource { get; set; } = "";
    public bool ChangedByTransaction { get; set; }
    public string TransactionId { get; set; } = "";
    public string UserSid { get; set; } = "";
    public string ExpectedExternalLocation { get; set; } = "";
    public string ExternalLocationStatus { get; set; } = "";
    public string ObservationKind { get; set; } = "";
    public string CapturedUtc { get; set; } = "";
    public List<SparsePackageRecord> Packages { get; set; } = [];
}

internal interface ISparsePackageStore
{
    SparseSnapshot Capture();
    void RemoveExact(string packageFullName);
    void AddExact(SparsePackageRecord package);
}

internal sealed class MemorySparsePackageStore : ISparsePackageStore
{
    public List<SparsePackageRecord> Packages { get; } = [];
    public bool EnumerationFails { get; set; }
    public string EnumerationError { get; set; } = "Enumerazione Appx simulata non disponibile.";
    public string User { get; set; } = "simulated-user";

    public SparseSnapshot Capture()
    {
        if (EnumerationFails)
        {
            return new SparseSnapshot
            {
                Captured = false,
                Verifiable = false,
                EnumerationError = EnumerationError,
                CaptureSource = "memory",
                Packages = []
            };
        }

        var authorized = Packages
            .Where(IsAuthorizedIdentity)
            .Select(Clone)
            .ToList();
        return new SparseSnapshot
        {
            Captured = true,
            Verifiable = true,
            CaptureSource = "memory",
            Packages = authorized
        };
    }

    public void RemoveExact(string packageFullName)
    {
        if (string.IsNullOrWhiteSpace(packageFullName))
            throw new IOException("Rimozione sparse rifiutata: PackageFullName assente.");
        int removed = Packages.RemoveAll(pkg =>
            string.Equals(pkg.PackageFullName, packageFullName, StringComparison.OrdinalIgnoreCase));
        if (removed == 0)
            throw new IOException("Pacchetto sparse non trovato per rimozione esatta: " + packageFullName);
    }

    public void AddExact(SparsePackageRecord package)
    {
        ValidateAuthorized(package);
        if (Packages.Any(pkg => string.Equals(pkg.PackageFullName, package.PackageFullName, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Pacchetto sparse già presente: " + package.PackageFullName);
        Packages.Add(Clone(package));
    }

    internal static bool IsAuthorizedIdentity(SparsePackageRecord package)
    {
        if (package == null) return false;
        if (!string.Equals(package.Name, SparsePackageIdentity.AuthorizedName, StringComparison.Ordinal))
            return false;
        if (!string.Equals(package.PackageFamilyName, SparsePackageIdentity.ObservedPackageFamilyName, StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.Equals(package.PackageFamilyName, SparsePackageIdentity.CertificateThumbprint, StringComparison.OrdinalIgnoreCase)
            || (package.PackageFamilyName ?? "").IndexOf(SparsePackageIdentity.CertificateThumbprint, StringComparison.OrdinalIgnoreCase) >= 0)
            return false;
        return !string.IsNullOrWhiteSpace(package.PackageFullName);
    }

    static void ValidateAuthorized(SparsePackageRecord package)
    {
        if (!IsAuthorizedIdentity(package))
            throw new IOException("Identità sparse non autorizzata (Name/PFN). Thumbprint certificato non è PublisherId.");
    }

    internal static SparsePackageRecord Clone(SparsePackageRecord package) => new()
    {
        Name = package.Name,
        PackageFamilyName = package.PackageFamilyName,
        PackageFullName = package.PackageFullName,
        Version = package.Version,
        Publisher = package.Publisher,
        User = package.User,
        InstallLocation = package.InstallLocation,
        ExternalLocation = package.ExternalLocation,
        ExternalLocationStatus = package.ExternalLocationStatus
    };
}

internal static class SparseTransactionIo
{
    internal const string RegisterResultFileName = "sparse-register-result.json";

    internal static SparseSnapshot CaptureOrFail(ISparsePackageStore? store, string captureSource)
    {
        if (store == null)
            throw new IOException("Adapter sparse assente: l'osservazione non è qualificabile e non viene simulata.");

        SparseSnapshot snapshot = store.Capture();
        snapshot.CaptureSource = string.IsNullOrWhiteSpace(snapshot.CaptureSource) ? captureSource : snapshot.CaptureSource;
        ValidateSnapshot(snapshot);
        return snapshot;
    }

    internal static SparseSnapshot CloneSnapshot(SparseSnapshot snapshot)
    {
        return new SparseSnapshot
        {
            Captured = snapshot.Captured,
            Verifiable = snapshot.Verifiable,
            EnumerationError = snapshot.EnumerationError,
            IdentityName = snapshot.IdentityName,
            AuthorizedPackageFamilyName = snapshot.AuthorizedPackageFamilyName,
            CaptureSource = snapshot.CaptureSource,
            ChangedByTransaction = snapshot.ChangedByTransaction,
            TransactionId = snapshot.TransactionId,
            UserSid = snapshot.UserSid,
            ExpectedExternalLocation = snapshot.ExpectedExternalLocation,
            ExternalLocationStatus = snapshot.ExternalLocationStatus,
            ObservationKind = snapshot.ObservationKind,
            CapturedUtc = snapshot.CapturedUtc,
            Packages = snapshot.Packages.Select(MemorySparsePackageStore.Clone).ToList()
        };
    }

    internal static void ValidateSnapshot(SparseSnapshot? snapshot)
    {
        if (snapshot == null)
            throw new IOException("Snapshot sparse assente.");
        if (!snapshot.Captured || !snapshot.Verifiable)
            throw new IOException("Snapshot sparse non verificabile: " + (snapshot.EnumerationError ?? "enumerazione incompleta."));
        if (snapshot.Packages == null)
            throw new IOException("Snapshot sparse incompleto: elenco pacchetti assente.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SparsePackageRecord package in snapshot.Packages)
        {
            if (!MemorySparsePackageStore.IsAuthorizedIdentity(package))
                throw new IOException("Snapshot sparse contiene identità non autorizzata o PFN/thumbprint confusi.");
            if (!seen.Add(package.PackageFullName))
                throw new IOException("Snapshot sparse duplicato: " + package.PackageFullName);
        }
    }

    internal static bool SnapshotsMatch(SparseSnapshot expected, SparseSnapshot actual)
    {
        if (expected.Packages.Count != actual.Packages.Count) return false;
        foreach (SparsePackageRecord want in expected.Packages.OrderBy(p => p.PackageFullName, StringComparer.OrdinalIgnoreCase))
        {
            SparsePackageRecord? have = actual.Packages.FirstOrDefault(p =>
                string.Equals(p.PackageFullName, want.PackageFullName, StringComparison.OrdinalIgnoreCase));
            if (have == null) return false;
            if (!string.Equals(have.Name, want.Name, StringComparison.Ordinal)) return false;
            if (!string.Equals(have.PackageFamilyName, want.PackageFamilyName, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.Equals(have.Version, want.Version, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrWhiteSpace(want.User) && !string.Equals(have.User, want.User, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.Equals(have.Publisher ?? "", want.Publisher ?? "", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(want.Publisher))
                return false;
            if (!string.IsNullOrWhiteSpace(want.ExternalLocation)
                && !string.Equals(have.ExternalLocation ?? "", want.ExternalLocation, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    internal static void Restore(ISparsePackageStore store, SparseSnapshot previous)
    {
        ValidateSnapshot(previous);
        SparseSnapshot current = store.Capture();
        ValidateSnapshot(current);
        var previousNames = new HashSet<string>(previous.Packages.Select(p => p.PackageFullName), StringComparer.OrdinalIgnoreCase);
        foreach (SparsePackageRecord extra in current.Packages)
        {
            if (!previousNames.Contains(extra.PackageFullName))
                store.RemoveExact(extra.PackageFullName);
        }
        current = store.Capture();
        ValidateSnapshot(current);
        var currentNames = new HashSet<string>(current.Packages.Select(p => p.PackageFullName), StringComparer.OrdinalIgnoreCase);
        foreach (SparsePackageRecord missing in previous.Packages)
        {
            if (!currentNames.Contains(missing.PackageFullName))
                store.AddExact(missing);
        }
        SparseSnapshot restored = store.Capture();
        ValidateSnapshot(restored);
        if (!SnapshotsMatch(previous, restored))
            throw new IOException("Ripristino sparse non verificato rispetto allo snapshot pre-transazione.");
    }

    internal static void WriteRegisterResult(FlixInstallRoots roots, object result)
    {
        string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), RegisterResultFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    }
}
