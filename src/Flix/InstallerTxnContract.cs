using System.Security.Principal;

namespace Flix;

/// <summary>
/// Contratto transazionale installer. I nomi logici sono semantici; Phase resta il valore persistito.
/// Non dichiara atomicità ACID globale nativa.
/// </summary>
internal static class InstallerTxnContract
{
    internal const string SchemaVersion3 = "flix-installer-transaction/3";
    internal const string SchemaVersion4 = "flix-installer-transaction/4";
    internal const string ObservationSchema = "flix-sparse-observation/1";
    internal const string RestoreAttemptSchema = "flix-restore-attempt/1";
    internal const string UninstallRecoverySchema = "flix-uninstall-prepare-recovery/2";

    internal const string LogicalPrepared = "PREPARED";
    internal const string LogicalApplying = "APPLYING";
    internal const string LogicalVerifying = "VERIFYING";
    internal const string LogicalCommitted = "COMMITTED";
    internal const string LogicalCleanupPending = "CLEANUP_PENDING";
    internal const string LogicalFinalized = "FINALIZED";
    internal const string LogicalRollingBack = "ROLLING_BACK";
    internal const string LogicalRolledBack = "ROLLED_BACK";
    internal const string LogicalRecoveryRequired = "RECOVERY_REQUIRED";

    internal const string PhaseOpen = "open";
    internal const string PhaseSealed = "sealed";
    internal const string PhaseSealPartial = "seal-partial";
    internal const string PhaseCommitted = "committed";
    internal const string PhaseCleanupPending = "cleanup-pending";
    internal const string PhaseFinalized = "finalized";
    internal const string PhaseRollingBack = "rolling-back";
    internal const string PhaseRolledBack = "rolled-back";
    internal const string PhaseRecoveryRequired = "recovery-required";

    internal const int ExitOk = 0;
    internal const int ExitFailed = 1;
    internal const int ExitShipTestInputRejected = 2;
    internal const int ExitCleanupIncomplete = 4;
    internal const int ExitRecoveryRequired = 5;
    internal const int ExitRollbackIncomplete = 6;

    internal const int InnoRollbackFirstInstall = 41;
    internal const int InnoRollbackUpdate = 42;
    internal const int InnoCommitFailedRolledBack = 43;
    internal const int InnoCommitCleanupIncomplete = 45;

    internal static string CurrentUserSid()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value ?? "";
    }

    internal static string LogicalStateFromPhase(string? phase) => phase?.Trim().ToLowerInvariant() switch
    {
        PhaseOpen => LogicalPrepared,
        PhaseSealed => LogicalVerifying,
        PhaseSealPartial => LogicalRecoveryRequired,
        PhaseCommitted => LogicalCommitted,
        PhaseCleanupPending => LogicalCleanupPending,
        PhaseFinalized => LogicalFinalized,
        PhaseRollingBack => LogicalRollingBack,
        PhaseRolledBack => LogicalRolledBack,
        PhaseRecoveryRequired => LogicalRecoveryRequired,
        _ => LogicalRecoveryRequired
    };

    internal static bool IsContractSchema(string? schema) =>
        schema != null
        && (schema.Equals(InstallerTransaction.SchemaVersion2, StringComparison.Ordinal)
            || schema.Equals(SchemaVersion3, StringComparison.Ordinal)
            || schema.Equals(SchemaVersion4, StringComparison.Ordinal));

    internal static bool IsUnresolvedPhase(string? phase)
    {
        if (string.IsNullOrWhiteSpace(phase)) return false;
        return phase.Equals(PhaseOpen, StringComparison.OrdinalIgnoreCase)
            || phase.Equals(PhaseSealed, StringComparison.OrdinalIgnoreCase)
            || phase.Equals(PhaseSealPartial, StringComparison.OrdinalIgnoreCase)
            || phase.Equals(PhaseCommitted, StringComparison.OrdinalIgnoreCase)
            || phase.Equals(PhaseCleanupPending, StringComparison.OrdinalIgnoreCase)
            || phase.Equals(PhaseRollingBack, StringComparison.OrdinalIgnoreCase)
            || phase.Equals(PhaseRecoveryRequired, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsCommitPersistedPhase(string? phase) =>
        phase != null
        && (phase.Equals(PhaseCommitted, StringComparison.OrdinalIgnoreCase)
            || phase.Equals(PhaseCleanupPending, StringComparison.OrdinalIgnoreCase)
            || phase.Equals(PhaseFinalized, StringComparison.OrdinalIgnoreCase));

    internal static int ExitFromDiagnostic(string diagnostic, bool success)
    {
        if (success) return ExitOk;
        return diagnostic switch
        {
            "CleanupIncomplete" => ExitCleanupIncomplete,
            "RecoveryRequired" => ExitRecoveryRequired,
            "RollbackIncomplete" => ExitFailed,
            _ => ExitFailed
        };
    }
}
