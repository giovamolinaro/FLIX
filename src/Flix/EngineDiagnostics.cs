using System.IO;
using System.Net.Http;

namespace Flix;

/// <summary>Codici diagnostici acquisizione distinguibili (FV-003). Nessuna credenziale esposta.</summary>
internal enum EngineDiagnosticKind
{
    EngineAbsent,
    AcquisitionRequired,
    DownloadFailed,
    RedirectDenied,
    HashInvalid,
    ExtractFailed,
    Timeout,
    Cancelled,
    Incompatible,
    OwnershipAmbiguous,
    TransactionIncomplete,
    RecoveryFailed,
    ComponentInUse,
    UserNotAuthorized,
    Unknown
}

internal static class EngineDiagnostics
{
    internal static string Code(EngineDiagnosticKind kind) => kind switch
    {
        EngineDiagnosticKind.EngineAbsent => "engine.absent",
        EngineDiagnosticKind.AcquisitionRequired => "acquisition.required",
        EngineDiagnosticKind.DownloadFailed => "download.failed",
        EngineDiagnosticKind.RedirectDenied => "redirect.denied",
        EngineDiagnosticKind.HashInvalid => "hash.invalid",
        EngineDiagnosticKind.ExtractFailed => "extract.failed",
        EngineDiagnosticKind.Timeout => "timeout",
        EngineDiagnosticKind.Cancelled => "cancelled",
        EngineDiagnosticKind.Incompatible => "incompatible",
        EngineDiagnosticKind.OwnershipAmbiguous => "ownership.ambiguous",
        EngineDiagnosticKind.TransactionIncomplete => "transaction.incomplete",
        EngineDiagnosticKind.RecoveryFailed => "recovery.failed",
        EngineDiagnosticKind.ComponentInUse => "component.in_use",
        EngineDiagnosticKind.UserNotAuthorized => "acquisition.not_authorized",
        _ => "unknown"
    };

    internal static string UserMessage(EngineDiagnosticKind kind) => kind switch
    {
        EngineDiagnosticKind.EngineAbsent => "Motore assente.",
        EngineDiagnosticKind.AcquisitionRequired => "Per questa conversione serve installare un motore aggiuntivo.",
        EngineDiagnosticKind.DownloadFailed => "Download del motore non riuscito.",
        EngineDiagnosticKind.RedirectDenied => "Download rifiutato: redirect non consentito.",
        EngineDiagnosticKind.HashInvalid => "Il pacchetto scaricato non supera la verifica di integrità.",
        EngineDiagnosticKind.ExtractFailed => "Estrazione del pacchetto motore non riuscita.",
        EngineDiagnosticKind.Timeout => "Operazione sul motore scaduta.",
        EngineDiagnosticKind.Cancelled => "Acquisizione motore annullata.",
        EngineDiagnosticKind.Incompatible => "Motore presente ma non compatibile con FLIX.",
        EngineDiagnosticKind.OwnershipAmbiguous => "Proprietà del motore ambigua o non verificabile.",
        EngineDiagnosticKind.TransactionIncomplete => "Transazione di acquisizione incompleta.",
        EngineDiagnosticKind.RecoveryFailed => "Recovery dell'acquisizione non riuscito.",
        EngineDiagnosticKind.ComponentInUse => "Operazione setup o acquisizione motori già in corso.",
        EngineDiagnosticKind.UserNotAuthorized => "Acquisizione non autorizzata dall'utente.",
        _ => "Acquisizione motore non riuscita."
    };

    internal static EngineDiagnosticKind FromAvailability(EngineAvailabilityKind kind) => kind switch
    {
        EngineAvailabilityKind.Absent => EngineDiagnosticKind.EngineAbsent,
        EngineAvailabilityKind.AcquisitionDisabled => EngineDiagnosticKind.AcquisitionRequired,
        EngineAvailabilityKind.AcquisitionNotAuthorized => EngineDiagnosticKind.UserNotAuthorized,
        EngineAvailabilityKind.UnqualifiedSource => EngineDiagnosticKind.DownloadFailed,
        EngineAvailabilityKind.Incompatible => EngineDiagnosticKind.Incompatible,
        _ => EngineDiagnosticKind.Unknown
    };

    internal static EngineDiagnosticKind FromMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return EngineDiagnosticKind.Unknown;
        string normalized = message;
        if (normalized.Contains("redirect", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("Host non autorizzato", StringComparison.Ordinal)
            || normalized.Contains("Catena di redirect", StringComparison.Ordinal))
            return EngineDiagnosticKind.RedirectDenied;
        if (normalized.Contains("Hash", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("integrità", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("non conforme", StringComparison.OrdinalIgnoreCase))
            return EngineDiagnosticKind.HashInvalid;
        if (normalized.Contains("Estrazione", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("archivio", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("traversal", StringComparison.OrdinalIgnoreCase))
            return EngineDiagnosticKind.ExtractFailed;
        if (normalized.Contains("scadut", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("timeout", StringComparison.OrdinalIgnoreCase))
            return EngineDiagnosticKind.Timeout;
        if (normalized.Contains("annullat", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("interrott", StringComparison.OrdinalIgnoreCase))
            return EngineDiagnosticKind.Cancelled;
        if (normalized.Contains("già in corso", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("SetupBusy", StringComparison.OrdinalIgnoreCase))
            return EngineDiagnosticKind.ComponentInUse;
        if (normalized.Contains("non verificat", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("Utilizzo impedito", StringComparison.Ordinal))
            return EngineDiagnosticKind.Incompatible;
        if (normalized.Contains("transazione", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("commit", StringComparison.OrdinalIgnoreCase))
            return EngineDiagnosticKind.TransactionIncomplete;
        if (normalized.Contains("recovery", StringComparison.OrdinalIgnoreCase))
            return EngineDiagnosticKind.RecoveryFailed;
        if (normalized.Contains("proprietà", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("ownership", StringComparison.OrdinalIgnoreCase))
            return EngineDiagnosticKind.OwnershipAmbiguous;
        if (normalized.Contains("download", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("404", StringComparison.Ordinal)
            || normalized.Contains("HTTPS", StringComparison.Ordinal))
            return EngineDiagnosticKind.DownloadFailed;
        return EngineDiagnosticKind.Unknown;
    }

    internal static EngineDiagnosticKind FromException(Exception ex) => ex switch
    {
        OperationCanceledException => EngineDiagnosticKind.Cancelled,
        TimeoutException => EngineDiagnosticKind.Timeout,
        HttpRequestException => EngineDiagnosticKind.DownloadFailed,
        IOException io => FromMessage(io.Message),
        UnauthorizedAccessException => EngineDiagnosticKind.ExtractFailed,
        _ => FromMessage(ex.Message)
    };

    internal static void Log(string engineId, EngineDiagnosticKind kind, string? detail = null)
    {
        string code = Code(kind);
        ConversionDiagnostics.Log("engine.diagnostic", new
        {
            engineId,
            code,
            kind = kind.ToString(),
            detail = Sanitize(detail),
            message = UserMessage(kind)
        });
    }

    static string? Sanitize(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail)) return null;
        detail = detail.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (detail.Length > 240) detail = detail[..240];
        return detail;
    }
}