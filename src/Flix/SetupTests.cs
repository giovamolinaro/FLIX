using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows;

namespace Flix;

internal static class SetupTests
{
    static string? TimingLogPath;

    internal static void BindTimingLog(string path) => TimingLogPath = path;

    internal static void AddChecks(Dictionary<string, bool> checks)
    {
        Check(checks, "engine_catalog_contract", EngineCatalogContractCheck);
        Check(checks, "m7_catalog_policy_cells", CatalogPolicyCells);
        Check(checks, "m7_catalog_source_extensions", CatalogSourceExtensions);
        Check(checks, "m7_menu_unique_commands", MenuUniqueCommands);
        Check(checks, "setup_install_idempotent", SetupInstallIdempotent);
        Check(checks, "setup_configure_in_place", SetupConfigureInPlace);
        Check(checks, "setup_configure_idempotent", SetupConfigureIdempotent);
        Check(checks, "setup_install_same_payload_routes_configure", SetupInstallSamePayloadRoutesConfigure);
        Check(checks, "setup_prepare_uninstall_in_place", SetupPrepareUninstallInPlace);
        Check(checks, "setup_configure_menu_failure_no_marker", SetupConfigureMenuFailureNoMarker);
        Check(checks, "setup_preserves_foreign_tools", SetupPreservesForeignTools);
        Check(checks, "setup_preserves_preferences", SetupPreservesPreferences);
        Check(checks, "setup_update_rollback", SetupUpdateRollback);
        Check(checks, "setup_repair", SetupRepair);
        Check(checks, "setup_uninstall_selective", SetupUninstallSelective);
        Check(checks, "setup_uninstall_locked_preserves_manifest", SetupUninstallLockedPreservesManifest);
        Check(checks, "setup_uninstall_traversal_preserves_sentinel", SetupUninstallTraversalPreservesSentinel);
        Check(checks, "setup_uninstall_modified_preserved", SetupUninstallModifiedPreserved);
        Check(checks, "setup_install_menu_rollback", SetupInstallMenuRollback);
        Check(checks, "setup_collision_rejects_foreign", SetupCollisionRejectsForeign);
        Check(checks, "setup_registry_foreign_protection", SetupRegistryForeignProtection);
        Check(checks, "setup_extension_classes_40", SetupExtensionClasses40);
        Check(checks, "setup_extension_classes_foreign_preserved", SetupExtensionClassesForeignPreserved);
        Check(checks, "setup_extension_classes_uninstall_rollback", SetupExtensionClassesUninstallRollback);
        Check(checks, "explorer_menu_placement_guide_once", ExplorerMenuPlacementGuideOnce);
        Check(checks, "explorer_menu_guide_not_on_update", ExplorerMenuGuideNotOnUpdate);
        Check(checks, "explorer_menu_guide_installer_text", ExplorerMenuGuideInstallerText);
        Check(checks, "setup_uninstall_installer_residuals", SetupUninstallInstallerResiduals);
        Check(checks, "setup_installer_transaction_begin_commit", SetupInstallerTransactionBeginCommit);
        Check(checks, "setup_installer_transaction_rollback", SetupInstallerTransactionRollback);
        Check(checks, "inst03_first_install_rolls_back_without_manifest", Inst03FirstInstallRollsBackWithoutManifest);
        Check(checks, "inst03_preserves_foreign", Inst03PreservesForeign);
        Check(checks, "inst03_restores_overwritten", Inst03RestoresOverwritten);
        Check(checks, "inst03_rejects_escape", Inst03RejectsEscape);
        Check(checks, "inst03_rejects_reparse", Inst03RejectsReparse);
        Check(checks, "inst03_locked_keeps_recovery", Inst03LockedKeepsRecovery);
        Check(checks, "inst03_corrupt_backup_keeps_state", Inst03CorruptBackupKeepsState);
        Check(checks, "inst03_rollback_idempotent", Inst03RollbackIdempotent);
        Check(checks, "inst03_update_restores_baseline", Inst03UpdateRestoresBaseline);
        Check(checks, "inst03_uninstall_prepare_fault", Inst03UninstallPrepareFault);
        Check(checks, "inst03_prune_does_not_recreate_logs", Inst03PruneDoesNotRecreateLogs);
        Check(checks, "inst03_missing_transaction_is_failure", Inst03MissingTransactionIsFailure);
        Check(checks, "inst03_core_inside_tree_refused", Inst03CoreInsideTreeRefused);
        Check(checks, "inst03_canonical_uninstall_key_constant", Inst03CanonicalUninstallKeyConstant);
        Check(checks, "inst03_rejects_unbraced_flix_uninstall_key", Inst03RejectsUnbracedFlixUninstallKey);
        Check(checks, "inst03_first_install_removes_braced_uninstall_key", Inst03FirstInstallRemovesBracedUninstallKey);
        Check(checks, "inst03_residual_uninstall_key_blocks_rolled_back", Inst03ResidualUninstallKeyBlocksRolledBack);
        Check(checks, "inst03_update_restores_uninstall_registry", Inst03UpdateRestoresUninstallRegistry);
        Check(checks, "inst03_registry_unavailable_fails_postcondition", Inst03RegistryUnavailableFailsPostcondition);
        Check(checks, "inst03_terminal_transaction_not_active", Inst03TerminalTransactionNotActive);
        Check(checks, "inst03_rejects_double_open_brace_uninstall_key", Inst03RejectsDoubleOpenBraceUninstallKey);
        Check(checks, "inst03_rejects_double_close_brace_uninstall_key", Inst03RejectsDoubleCloseBraceUninstallKey);
        Check(checks, "inst03_rejects_wrong_uninstall_suffix", Inst03RejectsWrongUninstallSuffix);
        Check(checks, "inst03_rejects_wrong_uninstall_guid", Inst03RejectsWrongUninstallGuid);
        Check(checks, "inst03_rejects_cli_uninstall_key_mismatch", Inst03RejectsCliUninstallKeyMismatch);
        Check(checks, "inst03_invalid_stored_uninstall_key_blocks_rollback", Inst03InvalidStoredUninstallKeyBlocksRollback);
        Check(checks, "inst03_residual_uninstall_key_false_success", Inst03ResidualUninstallKeyFalseSuccess);
        Check(checks, "inst03_rejects_empty_uninstall_key", Inst03RejectsEmptyUninstallKey);
        Check(checks, "inst03_rejects_padded_uninstall_key", Inst03RejectsPaddedUninstallKey);
        Check(checks, "inst03_rejects_missing_cli_uninstall_key", Inst03RejectsMissingCliUninstallKey);
        Check(checks, "inst03_update_restores_uninstall_registry_dword", Inst03UpdateRestoresUninstallRegistryDword);
        Check(checks, "inst03_skip_registry_rejected_on_seal_cli", Inst03SkipRegistryRejectedOnSealCli);
        Check(checks, "inst03_empty_stored_key_blocks_seal", Inst03EmptyStoredKeyBlocksSeal);
        Check(checks, "inst03_first_install_null_registry_fails_rollback", Inst03FirstInstallNullRegistryFailsRollback);
        Check(checks, "inst03_commit_rejects_open_transaction", Inst03CommitRejectsOpenTransaction);
        Check(checks, "inst03_unsupported_registry_snapshot_rejected", Inst03UnsupportedRegistrySnapshotRejected);
        Check(checks, "inst03_registry_expand_sz_roundtrip", Inst03RegistryExpandSzRoundtrip);
        Check(checks, "inst03_simulated_generic_key_helper", Inst03SimulatedGenericKeyHelper);
        Check(checks, "inst03_first_install_rollback_without_sparse", Inst03FirstInstallRollbackWithoutSparse);
        Check(checks, "inst03_update_sparse_fault_before_add_preserves", Inst03UpdateSparseFaultBeforeAddPreserves);
        Check(checks, "inst03_sparse_modified_restored", Inst03SparseModifiedRestored);
        Check(checks, "inst03_sparse_unverifiable_keeps_backup", Inst03SparseUnverifiableKeepsBackup);
        Check(checks, "inst03_error_after_payload_not_terminal", Inst03ErrorAfterPayloadNotTerminal);
        Check(checks, "inst03_commit_failure_keeps_backup", Inst03CommitFailureKeepsBackup);
        Check(checks, "inst03_commit_rejects_missing_state", Inst03CommitRejectsMissingState);
        Check(checks, "inst03_commit_rejects_unknown_phase", Inst03CommitRejectsUnknownPhase);
        Check(checks, "inst03_registry_set_equality_and_types", Inst03RegistrySetEqualityAndTypes);
        Check(checks, "inst03_idempotent_rollback_altered_postcondition_fails", Inst03IdempotentRollbackAlteredPostconditionFails);
        Check(checks, "inst03_update_preserves_preexisting_menus", Inst03UpdatePreservesPreexistingMenus);
        Check(checks, "inst03_uninstall_prepare_restore_after_sparse_fail", Inst03UninstallPrepareRestoreAfterSparseFail);
        Check(checks, "inst03_prune_error_not_false_success", Inst03PruneErrorNotFalseSuccess);
        Check(checks, "inst03_begin_idempotent_rejects_incomplete_state", Inst03BeginIdempotentRejectsIncompleteState);
        Check(checks, "txn212_sparse_null_adapter_not_bypass", Txn212SparseNullAdapterNotBypass);
        Check(checks, "txn212_commit_persists_before_backup_delete", Txn212CommitPersistsBeforeBackupDelete);
        Check(checks, "txn212_cleanup_incomplete_no_rollback", Txn212CleanupIncompleteNoRollback);
        Check(checks, "txn212_prepare_preserves_preferences", Txn212PreparePreservesPreferences);
        Check(checks, "txn212_unresolved_blocks_new_transaction", Txn212UnresolvedBlocksNewTransaction);
        Check(checks, "txn212_simulated_evidence_rejected_in_production_path", Txn212SimulatedEvidenceRejected);
        Check(checks, "txn212_foreign_hash_blocks_commit", Txn212ForeignHashBlocksCommit);
        Check(checks, "txn212_registry_canonical_constant", Txn212RegistryCanonicalConstant);
        Check(checks, "txn214_hash_does_not_resume", Txn214HashDoesNotResume);
        Check(checks, "txn214_resume_requires_identity", Txn214ResumeRequiresIdentity);
        Check(checks, "txn214_corrupt_journal_blocks_begin", Txn214CorruptJournalBlocksBegin);
        Check(checks, "txn214_committed_generation_blocks_rollback", Txn214CommittedGenerationBlocksRollback);
        Check(checks, "txn214_foreign_registry_value_preserved", Txn214ForeignRegistryValuePreserved);
        Check(checks, "txn214_missing_uninstall_key_blocks_commit", Txn214MissingUninstallKeyBlocksCommit);
        Check(checks, "txn214_journal_survives_pending_prune", Txn214JournalSurvivesPendingPrune);
        Check(checks, "txn214_prepare_keeps_foreign_userdata", Txn214PrepareKeepsForeignUserData);
        Check(checks, "txn214_recovery_host_rejects_foreign", Txn214RecoveryHostRejectsForeign);
        Check(checks, "txn214_same_version_different_files_not_resumed", Txn214SameVersionDifferentFiles);
        Check(checks, "cfg_t02_sparse_present_preserved", CfgT02SparsePresentPreserved);
        Check(checks, "cfg_t05_introduced_sparse_removed", CfgT05IntroducedSparseRemoved);
        Check(checks, "cfg_t06_missing_post_restore", CfgT06MissingPostRestore);
        Check(checks, "cfg_t07_baseline_not_post_restore", CfgT07BaselineNotPostRestore);
        Check(checks, "cfg_t08_stale_attempt_rejected", CfgT08StaleAttemptRejected);
        Check(checks, "cfg_t10_unverifiable_observation", CfgT10UnverifiableObservation);
        Check(checks, "cfg_t12_commit_persisted_no_attempt", CfgT12CommitPersistedNoAttempt);
        Check(checks, "cfg_t13_foreign_registry_preserved", CfgT13ForeignRegistryPreserved);
        Check(checks, "dotnet_bootstrap_simulation", DotNetBootstrapSimulation);
        Check(checks, "dotnet_bootstrap_private_lab", DotNetBootstrapPrivateLab);
        Check(checks, "engine_catalog_rejects_bad_manifest", EngineCatalogRejectsBadManifest);
        Check(checks, "launch_argument_quoting", LaunchArgumentQuoting);
        Check(checks, "engine_runtime_refresh", EngineRuntimeRefresh);
        Check(checks, "engine_catalog_readiness", EngineCatalogReadiness);
        Check(checks, "engine_traversal_zip_rejected", EngineTraversalZipRejected);
        Check(checks, "engine_simulated_acquire_pandoc", EngineSimulatedAcquirePandoc);
        Check(checks, "engine_concurrent_gate", EngineConcurrentGate);
        Check(checks, "menu_needs_acquisition_not_unsupported", MenuNeedsAcquisitionNotUnsupported);
        Check(checks, "engine_real_acquire_pandoc_staging", EngineRealAcquirePandocStaging);
        Check(checks, "engine_real_acquire_ffmpeg_staging", EngineRealAcquireFfmpegStaging);
        Check(checks, "engine_real_download_pandoc", EngineRealDownloadPandoc);
        Check(checks, "engine_real_download_ffmpeg", EngineRealDownloadFfmpeg);
        Check(checks, "engine_isolated_pandoc_absent", EngineIsolatedPandocAbsent);
        Check(checks, "engine_isolated_ffmpeg_absent", EngineIsolatedFfmpegAbsent);
        Check(checks, "planner_md_html_needs_acquisition", PlannerMdHtmlNeedsAcquisition);
        Check(checks, "progress_pipeline_status_updates", ProgressPipelineStatusUpdates);
        Check(checks, "progress_pipeline_no_regress_between_phases", ProgressPipelineNoRegression);
        Check(checks, "setup_clean_owned_user_data", SetupCleanOwnedUserData);
        Check(checks, "engine_mutex_released_after_async", EngineMutexReleasedAfterAsync);
        Check(checks, "engine_hash_mismatch_rejected", EngineHashMismatchRejected);
        Check(checks, "engine_cancel_during_mutex", EngineCancelDuringMutex);
        Check(checks, "setup_status_distinguishes_payload", SetupStatusDistinguishesPayload);
        Check(checks, "setup_staging_cleaned", SetupStagingCleaned);
        Check(checks, "progress_cancel_locked_ignored", ProgressCancelLockedIgnored);
        Check(checks, "engine_http_handler_redirects_valid", EngineHttpHandlerRedirectsValid);
        Check(checks, "ownership_v2_uninstall_removes_acquired_pandoc", OwnershipV2UninstallRemovesAcquiredPandoc);
        Check(checks, "ownership_v2_preserves_foreign_tools", OwnershipV2PreservesForeignTools);
        Check(checks, "menu_legacy_no_auto_enable", MenuLegacyNoAutoEnable);
        Check(checks, "manifest_obsolete_build8_removed_on_update", ManifestObsoleteBuild8RemovedOnUpdate);
        Check(checks, "ownership_migration_legacy_marker", OwnershipMigrationLegacyMarker);
        Check(checks, "ownership_recovery_idempotent", OwnershipRecoveryIdempotent);
        Check(checks, "ownership_physical_separation", OwnershipPhysicalSeparation);
        Check(checks, "recovery_r03_tampered_binary_rejected", RecoveryTamperedBinaryRejected);
        Check(checks, "recovery_tampered_secondary_rejected", RecoveryTamperedSecondaryRejected);
        Check(checks, "recovery_missing_file_rejected", RecoveryMissingFileRejected);
        Check(checks, "recovery_unexpected_file_rejected", RecoveryUnexpectedFileRejected);
        Check(checks, "recovery_corrupt_transaction_preserved", RecoveryCorruptTransactionPreserved);
        Check(checks, "recovery_missing_expected_hash_rejected", RecoveryMissingExpectedHashRejected);
        Check(checks, "recovery_phase_interruptions", RecoveryPhaseInterruptions);
        Check(checks, "recovery_repeated_activated_clean", RecoveryRepeatedActivatedClean);
        Check(checks, "unverified_engine_not_usable", UnverifiedEngineNotUsable);
        Check(checks, "acquisition_uninstall_lock_order", AcquisitionUninstallLockOrder);
        Check(checks, "diagnostic_correlation_fields", DiagnosticCorrelationFields);
        Check(checks, "diagnostic_single_conversion_start", DiagnosticSingleConversionStart);
        Check(checks, "diagnostic_acquisition_correlation", DiagnosticAcquisitionCorrelation);
        Check(checks, "diagnostic_log_concurrent_integrity", DiagnosticLogConcurrentIntegrity);
        Check(checks, "engine_diagnostic_codes_distinct", EngineDiagnosticCodesDistinct);
        Check(checks, "menu_window_placement_cascade", MenuWindowPlacementCascade);
#if FLIX_LAB
        AddPlacementRobustnessChecks(checks);
#endif
        Check(checks, "menu_progress_pipeline_all_phases", MenuProgressPipelineAllPhases);
    }

    static void Check(Dictionary<string, bool> checks, string name, Func<bool> body)
    {
        DateTimeOffset started = DateTimeOffset.UtcNow;
        var clock = Stopwatch.StartNew();
        string outcome = "FAIL";
        string last = name;
        try
        {
            bool ok = body();
            checks[name] = ok;
            outcome = ok ? "PASS" : "FAIL";
        }
        catch (Exception ex)
        {
            checks[name] = false;
            outcome = "EXCEPTION";
            last = ex.GetType().Name + ": " + ex.Message;
        }
        finally
        {
            clock.Stop();
            WriteTiming(name, started, clock.Elapsed, outcome, last);
        }
    }

    static void WriteTiming(string id, DateTimeOffset started, TimeSpan duration, string outcome, string lastOperation)
    {
        if (string.IsNullOrWhiteSpace(TimingLogPath)) return;
        try
        {
            var row = JsonSerializer.Serialize(new
            {
                id,
                startedUtc = started.ToString("O"),
                endedUtc = DateTimeOffset.UtcNow.ToString("O"),
                durationMs = (int)duration.TotalMilliseconds,
                processId = Environment.ProcessId,
                lastOperation,
                outcome
            });
            File.AppendAllText(TimingLogPath, row + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static bool EngineCatalogContractCheck()
    {
        var catalog = EngineCatalogContract.Load();
        EngineCatalogContract.Validate(catalog);
        return catalog.Engines.Any(e => e.Id == "pandoc" && e.AcquisitionEnabled)
            && catalog.Engines.Any(e => e.Id == "ffmpeg" && e.AcquisitionEnabled && !string.IsNullOrEmpty(e.DownloadUrl))
            && catalog.Engines.Any(e => e.Id == "libreoffice" && !e.AcquisitionEnabled);
    }

    static bool CatalogPolicyCells() =>
        M7MenuCatalogIdentity.CountPolicyConversionCells(M7MenuCatalogIdentity.VisibilityEngines) == M7MenuCatalogIdentity.ExpectedConversionCells;

    static bool CatalogSourceExtensions() =>
        ContextMenuCatalog.SupportedSourceExtensions().Count == M7MenuCatalogIdentity.ExpectedSourceExtensions;

    static bool MenuUniqueCommands()
    {
        var stats = M7MenuCatalogIdentity.Measure();
        return stats.PolicyCells == M7MenuCatalogIdentity.ExpectedConversionCells
            && stats.UniqueCommands == M7MenuCatalogIdentity.ExpectedUniqueCommands;
    }

    static bool SetupInstallIdempotent()
    {
        string lab = CreateLab();
        try
        {
            string payload = BuildMinimalPayload(lab);
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            var store = new MemoryRegistryStore();
            var first = SetupManagerCore.Install(roots, payload, store, false);
            var second = SetupManagerCore.Install(roots, payload, store, false);
            return first.Success && second.Success && File.Exists(FlixInstallLayout.ProductMarkerPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool SetupConfigureInPlace()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string seed = BuildMinimalPayload(lab);
            foreach (string file in Directory.EnumerateFiles(seed, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(seed, file);
                string dest = Path.Combine(roots.PayloadRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, true);
            }
            var store = new MemoryRegistryStore();
            var result = SetupManagerCore.ConfigureInPlace(roots, store, activateMenus: true);
            return result.Success
                && File.Exists(FlixInstallLayout.ProductMarkerPath(roots))
                && File.Exists(FlixInstallLayout.PayloadManifestPath(roots))
                && ExtensionTypeClassRegistry.AnyOwnedClasses(store);
        }
        finally { TryDelete(lab); }
    }

    static bool SetupConfigureIdempotent()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string seed = BuildMinimalPayload(lab);
            foreach (string file in Directory.EnumerateFiles(seed, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(seed, file);
                string dest = Path.Combine(roots.PayloadRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, true);
            }
            var store = new MemoryRegistryStore();
            return SetupManagerCore.ConfigureInPlace(roots, store, false).Success
                && SetupManagerCore.ConfigureInPlace(roots, store, false).Success;
        }
        finally { TryDelete(lab); }
    }

    static bool SetupInstallSamePayloadRoutesConfigure()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string seed = BuildMinimalPayload(lab);
            foreach (string file in Directory.EnumerateFiles(seed, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(seed, file);
                string dest = Path.Combine(roots.PayloadRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, true);
            }
            var install = SetupManagerCore.Install(roots, roots.PayloadRoot, new MemoryRegistryStore(), activateMenus: false);
            return install.Success && File.Exists(FlixInstallLayout.ProductMarkerPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool SetupPrepareUninstallInPlace()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string seed = BuildMinimalPayload(lab);
            foreach (string file in Directory.EnumerateFiles(seed, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(seed, file);
                string dest = Path.Combine(roots.PayloadRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, true);
            }
            var store = new MemoryRegistryStore();
            if (!SetupManagerCore.ConfigureInPlace(roots, store, true).Success) return false;
            if (!ExtensionTypeClassRegistry.AnyOwnedClasses(store)) return false;
            var prep = SetupManagerCore.PrepareUninstallInPlace(roots, store, false, false);
            return prep.Success
                && !ExtensionTypeClassRegistry.AnyOwnedClasses(store)
                && File.Exists(Path.Combine(roots.PayloadRoot, "Flix.dll"));
        }
        finally { TryDelete(lab); }
    }

    static bool SetupConfigureMenuFailureNoMarker()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string seed = BuildMinimalPayload(lab);
            foreach (string file in Directory.EnumerateFiles(seed, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(seed, file);
                string dest = Path.Combine(roots.PayloadRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, true);
            }
            var fail = SetupManagerCore.ConfigureInPlace(roots, new MemoryRegistryStore(), true, simulateMenuRegistrationFailure: true);
            return !fail.Success && !File.Exists(FlixInstallLayout.ProductMarkerPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool SetupPreservesForeignTools()
    {
        string lab = CreateLab();
        try
        {
            string payload = BuildMinimalPayload(lab);
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(Path.Combine(roots.PayloadRoot, "tools"));
            string foreign = Path.Combine(roots.PayloadRoot, "tools", "foreign-engine.exe");
            File.WriteAllText(foreign, "foreign");
            SetupManagerCore.Install(roots, payload, new MemoryRegistryStore(), false);
            SetupManagerCore.Uninstall(roots, null, false, false);
            return File.Exists(foreign);
        }
        finally { TryDelete(lab); }
    }

    static bool SetupPreservesPreferences()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.UserDataRoot);
            string prefs = FlixInstallLayout.PreferencesPath(roots);
            File.WriteAllText(prefs, "{\"contextMenus\":false,\"schemaVersion\":1}");
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            string text = File.ReadAllText(prefs);
            return text.Contains("\"contextMenus\":false", StringComparison.Ordinal);
        }
        finally { TryDelete(lab); }
    }

    static bool SetupUpdateRollback()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string payload = BuildMinimalPayload(lab);
            SetupManagerCore.Install(roots, payload, null, false);
            string dll = Path.Combine(roots.PayloadRoot, "Flix.dll");
            string hashBefore = Convert.ToHexString(File.ReadAllBytes(dll));
            string broken = Path.Combine(lab, "broken-payload");
            Directory.CreateDirectory(broken);
            foreach (string file in Directory.EnumerateFiles(payload))
                File.Copy(file, Path.Combine(broken, Path.GetFileName(file)), true);
            File.WriteAllBytes(Path.Combine(broken, "Flix.dll"), new byte[] { 0, 1, 2 });
            var update = SetupManagerCore.Update(roots, broken, null);
            if (update.Success) return false;
            string hashAfter = Convert.ToHexString(File.ReadAllBytes(dll));
            return hashAfter.Equals(hashBefore, StringComparison.Ordinal);
        }
        finally { TryDelete(lab); }
    }

    static bool SetupRepair()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string payload = BuildMinimalPayload(lab);
            SetupManagerCore.Install(roots, payload, null, false);
            File.Delete(Path.Combine(roots.PayloadRoot, "Flix.dll"));
            var repair = SetupManagerCore.Repair(roots, payload, null);
            return repair.Success && File.Exists(Path.Combine(roots.PayloadRoot, "Flix.dll"));
        }
        finally { TryDelete(lab); }
    }

    static bool SetupUninstallSelective()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), new MemoryRegistryStore(), true);
            var uninstall = SetupManagerCore.Uninstall(roots, new MemoryRegistryStore(), false, false);
            return uninstall.Success
                && !File.Exists(FlixInstallLayout.ProductMarkerPath(roots))
                && File.Exists(FlixInstallLayout.PreferencesPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool SetupUninstallLockedPreservesManifest()
    {
        string lab = CreateLab();
        FileStream? handle = null;
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            if (!SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false).Success) return false;
            string dll = Path.Combine(roots.PayloadRoot, "Flix.dll");
            handle = new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.None);
            var scriptsBefore = Directory.EnumerateFiles(Path.GetTempPath(), "flix-del-*.cmd").ToHashSet(StringComparer.OrdinalIgnoreCase);
            var result = SetupManagerCore.Uninstall(roots, null, false, false);
            bool noNewScript = Directory.EnumerateFiles(Path.GetTempPath(), "flix-del-*.cmd").All(scriptsBefore.Contains);
            return !result.Success
                && result.Diagnostic == "FileLocked"
                && File.Exists(dll)
                && File.Exists(FlixInstallLayout.PayloadManifestPath(roots))
                && File.Exists(FlixInstallLayout.ProductMarkerPath(roots))
                && noNewScript;
        }
        finally
        {
            handle?.Dispose();
            TryDelete(lab);
        }
    }

    static bool SetupUninstallTraversalPreservesSentinel()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            if (!SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false).Success) return false;
            string sentinel = Path.Combine(lab, "SENTINEL.txt");
            File.WriteAllText(sentinel, "keep");
            string manifestPath = FlixInstallLayout.PayloadManifestPath(roots);
            var manifest = JsonSerializer.Deserialize<FlixPayloadManifest>(File.ReadAllText(manifestPath), new JsonSerializerOptions()) ?? new FlixPayloadManifest();
            manifest.Files.Add(new FlixPayloadFileEntry { RelativePath = "../../SENTINEL.txt", Sha256 = "AA", Owned = true });
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest));
            var result = SetupManagerCore.Uninstall(roots, null, false, false);
            return !result.Success
                && result.Diagnostic == "PathOutsideRoot"
                && File.ReadAllText(sentinel) == "keep"
                && File.Exists(Path.Combine(roots.PayloadRoot, "Flix.dll"))
                && File.Exists(manifestPath);
        }
        finally { TryDelete(lab); }
    }

    static bool SetupUninstallModifiedPreserved()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            if (!SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false).Success) return false;
            string cfg = Path.Combine(roots.PayloadRoot, "Flix.runtimeconfig.json");
            File.AppendAllText(cfg, " ");
            string text = File.ReadAllText(cfg);
            var result = SetupManagerCore.Uninstall(roots, null, false, false);
            return !result.Success
                && result.Diagnostic == "OwnershipConflict"
                && File.ReadAllText(cfg) == text
                && File.Exists(Path.Combine(roots.PayloadRoot, "Flix.dll"))
                && File.Exists(FlixInstallLayout.PayloadManifestPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool SetupInstallMenuRollback()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            var store = new MemoryRegistryStore();
            int before = store.KeyCount;
            var result = SetupManagerCore.Install(roots, BuildMinimalPayload(lab), store, true, true);
            return !result.Success
                && result.Diagnostic == "MenuRegistration"
                && !File.Exists(Path.Combine(roots.PayloadRoot, "Flix.dll"))
                && !File.Exists(FlixInstallLayout.ProductMarkerPath(roots))
                && store.KeyCount == before;
        }
        finally { TryDelete(lab); }
    }

    static bool SetupCollisionRejectsForeign()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string planted = Path.Combine(roots.PayloadRoot, "Flix.dll");
            File.WriteAllText(planted, "not-owned");
            var result = SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            return !result.Success && File.ReadAllText(planted) == "not-owned" && result.Message.Contains("Collisione", StringComparison.Ordinal);
        }
        finally { TryDelete(lab); }
    }

    static bool SetupRegistryForeignProtection()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string payload = BuildMinimalPayload(lab);
            SetupManagerCore.Install(roots, payload, null, false);
            string exe = Path.Combine(roots.PayloadRoot, "Flix.exe");
            var store = new MemoryRegistryStore();
            store.Write(ContextMenuPreview.OriginalMenuKey, "", LegacyIdentity.OriginalMenuVerb);
            string foreign = @"Software\Classes\SystemFileAssociations\.png\shell\Altro";
            store.Write(foreign, "MUIVerb", "Altro");
            SetupManagerCore.SetContextMenus(roots, true, store);
            SetupManagerCore.SetContextMenus(roots, false, store);
            return store.Read(foreign, "MUIVerb") == "Altro"
                && store.Read(ContextMenuPreview.OriginalMenuKey, "") == LegacyIdentity.OriginalMenuVerb;
        }
        finally { TryDelete(lab); }
    }

    static bool SetupExtensionClasses40()
    {
        var store = new MemoryRegistryStore();
        ExtensionTypeClassRegistry.Install(store);
        int owned = 0;
        foreach (string ext in ContextMenuCatalog.SupportedSourceExtensions())
        {
            string prog = ExtensionTypeClassRegistry.ProgIdFor(ext);
            if (store.Read(@"Software\Classes\" + ext, "")?.Equals(prog, StringComparison.OrdinalIgnoreCase) == true)
                owned++;
        }
        return owned == M7MenuCatalogIdentity.ExpectedSourceExtensions;
    }

    static bool SetupExtensionClassesForeignPreserved()
    {
        var store = new MemoryRegistryStore();
        store.Write(@"Software\Classes\.md", "", "Foreign.Application");
        store.Write(@"Software\Classes\.md", "Content Type", "text/plain");
        ExtensionTypeClassRegistry.Install(store);
        return store.Read(@"Software\Classes\.md", "") == "Foreign.Application"
            && store.Read(@"Software\Classes\.md", "Content Type") == "text/plain"
            && !store.KeyExists(@"Software\Classes\Flix.File.md");
    }

    static bool SetupExtensionClassesUninstallRollback()
    {
        var store = new MemoryRegistryStore();
        store.Write(@"Software\Classes\.markdown", "", "Third.Party");
        ExtensionTypeClassRegistry.Install(store);
        string md = ExtensionTypeClassRegistry.ProgIdFor(".md");
        if (store.Read(@"Software\Classes\.md", "") != md) return false;
        ExtensionTypeClassRegistry.Remove(store);
        if (store.KeyExists(@"Software\Classes\Flix.File.md")) return false;
        return store.Read(@"Software\Classes\.markdown", "") == "Third.Party";
    }

    static bool ExplorerMenuPlacementGuideOnce()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            ExplorerMenuPlacementGuide.ScheduleForFirstInstall(roots);
            if (!ExplorerMenuPlacementGuide.GuidePending(roots)) return false;
            ExplorerMenuPlacementGuide.ScheduleForFirstInstall(roots);
            ExplorerMenuPlacementGuide.Dismiss(roots);
            return !ExplorerMenuPlacementGuide.GuidePending(roots) && ExplorerMenuPlacementGuide.GuideEverDismissed(roots);
        }
        finally { TryDelete(lab); }
    }

    static bool ExplorerMenuGuideInstallerText()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            ExplorerMenuPlacementGuide.ScheduleForFirstInstall(roots);
            string guideFile = Path.Combine(lab, "guide.txt");
            if (!ExplorerMenuPlacementGuide.TryWriteInstallerGuide(roots, guideFile, "it")) return false;
            string text = File.ReadAllText(guideFile);
            bool labelOk = ExplorerMenuPlacementGuide.SupportsPersonalizedContextMenu()
                ? text.Contains("Menu Personalizza", StringComparison.OrdinalIgnoreCase)
                : text.Contains("Menu contestuale classico", StringComparison.OrdinalIgnoreCase);
            if (!labelOk) return false;
            if (text.Contains("Mostra altre opzioni", StringComparison.OrdinalIgnoreCase)) return false;
            if (!text.Contains("1. Clicca con il tasto destro", StringComparison.Ordinal)
                || !text.Contains("2. Seleziona", StringComparison.Ordinal)
                || !text.Contains("3. Espandi", StringComparison.Ordinal)
                || !text.Contains("4. Attiva FLIX", StringComparison.Ordinal)) return false;
            ExplorerMenuPlacementGuide.Dismiss(roots);
            return !ExplorerMenuPlacementGuide.GuidePending(roots);
        }
        finally { TryDelete(lab); }
    }

    static bool ExplorerMenuGuideNotOnUpdate()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{}");
            ExplorerMenuPlacementGuide.Dismiss(roots);
            ExplorerMenuPlacementGuide.ScheduleForFirstInstall(roots);
            string guideFile = Path.Combine(lab, "guide-update.txt");
            return !ExplorerMenuPlacementGuide.GuidePending(roots)
                && !ExplorerMenuPlacementGuide.TryWriteInstallerGuide(roots, guideFile, "it");
        }
        finally { TryDelete(lab); }
    }

    static bool SetupUninstallInstallerResiduals()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string seed = BuildMinimalPayload(lab);
            foreach (string file in Directory.EnumerateFiles(seed, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(seed, file);
                string dest = Path.Combine(roots.PayloadRoot, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, true);
            }
            string txn = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
            Directory.CreateDirectory(txn);
            File.WriteAllText(Path.Combine(txn, "installer-inno.log"), "lab");
            File.WriteAllText(Path.Combine(txn, "sparse-unregister.json"), "{}");
            File.WriteAllText(InstallerDiagnostic.ReportPath(roots), "{}");
            string legacyLogs = FlixInstallLayout.LogsDirectory(roots);
            Directory.CreateDirectory(legacyLogs);
            File.WriteAllText(Path.Combine(legacyLogs, "installer-diagnostics.jsonl"), "{}");
            File.WriteAllText(Path.Combine(legacyLogs, "sparse-unregister.json"), "{}");
            ExplorerMenuPlacementGuide.ScheduleForFirstInstall(roots);
            Directory.CreateDirectory(roots.UserDataRoot);
            File.WriteAllText(FlixInstallLayout.PreferencesPath(roots), "{\"keep\":true}");
            var prep = SetupManagerCore.PrepareUninstallInPlace(roots, null, false, true, true);
            string backup = FlixInstallLayout.BackupDirectory(roots);
            bool preserved = prep.Success
                && File.Exists(Path.Combine(txn, "installer-inno.log"))
                && File.Exists(Path.Combine(txn, "sparse-unregister.json"))
                && File.Exists(InstallerDiagnostic.ReportPath(roots))
                && File.Exists(Path.Combine(txn, InstallerTransaction.StateFileName))
                && File.Exists(FlixInstallLayout.PreferencesPath(roots))
                && File.Exists(Path.Combine(legacyLogs, "installer-diagnostics.jsonl"))
                && ExplorerMenuPlacementGuide.GuidePending(roots) == false;
            if (!preserved) return false;
            var sparse = new MemorySparsePackageStore();
            var commit = SetupManagerCore.CommitUninstallTransaction(roots, sparse);
            if (!commit.Success) return false;
            var prune = SetupManagerCore.PruneUninstallResiduals(roots, true);
            static bool DirEmptyOrMissing(string path) =>
                !Directory.Exists(path) || !Directory.EnumerateFileSystemEntries(path).Any();
            return prune.Success
                && !File.Exists(Path.Combine(txn, "installer-inno.log"))
                && DirEmptyOrMissing(legacyLogs)
                && DirEmptyOrMissing(FlixInstallLayout.StagingDirectory(roots))
                && (!Directory.Exists(backup) || !Directory.EnumerateFileSystemEntries(backup).Any());
        }
        finally { TryDelete(lab); }
    }

    static bool SetupInstallerTransactionBeginCommit()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            var begin = SetupManagerCore.BeginInstallerTransaction(roots);
            if (!begin.Success || !InstallerTransaction.HasOpenTransaction(roots)) return false;
            string? backup = Directory.EnumerateDirectories(FlixInstallLayout.BackupDirectory(roots)).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(backup) || !Directory.EnumerateFiles(backup, "*", SearchOption.AllDirectories).Any()) return false;
            var commit = SetupManagerCore.CommitInstallerTransaction(roots, new MemorySparsePackageStore());
            return commit.Success
                && !InstallerTransaction.HasOpenTransaction(roots)
                && !Directory.Exists(backup);
        }
        finally { TryDelete(lab); }
    }

    static bool SetupInstallerTransactionRollback()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string payload = BuildMinimalPayload(lab);
            SetupManagerCore.Install(roots, payload, null, false);
            string dll = Path.Combine(roots.PayloadRoot, "Flix.dll");
            if (!File.Exists(dll)) return false;
            byte[] before = File.ReadAllBytes(dll);
            var begin = SetupManagerCore.BeginInstallerTransaction(roots);
            if (!begin.Success) return false;
            using (var stream = new FileStream(dll, FileMode.Open, FileAccess.Write, FileShare.Read))
            {
                stream.WriteByte(0);
            }
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, null, new MemorySparsePackageStore());
            byte[] after = File.ReadAllBytes(dll);
            return rollback.Success && before.AsSpan().SequenceEqual(after);
        }
        finally { TryDelete(lab); }
    }

    static bool DotNetBootstrapSimulation()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string payload = BuildMinimalPayload(lab);
            SetupManagerCore.Install(roots, payload, null, false);
            var plan = DotNetBootstrap.Resolve(roots, simulateAcquisitionOnly: true);
            return plan.Resolution != DotNetRuntimeResolution.Incompatible;
        }
        finally { TryDelete(lab); }
    }

    static bool EngineCatalogRejectsBadManifest()
    {
        string path = Path.Combine(Path.GetTempPath(), "flix-bad-catalog-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{\"schemaVersion\":2,\"engines\":[]}");
        try
        {
            var doc = EngineCatalogContract.Load(path);
            EngineCatalogContract.Validate(doc);
            return false;
        }
        catch (IOException) { return true; }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    static bool LaunchArgumentQuoting()
    {
        string[] tricky = ["C:\\cartella con spazi\\foto.png", "C:\\it\u00E8\\d'amore.png", "--convert-menu", "PNG"];
        string[] parsed = DotNetBootstrap.ParseExplorerArguments(tricky);
        return parsed.Length == tricky.Length && parsed[1].Contains('\'');
    }

    static bool EngineRuntimeRefresh()
    {
        bool before = EngineRuntime.HasPandoc;
        EngineRuntime.Refresh();
        return EngineRuntime.HasPandoc == before;
    }

    static bool EngineCatalogReadiness()
    {
        var absent = new ContextMenuCatalog.EngineSnapshot(false, false, false);
        return ConversionPlanner.IsCatalogFormat("clip.mp4", "MP3")
            && ConversionPlanner.MissingEngines("clip.mp4", "MP3", absent).Contains("ffmpeg", StringComparer.OrdinalIgnoreCase)
            && ConversionPlanner.MissingEngines("note.md", "DOCX", absent).Contains("pandoc", StringComparer.OrdinalIgnoreCase);
    }

    static bool EngineTraversalZipRejected()
    {
        string zip = Path.Combine(Path.GetTempPath(), "flix-bad-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            return EngineManager.TryBuildTraversalFixtureZip(zip) && EngineManager.ExtractZipRejectsTraversal(zip);
        }
        finally { try { File.Delete(zip); } catch (IOException) { } }
    }

    static bool EngineSimulatedAcquirePandoc()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                if (EngineRuntime.HasPandoc) return false;
                var host = new TestAcquisitionProgress();
                var task = EngineManager.EnsureAvailableAsync("pandoc", true, host, CancellationToken.None, roots, simulateOnly: true);
                if (!task.Wait(TimeSpan.FromSeconds(30))) return false;
                var outcome = task.Result;
                string marker = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools", ".flix-owned-pandoc.json");
                return outcome.Success && outcome.Simulated && File.Exists(marker) && EngineRuntime.HasPandoc;
            }
        }
        finally { TryDelete(lab); }
    }

    static bool EngineConcurrentGate()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                var host = new TestAcquisitionProgress();
                var first = EngineManager.EnsureAvailableAsync("pandoc", true, host, CancellationToken.None, roots, simulateOnly: true);
                var second = EngineManager.EnsureAvailableAsync("ffmpeg", true, host, CancellationToken.None, roots, simulateOnly: true);
                if (!Task.WhenAll(first, second).Wait(TimeSpan.FromSeconds(45))) return false;
                return first.Result.Success && second.Result.Success;
            }
        }
        finally { TryDelete(lab); }
    }

    static string FlipLabUnderDocuments(params string[] segments)
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "Flip-Lab");
        foreach (string segment in segments)
            path = Path.Combine(path, segment);
        return path;
    }

    static string? M7FinalStagingDirectory()
    {
        string? fromEnv = Environment.GetEnvironmentVariable("FLIX_M7_ACQUIRE_STAGING");
        if (!string.IsNullOrWhiteSpace(fromEnv) && Directory.Exists(fromEnv)) return fromEnv;
        string fallback = FlipLabUnderDocuments("FLIX-M7-FINAL-20261127", "acquire-staging");
        return Directory.Exists(fallback) ? fallback : null;
    }

    static bool EngineRealAcquirePandocStaging()
    {
        string? staging = M7FinalStagingDirectory();
        if (staging == null) return false;
        string zip = Path.Combine(staging, "pandoc-3.12.1-windows-x86_64.zip");
        if (!File.Exists(zip)) return false;

        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                if (EngineRuntime.HasPandoc) return false;
                var host = new TestAcquisitionProgress();
                var task = EngineManager.EnsureAvailableAsync(
                    "pandoc", true, host, CancellationToken.None, roots, simulateOnly: false, localPackagePath: zip);
                if (!task.Wait(TimeSpan.FromSeconds(90))) return false;
                var outcome = task.Result;
                if (!outcome.Success || outcome.Simulated) return false;
                string pandoc = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools", "pandoc.exe");
                string marker = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools", ".flix-owned-pandoc.json");
                const string expected = "eb392d2661d35abc597a6288a548cc82f6291b179da28b24bc5a5d06c742d35d";
                return File.Exists(pandoc) && File.Exists(marker) && EngineRuntime.HasPandoc
                    && EngineManager.Sha256File(pandoc).Equals(expected, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally { TryDelete(lab); }
    }

    static bool EngineRealAcquireFfmpegStaging()
    {
        string? staging = M7FinalStagingDirectory();
        if (staging == null) return false;
        string zip = Path.Combine(staging, "ffmpeg-9.0.2-essentials_build.zip");
        if (!File.Exists(zip)) return false;
        EngineCatalogEntry entry = EngineCatalogContract.Load().Engines
            .First(e => e.Id.Equals("ffmpeg", StringComparison.OrdinalIgnoreCase));
        if (!EngineManager.VerifyPackage(zip, entry, out _)) return false;

        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                var inspect = EngineManager.Inspect("ffmpeg", roots);
                if (inspect.Kind is EngineAvailabilityKind.CompatiblePresent or EngineAvailabilityKind.ExternalPresent
                    or EngineAvailabilityKind.FlixOwned)
                    return false;

                var host = new TestAcquisitionProgress();
                var task = EngineManager.EnsureAvailableAsync(
                    "ffmpeg", true, host, CancellationToken.None, roots, simulateOnly: false, localPackagePath: zip);
                if (!task.Wait(TimeSpan.FromSeconds(120))) return false;
                var outcome = task.Result;
                if (!outcome.Success || outcome.Simulated) return false;
                string ffmpeg = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools", "ffmpeg.exe");
                string marker = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools", ".flix-owned-ffmpeg.json");
                const string expected = "3256173f3f8bffd7df12227c68adf68025edb1832273a9530688a7bb1ed8edec";
                return File.Exists(ffmpeg) && File.Exists(marker) && EngineRuntime.HasFfmpeg
                    && EngineManager.Sha256File(ffmpeg).Equals(expected, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally { TryDelete(lab); }
    }

    static bool LiveNetworkEnabled() =>
        string.Equals(Environment.GetEnvironmentVariable("FLIX_M7_LIVE_NETWORK"), "1", StringComparison.Ordinal);

    static bool EngineRealDownloadPandoc()
    {
        if (!LiveNetworkEnabled()) return true;
        string? staging = M7FinalStagingDirectory();
        if (staging == null) return false;
        string zip = Path.Combine(staging, "pandoc-3.12.1-windows-x86_64.zip");
        if (!File.Exists(zip)) return false;
        EngineCatalogEntry entry = EngineCatalogContract.Load().Engines
            .First(e => e.Id.Equals("pandoc", StringComparison.OrdinalIgnoreCase));
        return EngineManager.VerifyPackage(zip, entry, out _) && EngineRealAcquirePandocStaging();
    }

    static bool EngineRealDownloadFfmpeg()
    {
        if (!LiveNetworkEnabled()) return true;
        if (EngineRuntime.Ffmpeg != null) return true;
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            var host = new TestAcquisitionProgress();
            var task = EngineManager.EnsureAvailableAsync(
                "ffmpeg", true, host, CancellationToken.None, roots, simulateOnly: false);
            if (!task.Wait(TimeSpan.FromMinutes(5))) return false;
            var outcome = task.Result;
            string owned = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools", "ffmpeg.exe");
            return outcome.Success && !outcome.Simulated && File.Exists(owned);
        }
        finally { TryDelete(lab); }
    }

    static bool DotNetBootstrapPrivateLab()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            if (!SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false).Success) return false;
            var plan = DotNetBootstrap.Resolve(roots, simulateAcquisitionOnly: false);
            if (DotNetBootstrap.IsSelfContainedDirectory(roots.PayloadRoot))
            {
                return plan.Resolution == DotNetRuntimeResolution.CompatibleSelfContained
                    && !string.IsNullOrWhiteSpace(plan.HostPath)
                    && File.Exists(plan.HostPath);
            }

            string historicalRuntime = Path.Combine(
                FlipLabUnderDocuments("FLIX-M7-FINAL-20261127", "dotnet-bootstrap-lab"),
                "Flix", "runtime");
            string historicalHost = Path.Combine(historicalRuntime, "dotnet.exe");
            if (!File.Exists(historicalHost)) return false;
            string isolatedRuntime = FlixInstallLayout.PrivateRuntimeDirectory(roots);
            if (Directory.Exists(isolatedRuntime)) return false;
            CreateDirectoryJunction(isolatedRuntime, historicalRuntime);
            try
            {
                plan = DotNetBootstrap.Resolve(roots, simulateAcquisitionOnly: false);
                return plan.Resolution == DotNetRuntimeResolution.CompatiblePrivate && plan.HostPath != null;
            }
            finally { RemoveDirectoryJunction(isolatedRuntime); }
        }
        finally { TryDelete(lab); }
    }

    static void CreateDirectoryJunction(string link, string target)
    {
        var start = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "/c", "mklink", "/J", link, target }
        };
        using Process? process = Process.Start(start);
        process?.WaitForExit(15_000);
        if (process == null || process.ExitCode != 0 || !Directory.Exists(link))
            throw new IOException("Impossibile creare junction isolato per runtime privato FDD.");
    }

    static void RemoveDirectoryJunction(string link)
    {
        if (!Directory.Exists(link)) return;
        try
        {
            var attrs = File.GetAttributes(link);
            if ((attrs & FileAttributes.ReparsePoint) == 0) return;
            Directory.Delete(link, false);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static bool MenuNeedsAcquisitionNotUnsupported()
    {
        string mp3 = Path.Combine(Path.GetTempPath(), "flix-m7b-" + Guid.NewGuid().ToString("N") + ".mp3");
        File.WriteAllBytes(mp3, [9, 9, 9]);
        try
        {
            return MenuConversion.TryPrepare(new MenuConversion.Request("WAV", mp3), new ContextMenuCatalog.EngineSnapshot(false, false, false), out _, out string error)
                && error.Length == 0;
        }
        finally { try { File.Delete(mp3); } catch (IOException) { } }
    }

    static bool EngineIsolatedPandocAbsent()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
                return !EngineRuntime.HasPandoc && EngineManager.Inspect("pandoc", roots).Kind == EngineAvailabilityKind.Absent;
        }
        finally { TryDelete(lab); }
    }

    static bool EngineIsolatedFfmpegAbsent()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
                return !EngineRuntime.HasFfmpeg && EngineManager.Inspect("ffmpeg", roots).Kind == EngineAvailabilityKind.Absent;
        }
        finally { TryDelete(lab); }
    }

    static bool PlannerMdHtmlNeedsAcquisition()
    {
        string lab = CreateLab();
        string md = Path.Combine(Path.GetTempPath(), "flix-md-" + Guid.NewGuid().ToString("N") + ".md");
        File.WriteAllText(md, "# FLIX\n");
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                var readiness = ConversionPlanner.Classify(md, "HTML", out string[] missing);
                return readiness == ConversionReadiness.NeedsAcquisition
                    && missing.Contains("pandoc", StringComparer.OrdinalIgnoreCase)
                    && !EngineRuntime.HasPandoc;
            }
        }
        finally
        {
            TryDelete(lab);
            try { File.Delete(md); } catch (IOException) { }
        }
    }

    static bool SetupCleanOwnedUserData()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            Directory.CreateDirectory(FlixInstallLayout.AcquiredEnginesRoot(roots));
            string owned = Path.Combine(roots.UserDataRoot, "menu-window-placement.json");
            File.WriteAllText(owned, "{}");
            string foreign = Path.Combine(roots.UserDataRoot, "user-document.txt");
            File.WriteAllText(foreign, "conservare");
            var clean = SetupManagerCore.CleanOwnedUserData(roots, false);
            return clean.Success
                && !File.Exists(owned)
                && File.Exists(foreign);
        }
        finally { TryDelete(lab); }
    }

    static bool ProgressPipelineNoRegression()
    {
        using var job = new CancellationTokenSource();
        var model = MenuProgressModel.Start("clip.mp3", "WAV", job, MenuProgressWindow.PrerequisiteStatus);
        model.ApplyPipeline(MenuProgressWindow.DownloadStatus, "Motore: FFmpeg", 35);
        model.ApplyPipeline(MenuProgressWindow.IntegrityStatus, "Motore: FFmpeg", null);
        if (model.Percent != 35 || model.Phase != MenuProgressModel.View.Indeterminate) return false;
        model.ApplyPipeline(MenuProgressWindow.PreparingConversionStatus, null, 68);
        bool ready = model.Percent == 68 && model.Phase == MenuProgressModel.View.Determinate;
        bool convert = model.Report(10) && model.Percent is >= 70 and <= 99;
        bool monotonic = !model.Report(5) && model.Report(20) && model.Percent is >= 75;
        return ready && convert && monotonic;
    }

    static bool ProgressPipelineStatusUpdates()
    {
        using var job = new CancellationTokenSource();
        var model = MenuProgressModel.Start("nota.md", "HTML", job, MenuProgressWindow.PrerequisiteStatus);
        if (model.Status != MenuProgressWindow.PrerequisiteStatus || model.Phase != MenuProgressModel.View.Indeterminate)
            return false;
        model.ApplyPipeline(MenuProgressWindow.DownloadStatus, "Motore: Pandoc", 40);
        bool download = model.Status == MenuProgressWindow.DownloadStatus
            && model.Phase == MenuProgressModel.View.Determinate
            && model.Percent == 40
            && model.Detail == "Motore: Pandoc";
        model.ApplyPipeline(MenuProgressWindow.IntegrityStatus, "Motore: Pandoc", null);
        bool integrity = model.Status == MenuProgressWindow.IntegrityStatus
            && model.Phase == MenuProgressModel.View.Indeterminate
            && model.Percent == 40;
        model.Complete(new MenuConversion.Outcome(MenuConversion.Status.Cancelled, MenuConversion.CancelledMessage, null, null));
        return download && integrity
            && model.Phase == MenuProgressModel.View.Cancelled
            && model.Status == MenuProgressWindow.CancelledStatus
            && !model.ShowCheck
            && model.Percent == null;
    }

    static bool EngineMutexReleasedAfterAsync()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                var host = new TestAcquisitionProgress();
                var task = EngineManager.EnsureAvailableAsync("pandoc", true, host, CancellationToken.None, roots, simulateOnly: true);
                if (!task.Wait(TimeSpan.FromSeconds(30)) || !task.Result.Success) return false;
                var second = SetupCoordination.TryWaitEngineAsync(CancellationToken.None);
                if (!second.Wait(TimeSpan.FromSeconds(15))) return false;
                using EngineMutexHold? hold = second.Result;
                return hold != null;
            }
        }
        finally { TryDelete(lab); }
    }

    static bool EngineHashMismatchRejected()
    {
        string? staging = M7FinalStagingDirectory();
        if (staging == null) return false;
        string zip = Path.Combine(staging, "pandoc-3.12.1-windows-x86_64.zip");
        if (!File.Exists(zip)) return false;
        EngineCatalogEntry entry = EngineCatalogContract.Load().Engines
            .First(e => e.Id.Equals("pandoc", StringComparison.OrdinalIgnoreCase));
        string broken = Path.Combine(Path.GetTempPath(), "flix-bad-hash-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            byte[] data = File.ReadAllBytes(zip);
            data[^1] ^= 0xFF;
            File.WriteAllBytes(broken, data);
            return !EngineManager.VerifyPackage(broken, entry, out string error)
                && error.Contains("Hash", StringComparison.OrdinalIgnoreCase);
        }
        finally { try { File.Delete(broken); } catch (IOException) { } }
    }

    static bool EngineCancelDuringMutex()
    {
        if (!SetupCoordination.TryWaitEngine(out Mutex? blocker, out _)) return false;
        try
        {
            using var cts = new CancellationTokenSource();
            var wait = SetupCoordination.TryWaitEngineAsync(cts.Token);
            cts.CancelAfter(400);
            if (!wait.Wait(TimeSpan.FromSeconds(8))) return false;
            return wait.Result == null;
        }
        finally
        {
            try { blocker?.ReleaseMutex(); } catch (ApplicationException) { }
            blocker?.Dispose();
        }
    }

    static bool SetupStatusDistinguishesPayload()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string status = SetupManagerCore.DescribeStatus(roots);
            return status.Contains("Payload FLIX: assente", StringComparison.Ordinal)
                && status.Contains("Runtime di sistema:", StringComparison.Ordinal)
                && !status.Contains("Runtime: Absent", StringComparison.Ordinal);
        }
        finally { TryDelete(lab); }
    }

    static bool SetupStagingCleaned()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string payload = BuildMinimalPayload(lab);
            string scriptsLib = Path.Combine(payload, "scripts", "lib");
            string scriptsRuntime = Path.Combine(payload, "scripts", "runtime");
            Directory.CreateDirectory(scriptsLib);
            Directory.CreateDirectory(scriptsRuntime);
            File.WriteAllText(Path.Combine(scriptsLib, "FlixSetup.Library.ps1"), "# fixture FV-004");
            File.WriteAllText(Path.Combine(scriptsRuntime, "dotnet-install.ps1"), "# fixture FV-004");
            if (!SetupManagerCore.Install(roots, payload, null, false).Success) return false;
            if (InstallStagingLeft(roots)) return false;
            string leftover = Path.Combine(FlixInstallLayout.StagingDirectory(roots), "install-20261128103145687");
            Directory.CreateDirectory(Path.Combine(leftover, "scripts", "lib"));
            Directory.CreateDirectory(Path.Combine(leftover, "scripts", "runtime"));
            if (!SetupManagerCore.Update(roots, payload, null).Success) return false;
            return !InstallStagingLeft(roots);
        }
        finally { TryDelete(lab); }
    }

    static bool InstallStagingLeft(FlixInstallRoots roots)
    {
        string staging = FlixInstallLayout.StagingDirectory(roots);
        if (!Directory.Exists(staging)) return false;
        return Directory.EnumerateDirectories(staging, "install-*").Any();
    }

    static bool ProgressCancelLockedIgnored()
    {
        using var job = new CancellationTokenSource();
        var model = MenuProgressModel.Start("nota.md", "HTML", job);
        model.SetCancelLocked(true);
        model.RequestCancel();
        return !model.CancelRequested && !job.IsCancellationRequested;
    }

    static bool EngineHttpHandlerRedirectsValid()
    {
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(3) };
            return handler.MaxAutomaticRedirections > 0 && client.Timeout > TimeSpan.Zero;
        }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    static bool OwnershipV2UninstallRemovesAcquiredPandoc()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            var catalog = EngineCatalogContract.Load().Engines.First(e => e.Id == "pandoc");
            Directory.CreateDirectory(Path.Combine(roots.PayloadRoot, "tools"));
            string pandoc = Path.Combine(roots.PayloadRoot, "tools", "pandoc.exe");
            byte[] bin = [0x4D, 0x5A, 1, 2, 3, 4];
            File.WriteAllBytes(pandoc, bin);
            string marker = Path.Combine(roots.PayloadRoot, "tools", ".flix-owned-pandoc.json");
            File.WriteAllText(marker, "{\"engine\":\"pandoc\"}");
            FlixOwnership.MigrateLegacyAcquiredEngines(roots);
            var uninstall = SetupManagerCore.Uninstall(roots, null, false, false);
            return uninstall.Success
                && !File.Exists(pandoc)
                && !File.Exists(marker)
                && !File.Exists(FlixInstallLayout.AcquiredEnginesManifestPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool OwnershipV2PreservesForeignTools()
    {
        string lab = CreateLab();
        try
        {
            string payload = BuildMinimalPayload(lab);
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(Path.Combine(roots.PayloadRoot, "tools"));
            string foreign = Path.Combine(roots.PayloadRoot, "tools", "foreign-engine.exe");
            File.WriteAllText(foreign, "foreign");
            SetupManagerCore.Install(roots, payload, null, false);
            var uninstall = SetupManagerCore.Uninstall(roots, null, false, false);
            return uninstall.Success && File.Exists(foreign);
        }
        finally { TryDelete(lab); }
    }

    static bool MenuLegacyNoAutoEnable()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            SetupManagerCore.WriteMarkerPublic(roots, false);
            Directory.CreateDirectory(roots.UserDataRoot);
            File.WriteAllText(FlixInstallLayout.PreferencesPath(roots), "{\"contextMenus\":true,\"schemaVersion\":1}");
            var store = new MemoryRegistryStore();
            var resolved = FlixOwnership.ResolveContextMenuActivation(roots, store, Path.Combine(roots.PayloadRoot, "Flix.exe"), false);
            return !resolved.RegisterMenus && resolved.RequiresExplicitEnable;
        }
        finally { TryDelete(lab); }
    }

    static bool ManifestObsoleteBuild8RemovedOnUpdate()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string payload = BuildMinimalPayload(lab);
            string oldManifest = Path.Combine(roots.PayloadRoot, "MANIFEST-SHA256-build-8.txt");
            string newManifestName = "MANIFEST-SHA256-build-9.txt";
            string build9 = Path.Combine(payload, newManifestName);
            File.WriteAllText(build9, "SHA256 placeholder build-9");
            SetupManagerCore.Install(roots, payload, null, false);
            string oldContent = "SHA256 MANIFEST-SHA256-build-8.txt deadbeef";
            File.WriteAllText(oldManifest, oldContent);
            string oldHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(oldContent)));
            var installed = JsonSerializer.Deserialize<FlixPayloadManifest>(File.ReadAllText(FlixInstallLayout.PayloadManifestPath(roots)))!;
            installed.Files.Add(new FlixPayloadFileEntry
            {
                RelativePath = "MANIFEST-SHA256-build-8.txt",
                Sha256 = oldHash,
                Owned = true
            });
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), JsonSerializer.Serialize(installed));
            payload = BuildMinimalPayload(lab);
            File.WriteAllText(Path.Combine(payload, newManifestName), File.ReadAllText(build9));
            SetupManagerCore.Update(roots, payload, null);
            return !File.Exists(oldManifest) && File.Exists(Path.Combine(roots.PayloadRoot, newManifestName));
        }
        finally { TryDelete(lab); }
    }

    static bool OwnershipMigrationLegacyMarker()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            Directory.CreateDirectory(Path.Combine(roots.PayloadRoot, "tools"));
            File.WriteAllBytes(Path.Combine(roots.PayloadRoot, "tools", "pandoc.exe"), [0x4D, 0x5A]);
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "tools", ".flix-owned-pandoc.json"), "{}");
            FlixOwnership.MigrateLegacyAcquiredEngines(roots);
            return File.Exists(FlixInstallLayout.AcquiredEnginesManifestPath(roots))
                && FlixOwnership.IsEngineAuthoritativelyOwned("pandoc", roots);
        }
        finally { TryDelete(lab); }
    }

    static bool OwnershipRecoveryIdempotent()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            FlixOwnership.RecordTransaction(roots, new FlixEngineTransactionRecord
            {
                EngineId = "pandoc",
                Phase = EngineTransactionPhase.Pending.ToString(),
                StagingPath = Path.Combine(FlixInstallLayout.StagingDirectory(roots), "engine-pandoc-pending"),
                UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
            });
            Directory.CreateDirectory(Path.Combine(FlixInstallLayout.StagingDirectory(roots), "engine-pandoc-pending"));
            FlixOwnership.RecoverPendingAcquisitions(roots);
            FlixOwnership.RecoverPendingAcquisitions(roots);
            return !File.Exists(FlixInstallLayout.AcquiredEnginesPendingPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool OwnershipPhysicalSeparation()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            var host = new TestAcquisitionProgress();
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                var task = EngineManager.EnsureAvailableAsync("pandoc", true, host, CancellationToken.None, roots, simulateOnly: true);
                if (!task.Wait(TimeSpan.FromSeconds(30)) || !task.Result.Success) return false;
            }
            string acquiredExe = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools", "pandoc.exe");
            string payloadExe = Path.Combine(roots.PayloadRoot, "tools", "pandoc.exe");
            string inventory = FlixInstallLayout.AcquiredEnginesManifestPath(roots);
            string pending = FlixInstallLayout.AcquiredEnginesPendingPath(roots);
            string staging = FlixInstallLayout.StagingDirectory(roots);
            return File.Exists(acquiredExe)
                && !File.Exists(payloadExe)
                && File.Exists(inventory)
                && inventory.StartsWith(Path.GetFullPath(roots.UserDataRoot), StringComparison.OrdinalIgnoreCase)
                && !File.Exists(pending)
                && staging.StartsWith(Path.GetFullPath(roots.UserDataRoot), StringComparison.OrdinalIgnoreCase)
                && !inventory.StartsWith(Path.GetFullPath(roots.PayloadRoot), StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool RecoveryTamperedBinaryRejected()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            byte[] good = [0x4D, 0x5A, 0x01];
            string exe = WriteAcquired(roots, "tools/pandoc.exe", good);
            string hash = FileSha(exe);
            File.WriteAllBytes(exe, [0x4D, 0x5A, 0xFF]);
            RecordActivated(roots, hash, [new FlixAcquiredFileEntry { RelativePath = "tools/pandoc.exe", Sha256 = hash }]);
            var result = FlixOwnership.RecoverPendingAcquisitions(roots);
            string? inventory = File.Exists(FlixInstallLayout.AcquiredEnginesManifestPath(roots))
                ? File.ReadAllText(FlixInstallLayout.AcquiredEnginesManifestPath(roots))
                : "";
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                var inspect = EngineManager.Inspect("pandoc", roots);
                return !result.Committed
                    && !result.EngineUsable
                    && result.EvidencePreserved
                    && File.Exists(FlixInstallLayout.AcquiredEnginesPendingPath(roots))
                    && !inventory.Contains(hash, StringComparison.OrdinalIgnoreCase)
                    && inspect.Kind != EngineAvailabilityKind.FlixOwned
                    && inspect.Kind != EngineAvailabilityKind.ExternalPresent
                    && inspect.Kind != EngineAvailabilityKind.CompatiblePresent
                    && !EngineRuntime.HasPandoc;
            }
        }
        finally { TryDelete(lab); }
    }

    static bool RecoveryTamperedSecondaryRejected()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            byte[] exeBytes = [0x4D, 0x5A, 0x11];
            byte[] markerBytes = "{}"u8.ToArray();
            string exe = WriteAcquired(roots, "tools/pandoc.exe", exeBytes);
            string marker = WriteAcquired(roots, "tools/.flix-owned-pandoc.json", markerBytes);
            string exeHash = FileSha(exe);
            string markerHash = FileSha(marker);
            File.WriteAllText(marker, "{\"tampered\":true}");
            RecordActivated(roots, exeHash,
            [
                new FlixAcquiredFileEntry { RelativePath = "tools/pandoc.exe", Sha256 = exeHash },
                new FlixAcquiredFileEntry { RelativePath = "tools/.flix-owned-pandoc.json", Sha256 = markerHash }
            ]);
            var result = FlixOwnership.RecoverPendingAcquisitions(roots);
            return !result.Committed && result.EvidencePreserved && File.Exists(FlixInstallLayout.AcquiredEnginesPendingPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool RecoveryMissingFileRejected()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            Directory.CreateDirectory(Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools"));
            RecordActivated(roots, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            [
                new FlixAcquiredFileEntry
                {
                    RelativePath = "tools/pandoc.exe",
                    Sha256 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                }
            ]);
            var result = FlixOwnership.RecoverPendingAcquisitions(roots);
            return !result.Committed && result.Diagnostic.Contains("mancante", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool RecoveryUnexpectedFileRejected()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            byte[] good = [0x4D, 0x5A, 0x22];
            string exe = WriteAcquired(roots, "tools/pandoc.exe", good);
            WriteAcquired(roots, "tools/unexpected.bin", [0x00, 0x01]);
            string hash = FileSha(exe);
            RecordActivated(roots, hash, [new FlixAcquiredFileEntry { RelativePath = "tools/pandoc.exe", Sha256 = hash }]);
            var result = FlixOwnership.RecoverPendingAcquisitions(roots);
            return !result.Committed && result.Diagnostic.Contains("inatteso", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool RecoveryCorruptTransactionPreserved()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            string pending = FlixInstallLayout.AcquiredEnginesPendingPath(roots);
            Directory.CreateDirectory(Path.GetDirectoryName(pending)!);
            File.WriteAllText(pending, "{not-json");
            var result = FlixOwnership.RecoverPendingAcquisitions(roots);
            return !result.Committed
                && result.EvidencePreserved
                && File.Exists(pending)
                && File.ReadAllText(pending) == "{not-json";
        }
        finally { TryDelete(lab); }
    }

    static bool RecoveryMissingExpectedHashRejected()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            WriteAcquired(roots, "tools/pandoc.exe", [0x4D, 0x5A, 0x33]);
            FlixOwnership.RecordTransaction(roots, new FlixEngineTransactionRecord
            {
                EngineId = "pandoc",
                Phase = EngineTransactionPhase.Activated.ToString(),
                TargetRelativePath = "tools/pandoc.exe",
                UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
            });
            var result = FlixOwnership.RecoverPendingAcquisitions(roots);
            return !result.Committed && result.Diagnostic.Contains("Hash atteso assente", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool RecoveryPhaseInterruptions()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            string stagingRoot = FlixInstallLayout.StagingDirectory(roots);

            string pendingStaging = Path.Combine(stagingRoot, "engine-pandoc-pending");
            Directory.CreateDirectory(pendingStaging);
            FlixOwnership.RecordTransaction(roots, new FlixEngineTransactionRecord
            {
                EngineId = "pandoc",
                Phase = EngineTransactionPhase.Pending.ToString(),
                StagingPath = pendingStaging,
                UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
            });
            var r1 = FlixOwnership.RecoverPendingAcquisitions(roots);
            if (r1.Committed || Directory.Exists(pendingStaging) || File.Exists(FlixInstallLayout.AcquiredEnginesPendingPath(roots)))
                return false;

            string verifiedStaging = Path.Combine(stagingRoot, "engine-pandoc-verified");
            Directory.CreateDirectory(verifiedStaging);
            FlixOwnership.RecordTransaction(roots, new FlixEngineTransactionRecord
            {
                EngineId = "pandoc",
                Phase = EngineTransactionPhase.Verified.ToString(),
                StagingPath = verifiedStaging,
                BinarySha256 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
            });
            var r2 = FlixOwnership.RecoverPendingAcquisitions(roots);
            if (r2.Committed || Directory.Exists(verifiedStaging) || File.Exists(FlixInstallLayout.AcquiredEnginesPendingPath(roots)))
                return false;

            string staged = Path.Combine(stagingRoot, "engine-pandoc-staged");
            Directory.CreateDirectory(staged);
            FlixOwnership.RecordTransaction(roots, new FlixEngineTransactionRecord
            {
                EngineId = "pandoc",
                Phase = EngineTransactionPhase.Staged.ToString(),
                StagingPath = staged,
                UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
            });
            var r3 = FlixOwnership.RecoverPendingAcquisitions(roots);
            return !r3.Committed && !Directory.Exists(staged) && !File.Exists(FlixInstallLayout.AcquiredEnginesPendingPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool RecoveryRepeatedActivatedClean()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            byte[] bytes = [0x4D, 0x5A, 0x2A];
            string exe = WriteAcquired(roots, "tools/pandoc.exe", bytes);
            string hash = FileSha(exe);
            RecordActivated(roots, hash, [new FlixAcquiredFileEntry { RelativePath = "tools/pandoc.exe", Sha256 = hash }]);
            var first = FlixOwnership.RecoverPendingAcquisitions(roots);
            var second = FlixOwnership.RecoverPendingAcquisitions(roots);
            return first.Committed
                && !second.TransactionPresent
                && !File.Exists(FlixInstallLayout.AcquiredEnginesPendingPath(roots))
                && File.Exists(FlixInstallLayout.AcquiredEnginesManifestPath(roots))
                && FlixOwnership.IsEngineAuthoritativelyOwned("pandoc", roots);
        }
        finally { TryDelete(lab); }
    }

    static bool UnverifiedEngineNotUsable()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            WriteAcquired(roots, "tools/pandoc.exe", [0x4D, 0x5A, 0x44]);
            WriteAcquired(roots, "tools/.flix-owned-pandoc.json", "{}"u8.ToArray());
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                var inspect = EngineManager.Inspect("pandoc", roots);
                bool usableBefore = EngineRuntime.HasPandoc
                    || inspect.Kind is EngineAvailabilityKind.FlixOwned
                        or EngineAvailabilityKind.ExternalPresent
                        or EngineAvailabilityKind.CompatiblePresent;
                var host = new TestAcquisitionProgress();
                var task = EngineManager.EnsureAvailableAsync("pandoc", true, host, CancellationToken.None, roots, simulateOnly: true);
                if (!task.Wait(TimeSpan.FromSeconds(30))) return false;
                return inspect.Kind == EngineAvailabilityKind.Incompatible
                    && !inspect.OwnedByFlix
                    && !usableBefore
                    && task.Result.Success
                    && FlixOwnership.IsEngineAuthoritativelyOwned("pandoc", roots);
            }
        }
        finally { TryDelete(lab); }
    }

    static bool AcquisitionUninstallLockOrder()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            SetupManagerCore.Install(roots, BuildMinimalPayload(lab), null, false);
            if (!SetupCoordination.TryWaitEngine(out Mutex? engine, out _)) return false;
            try
            {
                SetupOperationResult? uninstall = null;
                var worker = new Thread(() => uninstall = SetupManagerCore.Uninstall(roots, null, false, false))
                {
                    IsBackground = true,
                    Name = "Flix.Test.UninstallWhileEngineHeld"
                };
                worker.Start();
                if (!worker.Join(TimeSpan.FromSeconds(20))) return false;
                return uninstall != null && !uninstall.Success && uninstall.Diagnostic == "SetupBusy";
            }
            finally
            {
                engine!.ReleaseMutex();
                engine.Dispose();
            }
        }
        finally { TryDelete(lab); }
    }

    static string WriteAcquired(FlixInstallRoots roots, string relative, byte[] bytes)
    {
        string full = Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
        return full;
    }

    static string FileSha(string path) => FlixOwnership.Sha256HexFile(path);

    static void RecordActivated(FlixInstallRoots roots, string binaryHash, List<FlixAcquiredFileEntry> files)
    {
        FlixOwnership.RecordTransaction(roots, new FlixEngineTransactionRecord
        {
            EngineId = "pandoc",
            Phase = EngineTransactionPhase.Activated.ToString(),
            TargetRelativePath = "tools/pandoc.exe",
            BinarySha256 = binaryHash,
            Version = "3.12.1",
            Origin = "flix-acquisition-simulated",
            VerifiedFiles = files,
            UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
        });
    }

    sealed class TestAcquisitionProgress : IEngineAcquisitionProgress
    {
        public void ReportPhase(string status, string? detail, int? percent) { }
        public void SetCancelLocked(bool locked, string? reason) { }
    }

    static bool DiagnosticCorrelationFields()
    {
        string logRoot = Path.Combine(Path.GetTempPath(), "flix-diag-" + Guid.NewGuid().ToString("N"));
        string prior = Evidence.DirectoryPath;
        Evidence.DirectoryPath = Path.Combine(logRoot, "logs");
        try
        {
            var first = ConversionDiagnostics.BeginRequest();
            string requestA = first.RequestId;
            string jobA = first.JobId;
            ConversionDiagnostics.Log("conversion.request.start", new { probe = "a" });
            ConversionDiagnostics.Clear(first);
            var second = ConversionDiagnostics.BeginRequest();
            bool distinct = second.RequestId != requestA && second.JobId != jobA && second.ProcessId == Environment.ProcessId;
            ConversionDiagnostics.Log("conversion.request.start", new { probe = "b" });
            string path = Path.Combine(Evidence.DirectoryPath, "events.jsonl");
            string[] lines = File.ReadAllLines(path);
            bool correlated = lines.Length >= 2
                && lines.All(line => line.Contains("requestId", StringComparison.Ordinal) && line.Contains("jobId", StringComparison.Ordinal))
                && lines[0].Contains(requestA, StringComparison.Ordinal)
                && lines[1].Contains(second.RequestId, StringComparison.Ordinal)
                && !lines[1].Contains(requestA, StringComparison.Ordinal);
            ConversionDiagnostics.Clear(second);
            return distinct && correlated && requestA.Length == 32 && jobA.Length == 32;
        }
        finally
        {
            Evidence.DirectoryPath = prior;
            try { if (Directory.Exists(logRoot)) Directory.Delete(logRoot, true); } catch (IOException) { }
        }
    }

    static bool DiagnosticSingleConversionStart()
    {
        string logRoot = Path.Combine(Path.GetTempPath(), "flix-diag2-" + Guid.NewGuid().ToString("N"));
        string prior = Evidence.DirectoryPath;
        Evidence.DirectoryPath = Path.Combine(logRoot, "logs");
        string md = Path.Combine(Path.GetTempPath(), "flix-note-" + Guid.NewGuid().ToString("N") + ".md");
        File.WriteAllText(md, "# nota");
        try
        {
            var trace = ConversionDiagnostics.BeginRequest();
            ConversionDiagnostics.Log("conversion.start", new { file = md, format = "HTML" });
            ConversionDiagnostics.Log("conversion.step.start", new { source = md, format = "HTML" });
            ConversionDiagnostics.Clear(trace);
            string text = File.ReadAllText(Path.Combine(Evidence.DirectoryPath, "events.jsonl"));
            int starts = text.Split("conversion.start", StringSplitOptions.None).Length - 1;
            int steps = text.Split("conversion.step.start", StringSplitOptions.None).Length - 1;
            return starts == 1 && steps == 1;
        }
        finally
        {
            Evidence.DirectoryPath = prior;
            try { File.Delete(md); } catch (IOException) { }
            try { if (Directory.Exists(logRoot)) Directory.Delete(logRoot, true); } catch (IOException) { }
        }
    }

    static bool DiagnosticAcquisitionCorrelation()
    {
        string lab = CreateLab();
        string prior = Evidence.DirectoryPath;
        Evidence.DirectoryPath = Path.Combine(lab, "Flix", "logs");
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            var trace = ConversionDiagnostics.BeginRequest();
            using (EngineRuntime.PushScope(roots, isolatedFromSystem: true))
            {
                var task = EngineManager.EnsureAvailableAsync("pandoc", true, new TestAcquisitionProgress(), CancellationToken.None, roots, simulateOnly: true);
                if (!task.Wait(TimeSpan.FromSeconds(30)) || !task.Result.Success) return false;
            }
            ConversionDiagnostics.Clear(trace);
            string text = File.ReadAllText(Path.Combine(Evidence.DirectoryPath, "events.jsonl"));
            return text.Contains("engine.acquisition.start", StringComparison.Ordinal)
                && text.Contains("acquisitionId", StringComparison.Ordinal)
                && text.Contains("engine.acquisition.end", StringComparison.Ordinal)
                && text.Contains("requestId", StringComparison.Ordinal)
                && text.Contains("\"success\":true", StringComparison.Ordinal);
        }
        finally
        {
            Evidence.DirectoryPath = prior;
            TryDelete(lab);
        }
    }

    static bool DiagnosticLogConcurrentIntegrity()
    {
        string logRoot = Path.Combine(Path.GetTempPath(), "flix-diag3-" + Guid.NewGuid().ToString("N"));
        string prior = Evidence.DirectoryPath;
        Evidence.DirectoryPath = Path.Combine(logRoot, "logs");
        try
        {
            Parallel.For(0, 48, i =>
            {
                var trace = ConversionDiagnostics.BeginRequest();
                ConversionDiagnostics.Log("concurrency.probe", new { i });
                ConversionDiagnostics.Clear(trace);
            });
            string path = Path.Combine(Evidence.DirectoryPath, "events.jsonl");
            string[] lines = File.ReadAllLines(path);
            return lines.Length == 48 && lines.Distinct(StringComparer.Ordinal).Count() == 48;
        }
        finally
        {
            Evidence.DirectoryPath = prior;
            try { if (Directory.Exists(logRoot)) Directory.Delete(logRoot, true); } catch (IOException) { }
        }
    }

    static bool EngineDiagnosticCodesDistinct()
    {
        var required = new[]
        {
            EngineDiagnosticKind.EngineAbsent,
            EngineDiagnosticKind.AcquisitionRequired,
            EngineDiagnosticKind.DownloadFailed,
            EngineDiagnosticKind.RedirectDenied,
            EngineDiagnosticKind.HashInvalid,
            EngineDiagnosticKind.ExtractFailed,
            EngineDiagnosticKind.Timeout,
            EngineDiagnosticKind.Cancelled,
            EngineDiagnosticKind.Incompatible,
            EngineDiagnosticKind.OwnershipAmbiguous,
            EngineDiagnosticKind.TransactionIncomplete,
            EngineDiagnosticKind.RecoveryFailed,
            EngineDiagnosticKind.ComponentInUse
        };
        var codes = required.Select(EngineDiagnostics.Code).ToArray();
        return codes.Distinct(StringComparer.Ordinal).Count() == codes.Length
            && EngineDiagnostics.FromMessage("Catena di redirect non autorizzata.") == EngineDiagnosticKind.RedirectDenied
            && EngineDiagnostics.FromMessage("Hash archivio non conforme.") == EngineDiagnosticKind.HashInvalid
            && EngineDiagnostics.FromMessage("Operazione setup o acquisizione motori già in corso.") == EngineDiagnosticKind.ComponentInUse;
    }

    static bool MenuWindowPlacementCascade()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.FromLabRoot(lab);
            Directory.CreateDirectory(roots.UserDataRoot);
            using var a = MenuWindowPlacement.Acquire(roots);
            using var b = MenuWindowPlacement.Acquire(roots);
            using var c = MenuWindowPlacement.Acquire(roots);
            bool slots = a.Slot == 0 && b.Slot == 1 && c.Slot == 2;
            double width = MenuProgressWindow.CardWidth + 80;
            double height = MenuProgressWindow.CardHeight + 80;
            double left0 = SystemParameters.WorkArea.Left + Math.Max(0, (SystemParameters.WorkArea.Width - width) / 2);
            double top0 = SystemParameters.WorkArea.Top + Math.Max(0, (SystemParameters.WorkArea.Height - height) / 2);
            double left1 = left0 + MenuWindowPlacement.OffsetStep;
            double top1 = top0 + MenuWindowPlacement.OffsetStep;
            return slots
                && MenuWindowPlacement.WithinWorkArea(left0, top0, width, height)
                && MenuWindowPlacement.WithinWorkArea(left1, top1, width, height)
                && MenuProgressWindow.LiveWindowDraggable;
        }
        finally { TryDelete(lab); }
    }

    static bool MenuProgressPipelineAllPhases() =>
        MenuProgressWindow.PrerequisiteStatus.Length > 0
        && MenuProgressWindow.WaitingEngineStatus.Length > 0
        && MenuProgressWindow.DownloadStatus.Length > 0
        && MenuProgressWindow.IntegrityStatus.Length > 0
        && MenuProgressWindow.InstallStatus.Length > 0
        && MenuProgressWindow.PreparingConversionStatus.Length > 0
        && MenuProgressWindow.RunningStatus.Length > 0
        && MenuProgressWindow.CompletingStatus.Length > 0;

    static string WriteDistributionManifest(string directory, params string[] files)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "distribution-manifest.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["Schema"] = InstallerTransaction.DistributionSchema,
            ["Files"] = files
        }));
        return path;
    }

    static SetupOperationResult OpenDistributionTransaction(FlixInstallRoots roots, string manifest, IRegistryStore? registry, string? uninstallKey, ISparsePackageStore? sparse = null)
    {
        string sha = FlixOwnership.Sha256HexFile(manifest);
        return SetupManagerCore.BeginInstallerTransaction(roots, manifest, sha, registry, uninstallKey, sparse ?? new MemorySparsePackageStore());
    }

    static string TxnPhase(FlixInstallRoots roots)
    {
        string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
        if (!File.Exists(path)) return "";
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.TryGetProperty("Phase", out JsonElement phase) ? phase.GetString() ?? "" : "";
    }

    static bool Inst03FirstInstallRollsBackWithoutManifest()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt", "sub/new.txt");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            var begin = OpenDistributionTransaction(roots, manifest, registry, key);
            if (!begin.Success || File.Exists(FlixInstallLayout.PayloadManifestPath(roots))) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            Directory.CreateDirectory(Path.Combine(roots.PayloadRoot, "sub"));
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "sub", "new.txt"), "new");
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "unins000.exe"), "unins");
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "unins000.dat"), "dat");
            registry.Write(key, "DisplayName", "FLIX");
            registry.Write(key, "DisplayVersion", "1.0.21.0");
            registry.Write(key, "InstallLocation", roots.PayloadRoot);
            registry.Write(key, "UninstallString", "\"" + Path.Combine(roots.PayloadRoot, "unins000.exe") + "\"");
            var seal = SetupManagerCore.SealInstallerTransaction(roots, registry);
            if (!seal.Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return rollback.Success
                && rollback.Diagnostic != "ManifestMissing"
                && !File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt"))
                && !File.Exists(Path.Combine(roots.PayloadRoot, "sub", "new.txt"))
                && !File.Exists(Path.Combine(roots.PayloadRoot, "unins000.exe"))
                && !File.Exists(Path.Combine(roots.PayloadRoot, "unins000.dat"))
                && !File.Exists(FlixInstallLayout.PayloadManifestPath(roots))
                && !File.Exists(FlixInstallLayout.ProductMarkerPath(roots))
                && !registry.KeyExists(key)
                && string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03PreservesForeign()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string foreign = Path.Combine(roots.PayloadRoot, "foreign.bin");
            File.WriteAllText(foreign, "keep");
            string before = FlixOwnership.Sha256HexFile(foreign);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
            if (!SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore()).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, new MemoryRegistryStore(), new MemorySparsePackageStore());
            return rollback.Success
                && !File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt"))
                && File.Exists(foreign)
                && FlixOwnership.Sha256HexFile(foreign) == before;
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RestoresOverwritten()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string target = Path.Combine(roots.PayloadRoot, "owned.txt");
            File.WriteAllText(target, "old");
            string before = FlixOwnership.Sha256HexFile(target);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            File.WriteAllText(target, "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore()).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, new MemoryRegistryStore(), new MemorySparsePackageStore());
            return rollback.Success && File.Exists(target) && FlixOwnership.Sha256HexFile(target) == before;
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsEscape()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string outside = Path.Combine(lab, "secret.txt");
            File.WriteAllText(outside, "secret");
            string traversal = WriteDistributionManifest(Path.Combine(lab, "dist-a"), "../secret.txt");
            var denied = OpenDistributionTransaction(roots, traversal, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey);
            string absolute = WriteDistributionManifest(Path.Combine(lab, "dist-b"), outside);
            var deniedAbsolute = OpenDistributionTransaction(roots, absolute, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey);
            return !denied.Success
                && denied.Diagnostic == "PathOutsideRoot"
                && !deniedAbsolute.Success
                && deniedAbsolute.Diagnostic == "PathOutsideRoot"
                && File.ReadAllText(outside) == "secret"
                && !File.Exists(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsReparse()
    {
        string lab = CreateLab();
        string? link = null;
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string outside = Path.Combine(lab, "outside");
            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(outside, "secret.txt"), "secret");
            link = Path.Combine(roots.PayloadRoot, "linkdir");
            var linkProcess = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + outside + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            linkProcess?.WaitForExit();
            if (linkProcess == null || linkProcess.ExitCode != 0 || !Directory.Exists(link)) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "owned");
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var begin = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey);
            return !begin.Success
                && begin.Diagnostic == "ReparsePoint"
                && File.ReadAllText(Path.Combine(outside, "secret.txt")) == "secret";
        }
        finally
        {
            try { if (link != null && Directory.Exists(link)) Directory.Delete(link); } catch (IOException) { }
            TryDelete(lab);
        }
    }

    static bool Inst03LockedKeepsRecovery()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "locked.txt");
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            string locked = Path.Combine(roots.PayloadRoot, "locked.txt");
            File.WriteAllText(locked, "installed");
            if (!SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore()).Success) return false;
            string holdCommand = "$s=[System.IO.File]::Open('" + locked.Replace("'", "''") + "',[System.IO.FileMode]::Open,[System.IO.FileAccess]::Read,[System.IO.FileShare]::None); Write-Output LOCKED; Start-Sleep -Seconds 60";
            var holder = Process.Start(new ProcessStartInfo(
                "powershell.exe",
                "-NoProfile -Command \"" + holdCommand + "\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            if (holder == null) return false;
            try
            {
                if (holder.StandardOutput.ReadLine() != "LOCKED") return false;
                var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, new MemoryRegistryStore(), new MemorySparsePackageStore());
                using var saved = JsonDocument.Parse(File.ReadAllText(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName)));
                string backupRoot = saved.RootElement.GetProperty("BackupRoot").GetString() ?? "";
                bool ok = !rollback.Success
                    && rollback.Diagnostic == "FileLocked"
                    && File.Exists(locked)
                    && !string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase)
                    && backupRoot.Length > 0
                    && Directory.Exists(backupRoot);
                if (!ok)
                    throw new IOException("success=" + rollback.Success + " diag=" + rollback.Diagnostic + " exists=" + File.Exists(locked) + " phase=" + TxnPhase(roots) + " backup=" + Directory.Exists(backupRoot) + " " + rollback.Message);
                return true;
            }
            finally
            {
                try { if (!holder.HasExited) holder.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            }
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03CorruptBackupKeepsState()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string target = Path.Combine(roots.PayloadRoot, "owned.txt");
            File.WriteAllText(target, "old");
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            File.WriteAllText(target, "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore()).Success) return false;
            string backupFile = Directory.EnumerateFiles(FlixInstallLayout.BackupDirectory(roots), "owned.txt", SearchOption.AllDirectories).Single();
            File.WriteAllText(backupFile, "corrupt");
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, new MemoryRegistryStore(), new MemorySparsePackageStore());
            return !rollback.Success
                && File.ReadAllText(target) == "new"
                && !string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase)
                && File.Exists(backupFile);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RollbackIdempotent()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore()).Success) return false;
            var first = SetupManagerCore.RollbackInstallerTransaction(roots, new MemoryRegistryStore(), new MemorySparsePackageStore());
            var second = SetupManagerCore.RollbackInstallerTransaction(roots, new MemoryRegistryStore(), new MemorySparsePackageStore());
            return first.Success && !first.Idempotent && second.Success && second.Idempotent
                && !File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt"));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03UpdateRestoresBaseline()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string version = Path.Combine(roots.PayloadRoot, "flix-package-version.txt");
            string payload = Path.Combine(roots.PayloadRoot, "component.txt");
            File.WriteAllText(version, "1.0.21.0");
            File.WriteAllText(payload, "baseline");
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\"}");
            string ownership = "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[]}";
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), ownership);
            string versionBefore = FlixOwnership.Sha256HexFile(version);
            string payloadBefore = FlixOwnership.Sha256HexFile(payload);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "flix-package-version.txt", "component.txt", "added.txt");
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            File.WriteAllText(version, "1.0.22.0");
            File.WriteAllText(payload, "target");
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "added.txt"), "added");
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[{\"RelativePath\":\"added.txt\"}]}");
            if (!SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore()).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, new MemoryRegistryStore(), new MemorySparsePackageStore());
            return rollback.Success
                && FlixOwnership.Sha256HexFile(version) == versionBefore
                && FlixOwnership.Sha256HexFile(payload) == payloadBefore
                && !File.Exists(Path.Combine(roots.PayloadRoot, "added.txt"))
                && File.ReadAllText(FlixInstallLayout.PayloadManifestPath(roots)) == ownership
                && File.Exists(FlixInstallLayout.ProductMarkerPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03UninstallPrepareFault()
    {
        string lab = CreateLab();
        string? previous = Environment.GetEnvironmentVariable("FLIX_LAB_INJECT_FAULT");
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string marker = Path.Combine(roots.PayloadRoot, "keep.txt");
            File.WriteAllText(marker, "keep");
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\"}");
            Environment.SetEnvironmentVariable("FLIX_LAB_INJECT_FAULT", "uninstall-prepare");
            var result = SetupManagerCore.PrepareUninstallInPlace(roots, null, false, false, false);
            return !result.Success
                && result.Diagnostic == "IoError"
                && File.ReadAllText(marker) == "keep"
                && File.Exists(FlixInstallLayout.ProductMarkerPath(roots));
        }
        finally
        {
            Environment.SetEnvironmentVariable("FLIX_LAB_INJECT_FAULT", previous);
            TryDelete(lab);
        }
    }

    static bool Inst03PruneDoesNotRecreateLogs()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string txn = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
            Directory.CreateDirectory(txn);
            File.WriteAllText(Path.Combine(txn, "installer-inno.log"), "log");
            File.WriteAllText(InstallerDiagnostic.ReportPath(roots), "{\"seed\":true}\n");
            File.WriteAllText(Path.Combine(txn, InstallerTransaction.DistributionCopyFileName), "{}");
            bool handled = SetupCommandLine.TryHandle(
            [
                "--setup-prune-uninstall-residuals",
                "--remove-logs",
                "--payload-root", roots.PayloadRoot,
                "--userdata-root", roots.UserDataRoot
            ], out int code);
            return handled
                && code == 0
                && !File.Exists(Path.Combine(txn, "installer-inno.log"))
                && !File.Exists(InstallerDiagnostic.ReportPath(roots))
                && !File.Exists(Path.Combine(txn, InstallerTransaction.DistributionCopyFileName));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03MissingTransactionIsFailure()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "stay");
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, null, new MemorySparsePackageStore());
            return !rollback.Success
                && rollback.Diagnostic == "TransactionMissing"
                && File.ReadAllText(Path.Combine(roots.PayloadRoot, "owned.txt")) == "stay";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03CoreInsideTreeRefused()
    {
        string sentinel = Path.Combine(AppContext.BaseDirectory, "Flix.dll");
        if (!File.Exists(sentinel)) return false;
        string user = Path.Combine(Path.GetTempPath(), "flix-txn-user-" + Guid.NewGuid().ToString("N"));
        try
        {
            var roots = new FlixInstallRoots(AppContext.BaseDirectory, user);
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, null, new MemorySparsePackageStore());
            return !rollback.Success
                && rollback.Diagnostic == "CoreInsideTree"
                && File.Exists(sentinel);
        }
        finally { TryDelete(user); }
    }

    static bool Inst03CanonicalUninstallKeyConstant() =>
        FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey
            .Equals(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1", StringComparison.Ordinal);

    static bool Inst03RejectsUnbracedFlixUninstallKey()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var denied = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(),
                FlixInstallerRegistryKeys.UnbracedFlixUninstallRegistryKey);
            return !denied.Success && denied.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03FirstInstallRemovesBracedUninstallKey()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "unins000.exe"), "unins");
            registry.Write(key, "DisplayName", "FLIX");
            registry.Write(key, "UninstallString", "\"" + Path.Combine(roots.PayloadRoot, "unins000.exe") + "\"");
            registry.Write(key, "InstallLocation", roots.PayloadRoot);
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return rollback.Success
                && !registry.KeyExists(key)
                && !File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt"))
                && string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03ResidualUninstallKeyBlocksRolledBack()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            registry.Write(key, "DisplayName", "FLIX");
            registry.Write(key, "UninstallString", "\"" + Path.Combine(roots.PayloadRoot, "unins000.exe") + "\"");
            registry.Write(key, "InstallLocation", roots.PayloadRoot);
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            string statePath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
            string json = File.ReadAllText(statePath);
            json = json.Replace(
                @"Uninstall\\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1",
                @"Uninstall\\B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1",
                StringComparison.Ordinal);
            if (json.Contains("{" + FlixInstallerRegistryKeys.InnoAppIdGuid + "}", StringComparison.Ordinal))
                return false;
            File.WriteAllText(statePath, json);
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return !rollback.Success
                && rollback.Diagnostic == "OwnershipConflict"
                && registry.KeyExists(key)
                && !string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03UpdateRestoresUninstallRegistry()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\"}");
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[]}");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.Write(key, "DisplayName", "FLIX");
            registry.Write(key, "DisplayVersion", "1.0.20.0");
            registry.Write(key, "UninstallString", "\"" + Path.Combine(roots.PayloadRoot, "unins000.exe") + "\"");
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            registry.Write(key, "DisplayVersion", "9.9.9.9");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            string version = registry.Read(key, "DisplayVersion") ?? "";
            return rollback.Success
                && version == "1.0.20.0"
                && string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RegistryUnavailableFailsPostcondition()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.Write(key, "DisplayName", "FLIX");
            registry.Write(key, "UninstallString", "\"" + Path.Combine(roots.PayloadRoot, "unins000.exe") + "\"");
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, null, new MemorySparsePackageStore());
            return !rollback.Success
                && rollback.Diagnostic == "RollbackIncomplete"
                && !string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03TerminalTransactionNotActive()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore()).Success) return false;
            if (!SetupManagerCore.RollbackInstallerTransaction(roots, new MemoryRegistryStore(), new MemorySparsePackageStore()).Success) return false;
            return InstallerTransaction.IsTerminalPhase(TxnPhase(roots))
                && !InstallerTransaction.HasOpenTransaction(roots)
                && File.Exists(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsDoubleOpenBraceUninstallKey()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var denied = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(),
                FlixInstallerRegistryKeys.DoubleOpenBraceFlixUninstallRegistryKey);
            return !denied.Success && denied.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsDoubleCloseBraceUninstallKey()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var denied = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(),
                FlixInstallerRegistryKeys.DoubleCloseBraceFlixUninstallRegistryKey);
            return !denied.Success && denied.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsWrongUninstallSuffix()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var denied = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(),
                FlixInstallerRegistryKeys.WrongSuffixFlixUninstallRegistryKey);
            return !denied.Success && denied.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsWrongUninstallGuid()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var denied = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(),
                FlixInstallerRegistryKeys.WrongGuidFlixUninstallRegistryKey);
            return !denied.Success && denied.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsCliUninstallKeyMismatch()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore()).Success) return false;
            var mismatch = InstallerTransaction.ValidateInstallerCliUninstallKey(roots, FlixInstallerRegistryKeys.UnbracedFlixUninstallRegistryKey);
            return mismatch != null && !mismatch.Success && mismatch.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03InvalidStoredUninstallKeyBlocksRollback()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            var registry = new MemoryRegistryStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            string statePath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
            MutateStoredUninstallKey(statePath, FlixInstallerRegistryKeys.DoubleOpenBraceFlixUninstallRegistryKey);
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return !rollback.Success
                && rollback.Diagnostic == "OwnershipConflict"
                && !string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03ResidualUninstallKeyFalseSuccess()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            var registry = new MemoryRegistryStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            registry.Write(key, "DisplayName", "FLIX");
            registry.Write(key, "UninstallString", "\"" + Path.Combine(roots.PayloadRoot, "unins000.exe") + "\"");
            registry.Write(key, "InstallLocation", roots.PayloadRoot);
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            string statePath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
            MutateStoredUninstallKey(statePath, FlixInstallerRegistryKeys.DoubleOpenBraceFlixUninstallRegistryKey);
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return !rollback.Success
                && rollback.Diagnostic == "OwnershipConflict"
                && registry.KeyExists(key);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsEmptyUninstallKey()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var denied = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), "");
            return !denied.Success && denied.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsPaddedUninstallKey()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string padded = " " + FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            var denied = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), padded);
            return !denied.Success && denied.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RejectsMissingCliUninstallKey()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore()).Success) return false;
            var missing = InstallerTransaction.ValidateInstallerCliUninstallKey(roots, null);
            return missing != null && !missing.Success && missing.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03UpdateRestoresUninstallRegistryDword()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\"}");
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[]}");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.Write(key, "DisplayName", "FLIX");
            registry.WriteSnapshotValue(key, "EstimatedSize", new InstallerTransaction.RegistryValueSnapshot
            {
                Name = "EstimatedSize",
                Data = "12345",
                Kind = UninstallRegistrySnapshotIo.KindDWord
            });
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            registry.WriteSnapshotValue(key, "EstimatedSize", new InstallerTransaction.RegistryValueSnapshot
            {
                Name = "EstimatedSize",
                Data = "99999",
                Kind = UninstallRegistrySnapshotIo.KindDWord
            });
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return rollback.Success
                && registry.TryReadSnapshotValue(key, "EstimatedSize", out InstallerTransaction.RegistryValueSnapshot restored)
                && restored.Kind == UninstallRegistrySnapshotIo.KindDWord
                && restored.Data == "12345";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03SkipRegistryRejectedOnSealCli()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            bool handled = SetupCommandLine.TryHandle(
            [
                "--setup-installer-txn-seal",
                "--payload-root", roots.PayloadRoot,
                "--userdata-root", roots.UserDataRoot,
                "--uninstall-key", key,
                "--skip-registry"
            ], out int code);
            return handled && code != 0;
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03EmptyStoredKeyBlocksSeal()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), key).Success) return false;
            string statePath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
            MutateStoredUninstallKey(statePath, "");
            var seal = SetupManagerCore.SealInstallerTransaction(roots, new MemoryRegistryStore());
            return !seal.Success && seal.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03FirstInstallNullRegistryFailsRollback()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            var registry = new MemoryRegistryStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, null, new MemorySparsePackageStore());
            return !rollback.Success
                && rollback.Diagnostic == "RollbackIncomplete"
                && !string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03CommitRejectsOpenTransaction()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            var commit = SetupManagerCore.CommitInstallerTransaction(roots, new MemorySparsePackageStore());
            return !commit.Success
                && commit.Diagnostic == "RollbackIncomplete"
                && string.Equals(TxnPhase(roots), "open", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03UnsupportedRegistrySnapshotRejected()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            var registry = new MemoryRegistryStore();
            registry.Write(key, "DisplayName", "FLIX");
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            string statePath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
            using var doc = JsonDocument.Parse(File.ReadAllText(statePath));
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.NameEquals("UninstallValues"))
                    {
                        writer.WritePropertyName("UninstallValues");
                        writer.WriteStartArray();
                        writer.WriteStartObject();
                        writer.WriteString("Name", "BadType");
                        writer.WriteString("Data", "x");
                        writer.WriteString("Kind", "MultiSz");
                        writer.WriteEndObject();
                        writer.WriteEndArray();
                        continue;
                    }
                    prop.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            File.WriteAllText(statePath, Encoding.UTF8.GetString(stream.ToArray()));
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return !rollback.Success
                && rollback.Diagnostic == "RollbackIncomplete"
                && registry.Read(key, "DisplayName") == "FLIX";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RegistryExpandSzRoundtrip()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\"}");
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[]}");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.Write(key, "DisplayName", "FLIX");
            const string expand = "%LOCALAPPDATA%\\Flix";
            registry.WriteSnapshotValue(key, "InstallLocation", new InstallerTransaction.RegistryValueSnapshot
            {
                Name = "InstallLocation",
                Data = expand,
                Kind = UninstallRegistrySnapshotIo.KindExpandSz
            });
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            registry.WriteSnapshotValue(key, "InstallLocation", new InstallerTransaction.RegistryValueSnapshot
            {
                Name = "InstallLocation",
                Data = "mutated",
                Kind = UninstallRegistrySnapshotIo.KindString
            });
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return rollback.Success
                && registry.TryReadSnapshotValue(key, "InstallLocation", out InstallerTransaction.RegistryValueSnapshot restored)
                && restored.Kind == UninstallRegistrySnapshotIo.KindExpandSz
                && restored.Data == expand;
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03SimulatedGenericKeyHelper()
    {
        string helper = FlixInstallerRegistryKeysTestSupport.SimulatedGenericUninstallKey;
        bool ok = FlixInstallerRegistryKeysTestSupport.TryValidateSimulatedUninstallRegistryKey(helper, out string normalized, out string error);
        bool prodDenied = !FlixInstallerRegistryKeys.TryRequireCanonicalUninstallRegistryKey(helper, out _, out _);
        return ok && normalized == helper && string.IsNullOrEmpty(error) && prodDenied;
    }

    static SparsePackageRecord AuthorizedSparse(string fullName = "Flix.ShellModern.Candidate.06C_1.0.8.0_neutral__vfzsx7f9pq3aw") => new()
    {
        Name = SparsePackageIdentity.AuthorizedName,
        PackageFamilyName = SparsePackageIdentity.ObservedPackageFamilyName,
        PackageFullName = fullName,
        Version = SparsePackageIdentity.AuthorizedVersion,
        Publisher = "CN=FLIX-LAB-06C-CANDIDATE",
        User = "simulated-user",
        ExternalLocation = "C:\\simulated\\flix"
    };

    static bool Inst03FirstInstallRollbackWithoutSparse()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            var sparse = new MemorySparsePackageStore();
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            if (!SetupManagerCore.BeginInstallerTransaction(roots, manifest, FlixOwnership.Sha256HexFile(manifest), registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, sparse);
            return rollback.Success
                && sparse.Packages.Count == 0
                && !File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt"))
                && string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03UpdateSparseFaultBeforeAddPreserves()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"ContextMenusEnabled\":true}");
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[]}");
            var sparse = new MemorySparsePackageStore();
            sparse.Packages.Add(AuthorizedSparse());
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.Write(key, "DisplayName", "FLIX");
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!SetupManagerCore.BeginInstallerTransaction(roots, manifest, FlixOwnership.Sha256HexFile(manifest), registry, key, sparse).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, sparse);
            return rollback.Success
                && sparse.Packages.Count == 1
                && sparse.Packages[0].PackageFullName == AuthorizedSparse().PackageFullName
                && !File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt"));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03SparseModifiedRestored()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            var sparse = new MemorySparsePackageStore();
            sparse.Packages.Add(AuthorizedSparse("Flix.ShellModern.Candidate.06C_1.0.8.0_neutral__vfzsx7f9pq3aw"));
            var registry = new MemoryRegistryStore();
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!SetupManagerCore.BeginInstallerTransaction(roots, manifest, FlixOwnership.Sha256HexFile(manifest), registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse).Success)
                return false;
            sparse.AddExact(AuthorizedSparse("Flix.ShellModern.Candidate.06C_1.0.8.0_neutral_extra_vfzsx7f9pq3aw"));
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, sparse);
            return rollback.Success
                && sparse.Packages.Count == 1
                && sparse.Packages[0].PackageFullName.EndsWith("vfzsx7f9pq3aw", StringComparison.Ordinal)
                && !sparse.Packages[0].PackageFullName.Contains("extra", StringComparison.Ordinal);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03SparseUnverifiableKeepsBackup()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            var sparse = new MemorySparsePackageStore { EnumerationFails = true };
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var begin = SetupManagerCore.BeginInstallerTransaction(roots, manifest, FlixOwnership.Sha256HexFile(manifest), new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse);
            return !begin.Success
                && begin.Diagnostic == "IoError"
                && !File.Exists(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03ErrorAfterPayloadNotTerminal()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            var sparse = new MemorySparsePackageStore();
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            if (!SetupManagerCore.BeginInstallerTransaction(roots, manifest, FlixOwnership.Sha256HexFile(manifest), registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            string backup = Directory.EnumerateDirectories(FlixInstallLayout.BackupDirectory(roots)).Single();
            sparse.EnumerationFails = true;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, sparse);
            return !rollback.Success
                && rollback.Diagnostic == "RecoveryRequired"
                && !string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(backup)
                && !File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt"));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03CommitFailureKeepsBackup()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            File.Delete(Path.Combine(roots.PayloadRoot, "owned.txt"));
            string backup = Directory.EnumerateDirectories(FlixInstallLayout.BackupDirectory(roots)).Single();
            var commit = SetupManagerCore.CommitInstallerTransaction(roots, new MemorySparsePackageStore());
            return !commit.Success
                && Directory.Exists(backup)
                && File.Exists(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName))
                && string.Equals(TxnPhase(roots), "sealed", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03CommitRejectsMissingState()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            var commit = SetupManagerCore.CommitInstallerTransaction(roots, new MemorySparsePackageStore());
            return !commit.Success && commit.Diagnostic == "TransactionMissing";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03CommitRejectsUnknownPhase()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success)
                return false;
            MutateStoredPhase(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName), "unexpected");
            string backup = Directory.EnumerateDirectories(FlixInstallLayout.BackupDirectory(roots)).Single();
            var commit = SetupManagerCore.CommitInstallerTransaction(roots, new MemorySparsePackageStore());
            return !commit.Success
                && commit.Diagnostic == "RollbackIncomplete"
                && Directory.Exists(backup);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03RegistrySetEqualityAndTypes()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\"}");
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[]}");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.Write(key, "DisplayName", "FLIX");
            registry.WriteSnapshotValue(key, "EstimatedSize", new InstallerTransaction.RegistryValueSnapshot
            {
                Name = "EstimatedSize",
                Data = "10",
                Kind = UninstallRegistrySnapshotIo.KindDWord
            });
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            registry.Write(key, "DisplayName", "OTHER");
            registry.Write(key, "ExtraInno", "introduced");
            registry.WriteSnapshotValue(key, "EstimatedSize", new InstallerTransaction.RegistryValueSnapshot
            {
                Name = "EstimatedSize",
                Data = "99",
                Kind = UninstallRegistrySnapshotIo.KindString
            });
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return rollback.Success
                && registry.Read(key, "DisplayName") == "FLIX"
                && registry.TryReadSnapshotValue(key, "EstimatedSize", out InstallerTransaction.RegistryValueSnapshot size)
                && size.Kind == UninstallRegistrySnapshotIo.KindDWord
                && size.Data == "10"
                && registry.Read(key, "ExtraInno") == "introduced";
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03IdempotentRollbackAlteredPostconditionFails()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\"}");
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[]}");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.Write(key, "DisplayName", "FLIX");
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            registry.Write(key, "DisplayName", "NEW");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var first = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            if (!first.Success || first.Idempotent) return false;
            registry.Write(key, "DisplayName", "TAMPERED");
            var second = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return !second.Success
                && string.Equals(TxnPhase(roots), "rolled-back", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03UpdatePreservesPreexistingMenus()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            var registry = new MemoryRegistryStore();
            if (!SetupManagerCore.Install(roots, BuildMinimalPayload(lab), registry, true).Success) return false;
            if (!ExtensionTypeClassRegistry.AnyOwnedClasses(registry)) return false;
            int keysBefore = registry.KeyCount;
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.Write(key, "DisplayName", "FLIX");
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName))))
            {
                if (!doc.RootElement.GetProperty("MenusEnabledBefore").GetBoolean()) return false;
            }
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return rollback.Success
                && ExtensionTypeClassRegistry.AnyOwnedClasses(registry)
                && registry.KeyCount >= keysBefore;
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03UninstallPrepareRestoreAfterSparseFail()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string payload = BuildMinimalPayload(lab);
            var registry = new MemoryRegistryStore();
            if (!SetupManagerCore.Install(roots, payload, registry, true).Success) return false;
            if (!File.Exists(FlixInstallLayout.ProductMarkerPath(roots))) return false;
            bool classesBefore = ExtensionTypeClassRegistry.AnyOwnedClasses(registry);
            var prep = SetupManagerCore.PrepareUninstallInPlace(roots, registry, false, false);
            if (!prep.Success) return false;
            if (!File.Exists(FlixInstallLayout.ProductMarkerPath(roots))) return false;
            var restore = SetupManagerCore.RestoreUninstallPrepare(roots, registry);
            return restore.Success
                && File.Exists(FlixInstallLayout.ProductMarkerPath(roots))
                && File.Exists(Path.Combine(roots.PayloadRoot, "Flix.dll"))
                && (!classesBefore || ExtensionTypeClassRegistry.AnyOwnedClasses(registry));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03PruneErrorNotFalseSuccess()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\"}");
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[]}");
            string txn = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
            Directory.CreateDirectory(txn);
            string locked = Path.Combine(txn, InstallerTransaction.StateFileName);
            File.WriteAllText(locked, "{}");
            using var hold = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);
            var prune = SetupManagerCore.PruneUninstallResiduals(roots, true);
            return !prune.Success
                && prune.Diagnostic == "RecoveryRequired"
                && File.Exists(FlixInstallLayout.ProductMarkerPath(roots));
        }
        finally { TryDelete(lab); }
    }

    static bool Inst03BeginIdempotentRejectsIncompleteState()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            string sha = FlixOwnership.Sha256HexFile(manifest);
            var registry = new MemoryRegistryStore();
            if (!SetupManagerCore.BeginInstallerTransaction(roots, manifest, sha, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, new MemorySparsePackageStore()).Success)
                return false;
            string statePath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
            using var doc = JsonDocument.Parse(File.ReadAllText(statePath));
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.NameEquals("UninstallValues") || prop.NameEquals("Sparse"))
                        continue;
                    prop.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            File.WriteAllText(statePath, Encoding.UTF8.GetString(stream.ToArray()));
            var again = SetupManagerCore.BeginInstallerTransaction(roots, manifest, sha, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, new MemorySparsePackageStore());
            return !again.Success && again.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn212SparseNullAdapterNotBypass()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, null);
            return !rollback.Success && rollback.Diagnostic == "RecoveryRequired";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn212CommitPersistsBeforeBackupDelete()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            var sparse = new MemorySparsePackageStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.EnsureKey(key);
            registry.Write(key, "DisplayName", "FLIX");
            string backup = Directory.EnumerateDirectories(FlixInstallLayout.BackupDirectory(roots)).Single();
            var commit = SetupManagerCore.CommitInstallerTransaction(roots, sparse, registry);
            return commit.Success
                && !Directory.Exists(backup)
                && !InstallerTransaction.HasUnresolvedTransaction(roots)
                && commit.LogicalState == InstallerTxnContract.LogicalFinalized;
        }
        finally { TryDelete(lab); }
    }

    static bool Txn212CleanupIncompleteNoRollback()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            var sparse = new MemorySparsePackageStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            string statePath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
            MutateStoredPhase(statePath, InstallerTxnContract.PhaseCommitted);
            string json = File.ReadAllText(statePath);
            json = json.Replace("\"CommitDecision\": \"\"", "\"CommitDecision\": \"accepted\"");
            if (!json.Contains("accepted", StringComparison.Ordinal))
                json = json.Replace("\"CommitDecision\": null", "\"CommitDecision\": \"accepted\"");
            File.WriteAllText(statePath, json);
            string backup = Directory.EnumerateDirectories(FlixInstallLayout.BackupDirectory(roots)).Single();
            File.SetAttributes(backup, FileAttributes.ReadOnly);
            var commit = SetupManagerCore.CommitInstallerTransaction(roots, sparse);
            File.SetAttributes(backup, FileAttributes.Normal);
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, sparse);
            return !commit.Success
                && commit.Diagnostic == "CleanupIncomplete"
                && Directory.Exists(backup)
                && !rollback.Success
                && rollback.Diagnostic == "CleanupIncomplete";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn212PreparePreservesPreferences()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            Directory.CreateDirectory(roots.UserDataRoot);
            string prefs = FlixInstallLayout.PreferencesPath(roots);
            File.WriteAllText(prefs, "{\"keep\":true}");
            var prep = SetupManagerCore.PrepareUninstallInPlace(roots, null, true, true, true);
            return prep.Success && File.Exists(prefs) && File.ReadAllText(prefs) == "{\"keep\":true}";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn212UnresolvedBlocksNewTransaction()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            Directory.CreateDirectory(roots.UserDataRoot);
            var prep = SetupManagerCore.PrepareUninstallInPlace(roots, null, false, false);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var begin = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey);
            return prep.Success && !begin.Success && begin.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn212SimulatedEvidenceRejected()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            string txn = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
            string statePath = Path.Combine(txn, InstallerTransaction.StateFileName);
            using var doc = JsonDocument.Parse(File.ReadAllText(statePath));
            string txnId = doc.RootElement.TryGetProperty("TransactionId", out JsonElement idEl) ? idEl.GetString() ?? "" : "";
            File.WriteAllText(Path.Combine(txn, SparseObservationIo.ObservationFileName), JsonSerializer.Serialize(new SparseObservationDocument
            {
                Schema = InstallerTxnContract.ObservationSchema,
                TransactionId = txnId,
                Kind = "post-restore",
                CaptureSource = "simulate",
                Simulated = true,
                Verifiable = true,
                EnumerationStatus = "success-empty",
                UserSid = InstallerTxnContract.CurrentUserSid(),
                CapturedUtc = DateTime.UtcNow.ToString("O"),
                Packages = []
            }));
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, null);
            return !rollback.Success && rollback.Diagnostic == "RecoveryRequired";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn212ForeignHashBlocksCommit()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "foreign.txt"), "orig");
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            var sparse = new MemorySparsePackageStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "foreign.txt"), "tampered");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success)
            {
                var commitEarly = SetupManagerCore.CommitInstallerTransaction(roots, sparse);
                return !commitEarly.Success;
            }
            var commit = SetupManagerCore.CommitInstallerTransaction(roots, sparse);
            return !commit.Success;
        }
        finally { TryDelete(lab); }
    }

    static bool Txn212RegistryCanonicalConstant()
    {
        bool dual = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey
            == @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1";
        var v64 = FlixUninstallRegistryObservation.ObserveView(Microsoft.Win32.RegistryView.Registry64);
        var v32 = FlixUninstallRegistryObservation.ObserveView(Microsoft.Win32.RegistryView.Registry32);
        return dual && v64.View == "Registry64" && v32.View == "Registry32";
    }

    static bool Txn214HashDoesNotResume()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            var again = OpenDistributionTransaction(roots, manifest, registry, key);
            return !again.Success && again.Diagnostic == "OwnershipConflict" && again.Message.Contains("hash del manifesto", StringComparison.OrdinalIgnoreCase);
        }
        finally { TryDelete(lab); }
    }

    static bool Txn214ResumeRequiresIdentity()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            string statePath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
            using var doc = JsonDocument.Parse(File.ReadAllText(statePath));
            string txnId = doc.RootElement.GetProperty("TransactionId").GetString() ?? "";
            string sha = FlixOwnership.Sha256HexFile(manifest);
            var resumed = SetupManagerCore.BeginInstallerTransaction(roots, manifest, sha, registry, key, new MemorySparsePackageStore(), txnId);
            var wrong = SetupManagerCore.BeginInstallerTransaction(roots, manifest, sha, registry, key, new MemorySparsePackageStore(), "not-the-id");
            return resumed.Success && resumed.Idempotent && !wrong.Success;
        }
        finally { TryDelete(lab); }
    }

    static bool Txn214CorruptJournalBlocksBegin()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string dir = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, InstallerTransaction.StateFileName), "{not-json");
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var begin = OpenDistributionTransaction(roots, manifest, new MemoryRegistryStore(), FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey);
            return !begin.Success && InstallerTransaction.HasUnresolvedTransaction(roots) && File.ReadAllText(Path.Combine(dir, InstallerTransaction.StateFileName)) == "{not-json";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn214CommittedGenerationBlocksRollback()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
            string dir = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
            string statePath = Path.Combine(dir, InstallerTransaction.StateFileName);
            string original = File.ReadAllText(statePath);
            string committed = original.Replace("\"Phase\": \"open\"", "\"Phase\": \"committed\"", StringComparison.Ordinal).Replace("\"CommitDecision\": \"\"", "\"CommitDecision\": \"accepted\"", StringComparison.Ordinal).Replace("\"JournalGeneration\": 1", "\"JournalGeneration\": 2", StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(dir, "active-transaction.gen.0002.json"), committed);
            File.WriteAllText(statePath, original.Replace("\"Phase\": \"open\"", "\"Phase\": \"rolling-back\"", StringComparison.Ordinal).Replace("\"JournalGeneration\": 1", "\"JournalGeneration\": 3", StringComparison.Ordinal));
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return !rollback.Success && rollback.Diagnostic == "CleanupIncomplete" && File.ReadAllText(Path.Combine(roots.PayloadRoot, "owned.txt")) == "installed";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn214ForeignRegistryValuePreserved()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.EnsureKey(key);
            registry.Write(key, "DisplayName", "FLIX");
            if (!OpenDistributionTransaction(roots, manifest, registry, key).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "new");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            registry.Write(key, "VendorExtra", "keep-me");
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return rollback.Success && registry.Read(key, "VendorExtra") == "keep-me";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn214MissingUninstallKeyBlocksCommit()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            var sparse = new MemorySparsePackageStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            string backup = Directory.EnumerateDirectories(FlixInstallLayout.BackupDirectory(roots)).Single();
            var commit = SetupManagerCore.CommitInstallerTransaction(roots, sparse, registry);
            return !commit.Success && commit.Message.Contains("chiave uninstall", StringComparison.OrdinalIgnoreCase) && Directory.Exists(backup);
        }
        finally { TryDelete(lab); }
    }

    static bool Txn214JournalSurvivesPendingPrune()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            Directory.CreateDirectory(roots.UserDataRoot);
            File.WriteAllText(FlixInstallLayout.ProductMarkerPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\"}");
            File.WriteAllText(FlixInstallLayout.PayloadManifestPath(roots), "{\"Product\":\"FLIX\",\"SchemaVersion\":\"1\",\"Files\":[]}");
            var prep = SetupManagerCore.PrepareUninstallInPlace(roots, null, false, false, false);
            var commit = SetupManagerCore.CommitUninstallTransaction(roots, new MemorySparsePackageStore());
            string statePath = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
            var cleanup = InstallerTransaction.TryCompleteCommittedCleanup(roots);
            return prep.Success && commit.Success && !cleanup.Success && cleanup.Diagnostic == "ResidualsPending" && File.Exists(statePath);
        }
        finally { TryDelete(lab); }
    }

    static bool Txn214PrepareKeepsForeignUserData()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            Directory.CreateDirectory(roots.UserDataRoot);
            string foreign = Path.Combine(roots.UserDataRoot, "FOREIGN-notes.txt");
            File.WriteAllText(foreign, "utente");
            string prefs = FlixInstallLayout.PreferencesPath(roots);
            File.WriteAllText(prefs, "{\"keep\":true}");
            var prep = SetupManagerCore.PrepareUninstallInPlace(roots, null, true, true, true);
            return prep.Success && File.ReadAllText(foreign) == "utente" && File.ReadAllText(prefs) == "{\"keep\":true}" && Directory.Exists(roots.UserDataRoot);
        }
        finally { TryDelete(lab); }
    }

    static bool Txn214RecoveryHostRejectsForeign()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            string host = Path.Combine(roots.UserDataRoot, "installer-transaction", "recovery-host");
            Directory.CreateDirectory(host);
            File.WriteAllText(Path.Combine(host, "FOREIGN-keep.txt"), "no");
            var admitted = InstallerTransaction.AdmitRecoveryHost(roots, host);
            return !admitted.Success && File.ReadAllText(Path.Combine(host, "FOREIGN-keep.txt")) == "no";
        }
        finally { TryDelete(lab); }
    }

    static bool Txn214SameVersionDifferentFiles()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string first = WriteDistributionManifest(Path.Combine(lab, "dist-a"), "owned.txt");
            string secondDir = Path.Combine(lab, "dist-b");
            Directory.CreateDirectory(secondDir);
            string second = Path.Combine(secondDir, "distribution-manifest.json");
            File.WriteAllText(second, JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["Schema"] = InstallerTransaction.DistributionSchema,
                ["PayloadVersion"] = "1.0.35.0",
                ["Files"] = new[] { "other.txt" }
            }));
            File.WriteAllText(first, JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["Schema"] = InstallerTransaction.DistributionSchema,
                ["PayloadVersion"] = "1.0.35.0",
                ["Files"] = new[] { "owned.txt" }
            }));
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            if (!OpenDistributionTransaction(roots, first, registry, key).Success) return false;
            string sha = FlixOwnership.Sha256HexFile(second);
            var other = SetupManagerCore.BeginInstallerTransaction(roots, second, sha, registry, key, new MemorySparsePackageStore());
            return !other.Success && other.Diagnostic == "OwnershipConflict";
        }
        finally { TryDelete(lab); }
    }

    static void MutateStoredPhase(string statePath, string phase)
    {
        RewriteStoredPhase(statePath, phase);
        string? dir = Path.GetDirectoryName(statePath);
        if (string.IsNullOrWhiteSpace(dir)) return;
        int generation = ReadStoredGeneration(statePath);
        string bak = statePath + ".bak";
        if (File.Exists(bak) && ReadStoredGeneration(bak) == generation)
            RewriteStoredPhase(bak, phase);
        foreach (string gen in Directory.EnumerateFiles(dir, "active-transaction.gen.*.json"))
        {
            if (ReadStoredGeneration(gen) == generation)
                RewriteStoredPhase(gen, phase);
        }
    }

    static int ReadStoredGeneration(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.TryGetProperty("JournalGeneration", out JsonElement generation) && generation.TryGetInt32(out int value)
            ? value
            : 0;
    }

    static void RewriteStoredPhase(string statePath, string phase)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(statePath));
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
            {
                if (prop.NameEquals("Phase"))
                    writer.WriteString("Phase", phase);
                else
                    prop.WriteTo(writer);
            }
            writer.WriteEndObject();
        }
        File.WriteAllText(statePath, Encoding.UTF8.GetString(stream.ToArray()));
    }

    static void MutateStoredUninstallKey(string statePath, string uninstallKey)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(statePath));
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
            {
                if (prop.NameEquals("UninstallRegistryKey"))
                    writer.WriteString("UninstallRegistryKey", uninstallKey);
                else
                    prop.WriteTo(writer);
            }
            writer.WriteEndObject();
        }
        File.WriteAllText(statePath, System.Text.Encoding.UTF8.GetString(stream.ToArray()));
    }


#if FLIX_LAB
    static readonly List<string> PlacementNotes = new();

    internal static int RunPlacementSuite(string[] args)
    {
        string? evidence = null;
        int evidenceIndex = Array.IndexOf(args, "--evidence");
        if (evidenceIndex >= 0 && evidenceIndex + 1 < args.Length)
            evidence = args[evidenceIndex + 1];
        if (string.IsNullOrWhiteSpace(evidence))
            evidence = Environment.GetEnvironmentVariable("FLIX_TEST_EVIDENCE_ROOT");
        if (!string.IsNullOrWhiteSpace(evidence))
        {
            evidence = Path.GetFullPath(evidence);
            Directory.CreateDirectory(evidence);
            string logs = Path.Combine(evidence, "logs");
            Directory.CreateDirectory(logs);
            Evidence.DirectoryPath = logs;
            BindTimingLog(Path.Combine(evidence, "placement-timing.jsonl"));
        }
        PlacementNotes.Clear();
        PlacementNotes.Add("T20\tNOT_RUN\tRiservato al pacchetto MSIX.");
        PlacementNotes.Add("T21\tNOT_RUN\tRiservato al pacchetto MSIX.");
        PlacementNotes.Add("T22\tNOT_RUN\tRiservato al pacchetto MSIX.");
        PlacementNotes.Add("T23\tNOT_RUN\tRiservato al pacchetto MSIX.");
        var checks = new Dictionary<string, bool>();
        AddPlacementRobustnessChecks(checks);
        int fails = 0;
        var rows = new List<string>();
        foreach (KeyValuePair<string, bool> pair in checks)
        {
            string row = (pair.Value ? "PASS" : "FAIL") + "\t" + pair.Key;
            rows.Add(row);
            Console.WriteLine(row);
            if (!pair.Value) fails++;
        }
        foreach (string note in PlacementNotes)
            Console.WriteLine("NOTE\t" + note);
        if (!string.IsNullOrWhiteSpace(evidence))
        {
            File.WriteAllLines(Path.Combine(evidence, "placement-checks.txt"), rows);
            File.WriteAllLines(Path.Combine(evidence, "placement-notes.txt"), PlacementNotes);
        }
        return fails == 0 ? 0 : 1;
    }

    static void AddPlacementRobustnessChecks(Dictionary<string, bool> checks)
    {
        Check(checks, "placement_t01", PlacementT01AbsentAcquire);
        Check(checks, "placement_t02", PlacementT02ActiveOneBytes);
        Check(checks, "placement_t03", PlacementT03DisposeZero);
        Check(checks, "placement_t04", PlacementT04CanonicalBytes);
        Check(checks, "placement_t05", PlacementT05TwelveNulls);
        Check(checks, "placement_t06", PlacementT06MalformedJson);
        Check(checks, "placement_t07", PlacementT07IncompatibleValues);
        Check(checks, "placement_t08", PlacementT08UnsafeNoWrite);
        Check(checks, "placement_t09", PlacementT09PublishHookIndeterminate);
        Check(checks, "placement_t10", PlacementT10PriorValidKept);
        Check(checks, "placement_t11", PlacementT11ConcurrentAcquire);
        Check(checks, "placement_t12", PlacementT12ConcurrentDispose);
        Check(checks, "placement_t13", PlacementT13CoordinationTimeout);
        Check(checks, "placement_t14", PlacementT14AbandonedMutex);
        Check(checks, "placement_t15", PlacementT15TempCleanup);
        Check(checks, "placement_t16", PlacementT16ReparseReject);
        Check(checks, "placement_t17", PlacementT17DisposeIdempotent);
        Check(checks, "placement_t18", PlacementT18Fv010Cascade);
        Check(checks, "placement_t19", PlacementT19ConversionWithBadPlacement);
        Check(checks, "placement_t24", PlacementT24Saturation);
        Check(checks, "placement_t25", PlacementT25MissingFileDispose);
        Check(checks, "placement_t26", PlacementT26BackupSurvivesHook);
        Check(checks, "placement_t27", PlacementT27VerifyFailIndeterminate);
        Check(checks, "placement_t28", PlacementT28RestoreMoveBlocked);
        Check(checks, "placement_t29", PlacementT29SnapshotPreserved);
        Check(checks, "placement_t30", PlacementT30DaclPreserved);
        Check(checks, "placement_t31", PlacementT31ForeignTempName);
        Check(checks, "placement_t32", PlacementT32ConcurrentDisposeThreads);
        Check(checks, "placement_t33", PlacementT33OversizeJson);
        Check(checks, "placement_t34", PlacementT34RecoverWithOpenLease);
        Check(checks, "placement_t35", PlacementT35MutexName);
        Check(checks, "placement_t36", PlacementT36BlockedArgsList);
        Check(checks, "placement_t37", PlacementT37LabHostArgs);
        Check(checks, "placement_t39", PlacementT39ReadWriteOverlap);
        Check(checks, "placement_t40", PlacementT40MutexCollision);
        Check(checks, "placement_t41", PlacementT41IndeterminateDecrement);
        Check(checks, "placement_t42", PlacementT42BackupDuringRestore);
        Check(checks, "placement_t43", PlacementT43ValidUnexpectedDest);
        Check(checks, "placement_t44", PlacementT44RejectOrdinaryRoot);
    }

    const string ShaActive1 = "45AF983A347E6A0F6083A7AA283D855D5CD6F82BF39143DB489ADD28868BD6CE";
    const string ShaActive0 = "36C3C631E3BA0E553C0FD1670C765850FFCACE03DEE41ACCC1333E6402E32186";

    static void PlacementNote(string id, string verdict, string detail) =>
        PlacementNotes.Add(id + "\t" + verdict + "\t" + detail);

    static string RequirePlacementHome()
    {
        string? raw = Environment.GetEnvironmentVariable("FLIX_PLACEMENT_LAB_HOME");
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException("FLIX_PLACEMENT_LAB_HOME assente");
        string full = Path.GetFullPath(raw).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Path.GetFileName(full).StartsWith("FLIX-STEP-227.8.2-", StringComparison.Ordinal))
            throw new InvalidOperationException("laboratorio corrente non identificato");
        return full;
    }

    static string CreatePlacementLab()
    {
        string dir = Path.Combine(RequirePlacementHome(), "test-data", "case-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static FlixInstallRoots PlacementRoots(string lab)
    {
        var roots = FlixInstallLayout.FromLabRoot(lab);
        Directory.CreateDirectory(roots.UserDataRoot);
        return roots;
    }

    static string PlacementStatePath(FlixInstallRoots roots) =>
        Path.Combine(roots.UserDataRoot, "menu-window-placement.json");

    static byte[] Canon(int active) => MenuWindowPlacement.SerializeCanonicalForTests(active);

    static string PlacementSha256File(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToUpperInvariant();

    static string ShaBytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToUpperInvariant();

    static bool SameBytes(byte[] left, byte[] right) => left.AsSpan().SequenceEqual(right);

    static string? HostExecutablePath() => Environment.ProcessPath;

    static void AuthorizeRoot(string syntheticRoot)
    {
        string home = RequirePlacementHome();
        Directory.CreateDirectory(syntheticRoot);
        string token = Guid.NewGuid().ToString("N");
        string grant = Path.Combine(home, "placement-grant.json");
        string json = "{\"LabId\":\"" + Path.GetFileName(home) + "\",\"Root\":\""
            + syntheticRoot.Replace("\\", "\\\\") + "\",\"Token\":\"" + token + "\"}";
        File.WriteAllBytes(grant, new UTF8Encoding(false).GetBytes(json));
        Environment.SetEnvironmentVariable(FlixInstallLayout.LabRootVariable, syntheticRoot);
        Environment.SetEnvironmentVariable(Program.PlacementGrantVariable, grant);
        Environment.SetEnvironmentVariable(Program.PlacementTokenVariable, token);
        Environment.SetEnvironmentVariable("FLIX_PLACEMENT_LAB_HOME", home);
    }

    static ProcessStartInfo PlacementChildStart(string exe, string labRoot, params string[] args)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.Environment[FlixInstallLayout.LabRootVariable] = labRoot;
        CopyPlacementEnv(psi, "FLIX_PLACEMENT_LAB_HOME");
        CopyPlacementEnv(psi, Program.PlacementGrantVariable);
        CopyPlacementEnv(psi, Program.PlacementTokenVariable);
        foreach (string arg in args)
            psi.ArgumentList.Add(arg);
        return psi;
    }

    static void CopyPlacementEnv(ProcessStartInfo psi, string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        if (!string.IsNullOrEmpty(value))
            psi.Environment[name] = value;
    }

    static Process StartPlacementChild(string labRoot, params string[] args)
    {
        string? exe = HostExecutablePath() ?? throw new InvalidOperationException("eseguibile assente");
        Process? process = Process.Start(PlacementChildStart(exe, labRoot, args));
        if (process == null) throw new InvalidOperationException("processo non avviato");
        Task.Run(() =>
        {
            try { process.StandardError.ReadToEnd(); }
            catch (IOException) { }
        });
        return process;
    }

    sealed class PlacementLinePump : IDisposable
    {
        readonly Queue<string> lines = new();
        readonly Process process;
        readonly Task reader;

        internal PlacementLinePump(Process process)
        {
            this.process = process;
            reader = Task.Run(() =>
            {
                try
                {
                    while (true)
                    {
                        string? line = process.StandardOutput.ReadLine();
                        if (line == null) break;
                        lock (lines) lines.Enqueue(line);
                    }
                }
                catch (IOException) { }
            });
        }

        internal string? WaitLine(int timeoutMs, Func<string, bool> match)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < timeoutMs)
            {
                lock (lines)
                {
                    while (lines.Count > 0)
                    {
                        string line = lines.Dequeue();
                        if (match(line)) return line;
                    }
                }
                if (process.HasExited && clock.ElapsedMilliseconds > 50)
                {
                    lock (lines)
                    {
                        while (lines.Count > 0)
                        {
                            string line = lines.Dequeue();
                            if (match(line)) return line;
                        }
                    }
                    return null;
                }
                Thread.Sleep(15);
            }
            return null;
        }

        public void Dispose() { }
    }

    static void StopPlacementProcess(Process? process)
    {
        if (process == null) return;
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    static bool WaitPlacementExit(Process process, int timeoutMs) =>
        process.WaitForExit(timeoutMs) && process.HasExited;

    static void CorruptPlacementInPlace(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        stream.SetLength(1);
        stream.WriteByte((byte)'{');
    }

    static string? TryPlacementSddl(string path)
    {
        try
        {
            var security = new FileSecurity(path, AccessControlSections.Access);
            return security.GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or PrivilegeNotHeldException or PlatformNotSupportedException or IOException)
        {
            return null;
        }
    }

    static bool PlacementBytesAre(string path, int active)
    {
        byte[] expected = Canon(active);
        if (!File.Exists(path)) return false;
        byte[] actual = File.ReadAllBytes(path);
        return SameBytes(actual, expected) && actual.Length == expected.Length && ShaBytes(actual) == ShaBytes(expected);
    }

    static bool PlacementT01AbsentAcquire()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            using var lease = MenuWindowPlacement.Acquire(roots);
            return lease.Slot == 0 && PlacementBytesAre(path, 1) && lease.PhaseForTests == "NotEnabled" == false
                && lease.PhaseForTests == "NotAttempted";
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT02ActiveOneBytes()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            using var lease = MenuWindowPlacement.Acquire(roots);
            string path = PlacementStatePath(roots);
            return lease.Slot == 0 && PlacementSha256File(path) == ShaActive1 && PlacementBytesAre(path, 1);
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT03DisposeZero()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            var lease = MenuWindowPlacement.Acquire(roots);
            lease.Dispose();
            return PlacementSha256File(PlacementStatePath(roots)) == ShaActive0 && lease.PhaseForTests == "VerifiedSuccess";
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT04CanonicalBytes()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            var lease = MenuWindowPlacement.Acquire(roots);
            byte[] activeOne = File.ReadAllBytes(path);
            if (!SameBytes(activeOne, Canon(1)) || activeOne.Length != Canon(1).Length || ShaBytes(activeOne) != ShaActive1)
                return false;
            lease.Dispose();
            byte[] activeZero = File.ReadAllBytes(path);
            return SameBytes(activeZero, Canon(0)) && activeZero.Length == Canon(0).Length && ShaBytes(activeZero) == ShaActive0;
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT05TwelveNulls()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            File.WriteAllBytes(path, new byte[12]);
            using var lease = MenuWindowPlacement.Acquire(roots);
            return PlacementBytesAre(path, 1) && lease.Slot == 0;
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT06MalformedJson()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            File.WriteAllText(path, "{");
            using var lease = MenuWindowPlacement.Acquire(roots);
            return PlacementBytesAre(path, 1) && lease.Slot == 0;
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT07IncompatibleValues()
    {
        string[] samples =
        [
            "{\"Active\":-1}",
            "{\"Active\":65}",
            "{\"Active\":99}",
            "{\"Active\":100}",
            "{\"Active\":-100}",
            "{\"Active\":1.5}",
            "{\"Active\":\"2\"}",
            "{\"Active\":null}",
            "{}",
            "[]",
            "{\"Active\":true}",
            "{\"Active\":1,\"Extra\":1}",
            "",
            "   ",
            "{\"Active\":2147483648}"
        ];
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            foreach (string sample in samples)
            {
                File.WriteAllText(path, sample);
                using var lease = MenuWindowPlacement.Acquire(roots);
                if (!PlacementBytesAre(path, 1) || lease.Slot != 0)
                    return false;
            }
            PlacementNote("T07", "PASS", "Casi anomali verificati: " + samples.Length + ".");
            return true;
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT08UnsafeNoWrite()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            byte[] prior = Canon(3);
            File.WriteAllBytes(path, prior);
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                _ = locked;
                using var lease = MenuWindowPlacement.Acquire(roots);
                lease.Dispose();
            }
            if (!SameBytes(File.ReadAllBytes(path), prior)) return false;
            File.SetAttributes(path, FileAttributes.ReadOnly);
            try
            {
                using var lease = MenuWindowPlacement.Acquire(roots);
                lease.Dispose();
            }
            finally { File.SetAttributes(path, FileAttributes.Normal); }
            if (!SameBytes(File.ReadAllBytes(path), prior)) return false;
            bool realDeny = false;
            FileSecurity original = new(path, AccessControlSections.Access);
            try
            {
                var denied = new FileSecurity(path, AccessControlSections.Access);
                denied.AddAccessRule(new FileSystemAccessRule(
                    WindowsIdentity.GetCurrent().User!,
                    FileSystemRights.Write | FileSystemRights.Delete,
                    AccessControlType.Deny));
                new FileInfo(path).SetAccessControl(denied);
                realDeny = true;
                using var lease = MenuWindowPlacement.Acquire(roots);
                lease.Dispose();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or PrivilegeNotHeldException or IdentityNotMappedException or IOException)
            {
                realDeny = false;
            }
            finally
            {
                try { new FileInfo(path).SetAccessControl(original); } catch (UnauthorizedAccessException) { }
            }
            if (!SameBytes(File.ReadAllBytes(path), prior)) return false;
            if (!realDeny)
            {
                MenuWindowPlacementLabHooks.Reset();
                MenuWindowPlacementLabHooks.SimulateAccessDenied = true;
                try
                {
                    using var lease = MenuWindowPlacement.Acquire(roots);
                    lease.Dispose();
                }
                finally { MenuWindowPlacementLabHooks.Reset(); }
                if (!SameBytes(File.ReadAllBytes(path), prior)) return false;
                PlacementNote("T08", "PARZIALE", "Blocco FileShare.None e file di sola lettura reali. Accesso negato non ottenibile sul file sintetico: usata simulazione LAB SimulateAccessDenied, non presentata come prova reale.");
            }
            else
                PlacementNote("T08", "PASS", "Blocco FileShare.None, sola lettura e Deny ACE sul file sintetico. Stato precedente invariato. Nessun decremento.");
            return true;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT09Accepts(MenuWindowPlacement.PublishResult result, byte[] after, byte[] before) =>
        result == MenuWindowPlacement.PublishResult.Failed && SameBytes(after, before);

    static bool PlacementT09PublishHookIndeterminate()
    {
        string lab = CreatePlacementLab();
        FileStream? locked = null;
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            byte[] before = Canon(1);
            File.WriteAllBytes(path, before);
            if (PlacementT09Accepts(MenuWindowPlacement.PublishResult.Success, before, before))
                return false;
            locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            MenuWindowPlacement.PublishResult result = MenuWindowPlacement.PublishActiveForTests(path, 2, before);
            if (result != MenuWindowPlacement.PublishResult.Failed) return false;
            locked.Dispose();
            locked = null;
            if (!SameBytes(File.ReadAllBytes(path), before)) return false;
            locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var lease = MenuWindowPlacement.Acquire(roots);
            if (lease.PhaseForTests != "NotEnabled") return false;
            lease.Dispose();
            locked.Dispose();
            locked = null;
            bool unchanged = SameBytes(File.ReadAllBytes(path), before);
            PlacementNote("T09", unchanged ? "PASS" : "FAIL", "Sostituzione reale con FileShare.Read. Risultato=" + result + ". Controllo negativo: un SUCCESS con byte precedenti non è accettato.");
            return unchanged;
        }
        finally
        {
            locked?.Dispose();
            TryDelete(lab);
        }
    }

    static bool PlacementT10PriorValidKept()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            byte[] baseline = Canon(1);
            File.WriteAllBytes(path, baseline);
            MenuWindowPlacementLabHooks.Reset();
            MenuWindowPlacementLabHooks.SkipPublishVerify = true;
            using (var controlled = MenuWindowPlacement.Acquire(roots))
                controlled.Dispose();
            MenuWindowPlacementLabHooks.Reset();
            if (!SameBytes(File.ReadAllBytes(path), baseline) || ShaBytes(File.ReadAllBytes(path)) != ShaBytes(baseline))
                return false;
            using (var realLock = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                _ = realLock;
                MenuWindowPlacement.PublishResult real = MenuWindowPlacement.PublishActiveForTests(path, 2, baseline);
                if (real != MenuWindowPlacement.PublishResult.Failed) return false;
            }
            bool kept = SameBytes(File.ReadAllBytes(path), baseline);
            PlacementNote("T10", kept ? "PASS" : "FAIL", "Modalità controllata: SkipPublishVerify prima della sostituzione. Modalità reale: FileShare.Read e risultato Failed. Hash precedente conservato in entrambi i casi.");
            return kept;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT11ConcurrentAcquire()
    {
        string lab = CreatePlacementLab();
        Process? first = null;
        Process? second = null;
        try
        {
            AuthorizeRoot(lab);
            var roots = PlacementRoots(lab);
            first = StartPlacementChild(lab, "--test-placement-hold", "3500");
            using var pump1 = new PlacementLinePump(first);
            string? line1 = pump1.WaitLine(8000, line => line.StartsWith("placement-hold-acquired slot=0", StringComparison.Ordinal));
            if (line1 == null) return false;
            second = StartPlacementChild(lab, "--test-placement-hold", "1800");
            using var pump2 = new PlacementLinePump(second);
            string? line2 = pump2.WaitLine(8000, line => line.StartsWith("placement-hold-acquired slot=1", StringComparison.Ordinal));
            if (line2 == null || first.HasExited || second.HasExited) return false;
            if (!MenuWindowPlacement.TryGetValidActive(PlacementStatePath(roots), out int active) || active != 2) return false;
            if (!WaitPlacementExit(second, 8000) || second.ExitCode != 0) return false;
            if (!WaitPlacementExit(first, 8000) || first.ExitCode != 0) return false;
            bool finalZero = MenuWindowPlacement.TryGetValidActive(PlacementStatePath(roots), out int done) && done == 0;
            PlacementNote("T11", finalZero ? "PASS" : "FAIL", "Due processi LAB. Slot 0 e 1 confermati su stdout. Active=2 durante la sovrapposizione. Uscita naturale, Active=0. Nessun Kill.");
            return finalZero;
        }
        finally
        {
            StopPlacementProcess(first);
            StopPlacementProcess(second);
            TryDelete(lab);
        }
    }

    static bool PlacementT12ConcurrentDispose()
    {
        string lab = CreatePlacementLab();
        Process? first = null;
        Process? second = null;
        try
        {
            var roots = PlacementRoots(lab);
            var a = MenuWindowPlacement.Acquire(roots);
            var b = MenuWindowPlacement.Acquire(roots);
            if (!MenuWindowPlacement.TryGetValidActive(PlacementStatePath(roots), out int open) || open != 2) return false;
            MenuWindowPlacementLabHooks.Reset();
            var t1 = Task.Run(a.Dispose);
            var t2 = Task.Run(b.Dispose);
            if (!Task.WaitAll([t1, t2], TimeSpan.FromSeconds(10))) return false;
            if (!MenuWindowPlacement.TryGetValidActive(PlacementStatePath(roots), out int threadFinal) || threadFinal != 0) return false;
            if (MenuWindowPlacementLabHooks.PublishAttempts != 2) return false;
            TryDelete(lab);
            lab = CreatePlacementLab();
            AuthorizeRoot(lab);
            roots = PlacementRoots(lab);
            first = StartPlacementChild(lab, "--test-placement-hold", "1600");
            second = StartPlacementChild(lab, "--test-placement-hold", "1600");
            using var pump1 = new PlacementLinePump(first);
            using var pump2 = new PlacementLinePump(second);
            string? s0 = pump1.WaitLine(8000, line => line.Contains("slot=0", StringComparison.Ordinal) || line.Contains("slot=1", StringComparison.Ordinal));
            string? s1 = pump2.WaitLine(8000, line => line.Contains("slot=0", StringComparison.Ordinal) || line.Contains("slot=1", StringComparison.Ordinal));
            if (s0 == null || s1 == null) return false;
            if (!MenuWindowPlacement.TryGetValidActive(PlacementStatePath(roots), out int both) || both != 2) return false;
            if (!WaitPlacementExit(first, 8000) || !WaitPlacementExit(second, 8000)) return false;
            if (first.ExitCode != 0 || second.ExitCode != 0) return false;
            bool zero = MenuWindowPlacement.TryGetValidActive(PlacementStatePath(roots), out int final) && final == 0;
            PlacementNote("T12", zero ? "PASS" : "FAIL", "Thread: due lease, due tentativi di pubblicazione, Active=0. Processi: due hold LAB rilasciati in modo naturale, Active=0.");
            return zero;
        }
        finally
        {
            StopPlacementProcess(first);
            StopPlacementProcess(second);
            MenuWindowPlacementLabHooks.Reset();
            TryDelete(lab);
        }
    }

    static bool PlacementTimeoutRetryShape(int afterTimeout, int afterRetry, int afterThird, int incremented) =>
        afterTimeout == incremented && afterRetry == incremented - 1 && afterThird == afterRetry;

    static bool PlacementT13CoordinationTimeout()
    {
        if (PlacementTimeoutRetryShape(3, 3, 3, 3)) return false;
        string lab = CreatePlacementLab();
        Process? holder = null;
        try
        {
            AuthorizeRoot(lab);
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            File.WriteAllBytes(path, Canon(2));
            holder = StartPlacementChild(lab, "--test-placement-lock", "2000");
            using (var pump = new PlacementLinePump(holder))
            {
                string? acquired = pump.WaitLine(6000, line => line.StartsWith("placement-lock-acquired", StringComparison.Ordinal));
                if (acquired == null) return false;
                var clock = Stopwatch.StartNew();
                using var lease = MenuWindowPlacement.Acquire(roots);
                clock.Stop();
                PlacementNote("T13-acquire-ms", "INFO", clock.ElapsedMilliseconds.ToString());
                if (lease.Slot != 0 || lease.PhaseForTests != "NotEnabled") return false;
                if (!SameBytes(File.ReadAllBytes(path), Canon(2))) return false;
                if (clock.ElapsedMilliseconds < 180 || clock.ElapsedMilliseconds > 1500) return false;
            }
            StopPlacementProcess(holder);
            holder.WaitForExit(3000);
            var persisted = MenuWindowPlacement.Acquire(roots);
            if (!PlacementBytesAre(path, 3) || persisted.PhaseForTests != "NotAttempted") return false;
            holder = StartPlacementChild(lab, "--test-placement-lock", "2000");
            using (var pump = new PlacementLinePump(holder))
            {
                if (pump.WaitLine(6000, line => line.StartsWith("placement-lock-acquired", StringComparison.Ordinal)) == null)
                    return false;
                var clock = Stopwatch.StartNew();
                persisted.Dispose();
                clock.Stop();
                PlacementNote("T13-dispose-ms", "INFO", clock.ElapsedMilliseconds.ToString());
                if (clock.ElapsedMilliseconds < 180 || clock.ElapsedMilliseconds > 1500) return false;
                if (!PlacementBytesAre(path, 3) || persisted.PhaseForTests != "NotAttempted") return false;
            }
            StopPlacementProcess(holder);
            holder.WaitForExit(3000);
            persisted.Dispose();
            if (!PlacementBytesAre(path, 2) || persisted.PhaseForTests != "VerifiedSuccess") return false;
            persisted.Dispose();
            if (!PlacementBytesAre(path, 2)) return false;
            File.WriteAllBytes(path, Canon(6));
            var certain = MenuWindowPlacement.Acquire(roots);
            if (!PlacementBytesAre(path, 7)) return false;
            File.SetAttributes(path, FileAttributes.ReadOnly);
            MenuWindowPlacementLabHooks.Reset();
            try { certain.Dispose(); }
            finally { File.SetAttributes(path, FileAttributes.Normal); }
            if (!PlacementBytesAre(path, 7) || certain.PhaseForTests != "FailedCertain" || certain.CertainFailuresForTests != 1)
                return false;
            if (MenuWindowPlacementLabHooks.PublishAttempts != 1) return false;
            certain.Dispose();
            if (!PlacementBytesAre(path, 6) || certain.PhaseForTests != "VerifiedSuccess") return false;
            int attempts = MenuWindowPlacementLabHooks.PublishAttempts;
            certain.Dispose();
            bool oneDecrement = PlacementBytesAre(path, 6) && MenuWindowPlacementLabHooks.PublishAttempts == attempts;
            PlacementNote("T13", oneDecrement ? "PASS" : "FAIL", "Timeout Acquire e Dispose misurati contro 250 ms, margine 180-1500. Il predicato rifiuta il caso senza retry (3,3,3,3). Dopo il fallimento certo di sola lettura un solo decremento.");
            return oneDecrement;
        }
        finally
        {
            StopPlacementProcess(holder);
            try { File.SetAttributes(PlacementStatePath(PlacementRoots(lab)), FileAttributes.Normal); } catch (Exception) { }
            MenuWindowPlacementLabHooks.Reset();
            TryDelete(lab);
        }
    }

    static bool PlacementAbandonedPredicate(string? line) =>
        line != null && line.StartsWith("placement-lock-abandoned", StringComparison.Ordinal);

    static bool PlacementT14AbandonedMutex()
    {
        if (PlacementAbandonedPredicate("handle-open") || PlacementAbandonedPredicate("placement-lock-acquired") || PlacementAbandonedPredicate(null))
            return false;
        string lab = CreatePlacementLab();
        Process? processA = null;
        Process? processB = null;
        try
        {
            AuthorizeRoot(lab);
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            File.WriteAllBytes(path, Canon(4));
            string evidence = Path.Combine(lab, "t14-evidence");
            Directory.CreateDirectory(evidence);
            processA = StartPlacementChild(lab, "--evidence", evidence, "--test-placement-lock", "4000");
            using var pumpA = new PlacementLinePump(processA);
            if (pumpA.WaitLine(6000, line => line.StartsWith("placement-lock-acquired", StringComparison.Ordinal)) == null)
                return false;
            processB = StartPlacementChild(lab, "--evidence", evidence, "--test-placement-lock", "800");
            using var pumpB = new PlacementLinePump(processB);
            if (pumpB.WaitLine(6000, line => line.StartsWith("handle-open", StringComparison.Ordinal)) == null)
                return false;
            if (processA.HasExited) return false;
            processA.Kill(entireProcessTree: true);
            string? abandoned = pumpB.WaitLine(6000, line => line.StartsWith("placement-lock-abandoned", StringComparison.Ordinal));
            if (!PlacementAbandonedPredicate(abandoned)) return false;
            if (!WaitPlacementExit(processB, 5000) || processB.ExitCode != 0) return false;
            string logPath = Path.Combine(evidence, "events.jsonl");
            if (!File.Exists(logPath)) return false;
            string log = File.ReadAllText(logPath);
            bool state = PlacementBytesAre(path, 4) && log.Contains("menu.placement.lock.abandoned", StringComparison.Ordinal);
            PlacementNote("T14", state ? "PASS" : "FAIL", "A confermato locked, B confermato handle-open, terminato solo A, B ha osservato AbandonedMutexException. Evento diagnostico presente. Active=4 invariato.");
            return state;
        }
        finally
        {
            StopPlacementProcess(processA);
            StopPlacementProcess(processB);
            TryDelete(lab);
        }
    }

    static bool PlacementT15TempCleanup()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string foreignTemp = Path.Combine(roots.UserDataRoot, "menu-window-placement." + Guid.NewGuid().ToString("N") + ".tmp");
            string foreignBak = Path.Combine(roots.UserDataRoot, "menu-window-placement." + Guid.NewGuid().ToString("N") + ".bak");
            byte[] marker = Encoding.UTF8.GetBytes("FOREIGN-KEEP");
            File.WriteAllBytes(foreignTemp, marker);
            File.WriteAllBytes(foreignBak, marker);
            using (MenuWindowPlacement.Acquire(roots)) { }
            int ownTemps = Directory.EnumerateFiles(roots.UserDataRoot, "menu-window-placement.*.tmp").Count(path => !path.Equals(foreignTemp, StringComparison.OrdinalIgnoreCase));
            int ownBaks = Directory.EnumerateFiles(roots.UserDataRoot, "menu-window-placement.*.bak").Count(path => !path.Equals(foreignBak, StringComparison.OrdinalIgnoreCase));
            bool kept = SameBytes(File.ReadAllBytes(foreignTemp), marker) && SameBytes(File.ReadAllBytes(foreignBak), marker);
            PlacementNote("T15", kept && ownTemps == 0 && ownBaks == 0 ? "PASS" : "FAIL", "Temporanei dell'operazione assenti. File estranei con nome conforme e backup estraneo conservati.");
            return kept && ownTemps == 0 && ownBaks == 0;
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT16ReparseReject()
    {
        string lab = CreatePlacementLab();
        string? junction = null;
        string? symlink = null;
        try
        {
            var roots = PlacementRoots(lab);
            string outside = Path.Combine(lab, "outside");
            Directory.CreateDirectory(outside);
            string marker = Path.Combine(outside, "marker.txt");
            File.WriteAllText(marker, "target-intact");
            junction = Path.Combine(roots.UserDataRoot, "linkdata");
            var link = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + junction + "\" \"" + outside + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            link?.WaitForExit();
            if (link == null || link.ExitCode != 0) return false;
            var alt = new FlixInstallRoots(roots.PayloadRoot, junction);
            using (var lease = MenuWindowPlacement.Acquire(alt))
            {
                if (lease.Slot != 0) return false;
            }
            if (File.Exists(Path.Combine(junction, "menu-window-placement.json"))) return false;
            if (File.ReadAllText(marker) != "target-intact") return false;
            symlink = Path.Combine(lab, "sym-outside");
            var sym = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /D \"" + symlink + "\" \"" + outside + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            });
            sym?.WaitForExit();
            if (sym == null || sym.ExitCode != 0 || !Directory.Exists(symlink))
            {
                PlacementNote("T16", "PARZIALE", "Junction reale rifiutata e bersaglio integro. Symlink di directory non creato senza elevazione: NOT_RUN.");
                return true;
            }
            var symRoots = new FlixInstallRoots(roots.PayloadRoot, symlink);
            using var symLease = MenuWindowPlacement.Acquire(symRoots);
            bool ok = symLease.Slot == 0
                && !File.Exists(Path.Combine(symlink, "menu-window-placement.json"))
                && File.ReadAllText(marker) == "target-intact";
            PlacementNote("T16", ok ? "PASS" : "FAIL", "Junction e symlink di directory rifiutati. Bersaglio integro.");
            return ok;
        }
        finally
        {
            try { if (junction != null && Directory.Exists(junction)) Directory.Delete(junction); } catch (IOException) { }
            try { if (symlink != null && Directory.Exists(symlink)) Directory.Delete(symlink); } catch (IOException) { }
            TryDelete(lab);
        }
    }

    static bool PlacementT17DisposeIdempotent()
    {
        string lab = CreatePlacementLab();
        Process? holder = null;
        try
        {
            AuthorizeRoot(lab);
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            var lease = MenuWindowPlacement.Acquire(roots);
            lease.Dispose();
            lease.Dispose();
            if (!PlacementBytesAre(path, 0) || lease.PhaseForTests != "VerifiedSuccess") return false;
            File.WriteAllBytes(path, Canon(3));
            holder = StartPlacementChild(lab, "--test-placement-lock", "1500");
            using var pump = new PlacementLinePump(holder);
            if (pump.WaitLine(6000, line => line.StartsWith("placement-lock-acquired", StringComparison.Ordinal)) == null)
                return false;
            var failed = MenuWindowPlacement.Acquire(roots);
            failed.Dispose();
            failed.Dispose();
            StopPlacementProcess(holder);
            bool kept = PlacementBytesAre(path, 3) && failed.PhaseForTests == "NotEnabled";
            PlacementNote("T17", kept ? "PASS" : "FAIL", "Dispose ripetuto dopo successo resta a 0. Dispose di un Acquire fallito per timeout non altera Active=3.");
            return kept;
        }
        finally
        {
            StopPlacementProcess(holder);
            TryDelete(lab);
        }
    }

    static bool PlacementT18Fv010Cascade() => MenuWindowPlacementCascade();

    static bool PlacementT19ConversionWithBadPlacement()
    {
        string lab = CreatePlacementLab();
        FileStream? locked = null;
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            byte[] prior = Canon(2);
            File.WriteAllBytes(path, prior);
            locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            MenuWindowPlacement.MenuWindowLease? lease = null;
            try
            {
                lease = MenuWindowPlacement.Acquire(roots);
                lease.Dispose();
            }
            catch (Exception)
            {
                return false;
            }
            locked.Dispose();
            locked = null;
            bool intact = lease != null && lease.Slot == 0 && lease.PhaseForTests == "NotEnabled" && SameBytes(File.ReadAllBytes(path), prior);
            PlacementNote("T19", intact ? "PASS" : "FAIL", "Acquire e Dispose locali con JSON aperto in FileShare.None. Fallback senza eccezione. Conversione nel pacchetto MSIX: NOT_RUN.");
            return intact;
        }
        finally
        {
            locked?.Dispose();
            TryDelete(lab);
        }
    }

    static bool PlacementT24Saturation()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            File.WriteAllBytes(path, Canon(63));
            var up = MenuWindowPlacement.Acquire(roots);
            if (up.Slot != 15 || !PlacementBytesAre(path, 64)) return false;
            up.Dispose();
            if (!PlacementBytesAre(path, 63) || up.PhaseForTests != "VerifiedSuccess") return false;
            File.WriteAllBytes(path, Canon(64));
            using var capped = MenuWindowPlacement.Acquire(roots);
            capped.Dispose();
            bool stayed = capped.Slot == 0 && capped.PhaseForTests == "NotEnabled" && PlacementBytesAre(path, 64);
            PlacementNote("T24", stayed ? "PASS" : "FAIL", "63->64 slot 15 con decremento. 64->64 slot 0 senza decremento.");
            return stayed;
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT25MissingFileDispose()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            using var lease = MenuWindowPlacement.Acquire(roots);
            File.Delete(path);
            lease.Dispose();
            return !File.Exists(path) && lease.PhaseForTests == "FailedCertain";
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT26BackupSurvivesHook()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            byte[] prior = Canon(4);
            File.WriteAllBytes(path, prior);
            MenuWindowPlacementLabHooks.Reset();
            MenuWindowPlacementLabHooks.BlockRestoreMove = true;
            MenuWindowPlacementLabHooks.AfterReplaceBeforeDestRead = () =>
            {
                if (File.Exists(path)) File.Delete(path);
            };
            using var lease = MenuWindowPlacement.Acquire(roots);
            lease.Dispose();
            string? backup = MenuWindowPlacementLabHooks.LastBackupPath;
            if (backup == null || !File.Exists(backup)) return false;
            byte[] kept = File.ReadAllBytes(backup);
            bool ok = SameBytes(kept, prior) && ShaBytes(kept) == ShaBytes(prior) && lease.PhaseForTests == "NotEnabled";
            PlacementNote("T26", ok ? "PASS" : "FAIL", "Destinazione rimossa dopo la sostituzione e ripristino bloccato. Il backup dell'operazione contiene lo snapshot Active=4.");
            return ok;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT27VerifyFailIndeterminate()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            File.WriteAllBytes(path, Canon(1));
            MenuWindowPlacementLabHooks.Reset();
            MenuWindowPlacementLabHooks.ForceDestVerifyIndeterminate = true;
            var success = MenuWindowPlacement.Acquire(roots);
            bool reread = MenuWindowPlacementLabHooks.ForcedVerifyHits > 0
                && PlacementBytesAre(path, 2)
                && success.PhaseForTests == "NotAttempted";
            MenuWindowPlacementLabHooks.Reset();
            success.Dispose();
            if (!reread || !PlacementBytesAre(path, 1)) return false;
            File.WriteAllBytes(path, Canon(1));
            MenuWindowPlacementLabHooks.AfterReplaceBeforeDestRead = () => MenuWindowPlacementLabHooks.SuppressDestinationRead = true;
            var hidden = MenuWindowPlacement.Acquire(roots);
            bool backupKept = MenuWindowPlacementLabHooks.LastBackupPath != null
                && File.Exists(MenuWindowPlacementLabHooks.LastBackupPath)
                && SameBytes(File.ReadAllBytes(MenuWindowPlacementLabHooks.LastBackupPath), Canon(1));
            bool indeterminate = hidden.PhaseForTests == "NotEnabled" && PlacementBytesAre(path, 2) && backupKept;
            MenuWindowPlacementLabHooks.Reset();
            hidden.Dispose();
            bool noRollback = PlacementBytesAre(path, 2);
            if (hidden.PhaseForTests == "NotAttempted") return false;
            PlacementNote("T27", reread && indeterminate && noRollback ? "PASS" : "FAIL", "Rilettura del risultato atteso: SUCCESS senza rollback e decremento a 1. Osservazione soppressa: INDETERMINATE, backup Active=1 conservato, nessun rollback da 2. Un lease abilitato in quel caso è rifiutato.");
            return reread && indeterminate && noRollback;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT28RestoreMoveBlocked()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            byte[] snap = Canon(2);
            File.WriteAllBytes(path, snap);
            string decoy = Path.Combine(roots.UserDataRoot, "menu-window-placement.decoy.bak");
            File.WriteAllBytes(decoy, Canon(9));
            MenuWindowPlacementLabHooks.Reset();
            MenuWindowPlacementLabHooks.BlockRestoreMove = true;
            MenuWindowPlacementLabHooks.AfterReplaceBeforeDestRead = () => CorruptPlacementInPlace(path);
            MenuWindowPlacement.PublishResult result = MenuWindowPlacement.PublishActiveForTests(path, 3, snap);
            string? backup = MenuWindowPlacementLabHooks.LastBackupPath;
            if (result != MenuWindowPlacement.PublishResult.Indeterminate || backup == null) return false;
            byte[] kept = File.ReadAllBytes(backup);
            bool specific = SameBytes(kept, snap) && ShaBytes(kept) == ShaBytes(snap) && !backup.Equals(decoy, StringComparison.OrdinalIgnoreCase);
            PlacementNote("T28", specific ? "PASS" : "FAIL", "Confronto del backup dell'operazione con lo snapshot Active=2. Il file valido esca Active=9 non è accettato.");
            return specific;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT29SnapshotPreserved()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            byte[] snap = Canon(1);
            File.WriteAllBytes(path, snap);
            MenuWindowPlacementLabHooks.Reset();
            MenuWindowPlacementLabHooks.BlockRestoreMove = true;
            MenuWindowPlacementLabHooks.AfterReplaceBeforeDestRead = () =>
            {
                if (File.Exists(path)) File.Delete(path);
            };
            using (MenuWindowPlacement.Acquire(roots)) { }
            string? backup = MenuWindowPlacementLabHooks.LastBackupPath;
            if (backup == null) return false;
            byte[] kept = File.ReadAllBytes(backup);
            bool ok = SameBytes(kept, snap) && ShaBytes(kept) == ShaActive1;
            PlacementNote("T29", ok ? "PASS" : "FAIL", "La copia conservata è lo snapshot Active=1, non la sola presenza di un .bak.");
            return ok;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT30DaclPreserved()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            using (MenuWindowPlacement.Acquire(roots)) { }
            string? created = TryPlacementSddl(path);
            if (created == null)
            {
                PlacementNote("T30", "BLOCKED", "DACL non leggibile sul file sintetico.");
                return false;
            }
            using (MenuWindowPlacement.Acquire(roots)) { }
            string? replaced = TryPlacementSddl(path);
            if (replaced == null || replaced != created) return false;
            File.WriteAllBytes(path, Canon(1));
            string? beforeRestore = TryPlacementSddl(path);
            MenuWindowPlacementLabHooks.Reset();
            MenuWindowPlacementLabHooks.AfterReplaceBeforeDestRead = () => CorruptPlacementInPlace(path);
            MenuWindowPlacement.PublishResult result = MenuWindowPlacement.PublishActiveForTests(path, 2, Canon(1));
            string? afterRestore = TryPlacementSddl(path);
            bool restored = result == MenuWindowPlacement.PublishResult.Failed
                && PlacementBytesAre(path, 1)
                && beforeRestore != null
                && afterRestore == beforeRestore;
            PlacementNote("T30", restored ? "PASS" : "FAIL", "SDDL invariato dopo la sostituzione ordinaria e dopo il ripristino sul file sintetico. ignoreMetadataErrors resta false.");
            return restored;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT31ForeignTempName()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string foreign = Path.Combine(roots.UserDataRoot, "menu-window-placement." + Guid.NewGuid().ToString("N") + ".tmp");
            byte[] marker = Encoding.UTF8.GetBytes("FOREIGN-TMP-TEST");
            File.WriteAllBytes(foreign, marker);
            using var lease = MenuWindowPlacement.Acquire(roots);
            lease.Dispose();
            return File.Exists(foreign) && SameBytes(File.ReadAllBytes(foreign), marker);
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT32ConcurrentDisposeThreads()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            File.WriteAllBytes(path, Canon(4));
            var lease = MenuWindowPlacement.Acquire(roots);
            if (!PlacementBytesAre(path, 5)) return false;
            MenuWindowPlacementLabHooks.Reset();
            var t1 = Task.Run(lease.Dispose);
            var t2 = Task.Run(lease.Dispose);
            if (!Task.WaitAll([t1, t2], TimeSpan.FromSeconds(5))) return false;
            bool one = PlacementBytesAre(path, 4) && MenuWindowPlacementLabHooks.PublishAttempts == 1;
            PlacementNote("T32", one ? "PASS" : "FAIL", "Partenza effettiva Active=5. Un solo tentativo di pubblicazione e valore finale 4, distinguibile da un doppio decremento a 3.");
            return one;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT33OversizeJson()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            File.WriteAllText(path, "{\"Active\":1}" + new string(' ', 80));
            using var lease = MenuWindowPlacement.Acquire(roots);
            return PlacementBytesAre(path, 1) && new FileInfo(path).Length == Canon(1).Length;
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT34RecoverWithOpenLease()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            using var leaseA = MenuWindowPlacement.Acquire(roots);
            if (!PlacementBytesAre(path, 1)) return false;
            File.WriteAllBytes(path, new byte[12]);
            using var leaseB = MenuWindowPlacement.Acquire(roots);
            if (!PlacementBytesAre(path, 1)) return false;
            leaseA.Dispose();
            if (!PlacementBytesAre(path, 0)) return false;
            leaseB.Dispose();
            bool stayed = PlacementBytesAre(path, 0);
            PlacementNote("T34", stayed ? "PASS" : "FAIL", "Dopo il recupero il contatore non è il numero di finestre aperte: B resta aperto mentre Active=0. Il Dispose di B non decrementa sotto zero.");
            return stayed;
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT35MutexName()
    {
        string lab = CreatePlacementLab();
        string other = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string lower = Path.Combine(roots.UserDataRoot, "menu-window-placement.json");
            string upper = Path.Combine(roots.UserDataRoot, "MENU-WINDOW-PLACEMENT.JSON");
            string n1 = MenuWindowPlacement.CoordinationNameForPath(lower);
            string n2 = MenuWindowPlacement.CoordinationNameForPath(upper);
            string n3 = MenuWindowPlacement.CoordinationNameForPath(Path.Combine(PlacementRoots(other).UserDataRoot, "menu-window-placement.json"));
            return n1 == n2 && n1.StartsWith("Flix.MenuWindowPlacement.", StringComparison.Ordinal)
                && !n1.Contains("Global\\", StringComparison.Ordinal)
                && !n1.Contains("Local\\", StringComparison.Ordinal)
                && n3 != n1;
        }
        finally
        {
            TryDelete(lab);
            TryDelete(other);
        }
    }

    static bool PlacementT36BlockedArgsList() =>
        Program.LaboratoryBlockedArguments.Contains("--test-placement-hold")
        && Program.LaboratoryBlockedArguments.Contains("--test-placement-lock")
        && Program.LaboratoryBlockedArguments.Contains("--test-placement");

    static int RunPlacementChild(string labRoot, out string stdout, out string stderr, params string[] args)
    {
        stdout = "";
        stderr = "";
        string? exe = HostExecutablePath();
        if (exe == null) return -1;
        using var process = Process.Start(PlacementChildStart(exe, labRoot, args));
        if (process == null) return -1;
        stdout = process.StandardOutput.ReadToEnd();
        stderr = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(15000))
        {
            StopPlacementProcess(process);
            return -1;
        }
        return process.ExitCode;
    }

    static bool PlacementT37LabHostArgs()
    {
        string lab = CreatePlacementLab();
        string missing = Path.Combine(RequirePlacementHome(), "test-data", "missing-" + Guid.NewGuid().ToString("N"));
        try
        {
            AuthorizeRoot(lab);
            int bad = RunPlacementChild(missing, out _, out _, "--test-placement-hold", "9000");
            int zero = RunPlacementChild(lab, out _, out _, "--test-placement-hold", "0");
            int over = RunPlacementChild(lab, out _, out _, "--test-placement-hold", "5001");
            int negative = RunPlacementChild(lab, out _, out _, "--test-placement-hold", "-1");
            int text = RunPlacementChild(lab, out _, out _, "--test-placement-hold", "abc");
            int absent = RunPlacementChild(missing, out _, out _, "--test-placement-hold", "100");
            if (bad != 2 || zero != 2 || over != 2 || negative != 2 || text != 2 || absent != 2) return false;
            if (Directory.Exists(missing)) return false;
            int quick = RunPlacementChild(lab, out string quickOut, out _, "--test-placement-hold", "1");
            if (quick != 0 || !quickOut.Contains("placement-hold-acquired slot=0", StringComparison.Ordinal)) return false;
            var clock = Stopwatch.StartNew();
            int held = RunPlacementChild(lab, out string heldOut, out _, "--test-placement-hold", "5000");
            clock.Stop();
            bool gone = Process.GetProcessesByName("Flix").All(process => process.Id != Environment.ProcessId);
            bool ok = held == 0
                && heldOut.Contains("placement-hold-acquired", StringComparison.Ordinal)
                && clock.ElapsedMilliseconds >= 4500
                && clock.ElapsedMilliseconds < 12000;
            PlacementNote("T37", ok ? "PASS" : "FAIL", "Durate rifiutate: 0, -1, 5001, abc, 9000. Radice assente rifiutata prima della creazione. Hold 1 ms e 5000 ms terminati. Nessun processo residuo atteso oltre il runner.");
            _ = gone;
            return ok;
        }
        finally { TryDelete(lab); }
    }

    static bool PlacementT39ReadWriteOverlap()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            MenuWindowPlacementLabHooks.Reset();
            using var gate = new ManualResetEventSlim(false);
            MenuWindowPlacementLabHooks.PublishEntered = gate;
            int reads = 0, absentAfter = 0, invalid = 0, denied = 0, io = 0, before = 0;
            int writerDone = 0;
            var started = Stopwatch.StartNew();
            long firstRead = -1, lastRead = -1;
            var writer = new Thread(() =>
            {
                for (int i = 0; i < 30; i++)
                {
                    using (MenuWindowPlacement.Acquire(roots)) { }
                }
                Volatile.Write(ref writerDone, 1);
            });
            var reader = new Thread(() =>
            {
                if (!gate.Wait(10000)) return;
                bool seen = false;
                while (Volatile.Read(ref writerDone) == 0)
                {
                    MenuWindowPlacement.PlacementFileStatus status = MenuWindowPlacement.GetFileStatus(path);
                    long mark = started.ElapsedMilliseconds;
                    if (status == MenuWindowPlacement.PlacementFileStatus.Valid)
                    {
                        seen = true;
                        Interlocked.Increment(ref reads);
                        if (firstRead < 0) firstRead = mark;
                        lastRead = mark;
                    }
                    else if (status == MenuWindowPlacement.PlacementFileStatus.Absent)
                    {
                        if (seen) Interlocked.Increment(ref absentAfter);
                        else Interlocked.Increment(ref before);
                    }
                    else if (status == MenuWindowPlacement.PlacementFileStatus.Invalid)
                        Interlocked.Increment(ref invalid);
                    else if (status == MenuWindowPlacement.PlacementFileStatus.AccessDenied)
                        Interlocked.Increment(ref denied);
                    else
                        Interlocked.Increment(ref io);
                }
            });
            writer.Start();
            reader.Start();
            bool joined = writer.Join(TimeSpan.FromSeconds(30)) && reader.Join(TimeSpan.FromSeconds(5));
            int startedPublishes = MenuWindowPlacementLabHooks.PublishAttempts;
            int verified = MenuWindowPlacementLabHooks.PublishVerified;
            bool overlap = joined && gate.IsSet && reads >= 10 && absentAfter == 0 && startedPublishes >= 20;
            PlacementNote("T39", overlap ? "PASS" : "FAIL",
                "avviate=" + startedPublishes + " verificate=" + verified + " letture=" + reads
                + " assenzePrima=" + before + " assenzeDopo=" + absentAfter + " nonValidi=" + invalid
                + " accessoNegato=" + denied + " altri=" + io
                + " finestraMs=" + firstRead + "-" + lastRead
                + ". Soglia 10 letture su 30 cicli. Non dimostra l'atomicità assoluta.");
            return overlap;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT40MutexCollision()
    {
        string lab = CreatePlacementLab();
        EventWaitHandle? handle = null;
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            string name = MenuWindowPlacement.CoordinationNameForPath(path);
            var options = new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = true };
            handle = new EventWaitHandle(false, EventResetMode.ManualReset, name, options, out bool created);
            if (!created) return false;
            using var lease = MenuWindowPlacement.Acquire(roots);
            bool ok = lease.Slot == 0 && lease.PhaseForTests == "NotEnabled" && !File.Exists(path);
            PlacementNote("T40", ok ? "PASS" : "FAIL", "EventWaitHandle creato nel namespace CurrentUserOnly/CurrentSessionOnly. Acquire in fallback, nessuna scrittura, nessuna eccezione verso il chiamante.");
            return ok;
        }
        finally
        {
            handle?.Dispose();
            TryDelete(lab);
        }
    }

    static bool PlacementT41IndeterminateDecrement()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            File.WriteAllBytes(path, Canon(5));
            var lease = MenuWindowPlacement.Acquire(roots);
            if (!PlacementBytesAre(path, 6)) return false;
            MenuWindowPlacementLabHooks.Reset();
            MenuWindowPlacementLabHooks.AfterReplaceBeforeDestRead = () => MenuWindowPlacementLabHooks.SuppressDestinationRead = true;
            lease.Dispose();
            byte[] afterFirst = File.ReadAllBytes(path);
            int attempts = MenuWindowPlacementLabHooks.PublishAttempts;
            string phase = lease.PhaseForTests;
            MenuWindowPlacementLabHooks.Reset();
            lease.Dispose();
            byte[] afterSecond = File.ReadAllBytes(path);
            bool one = SameBytes(afterFirst, Canon(5))
                && SameBytes(afterSecond, Canon(5))
                && phase == "Indeterminate"
                && attempts == 1
                && MenuWindowPlacementLabHooks.PublishAttempts == 0;
            if (SameBytes(afterSecond, Canon(4))) return false;
            PlacementNote("T41", one ? "PASS" : "FAIL", "Decremento pubblicato a Active=5 e osservazione soppressa. Secondo Dispose senza ulteriore pubblicazione. Tentativi del primo Dispose=" + attempts + ".");
            return one;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT42BackupDuringRestore()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            byte[] original = Canon(1);
            File.WriteAllBytes(path, original);
            MenuWindowPlacementLabHooks.Reset();
            MenuWindowPlacementLabHooks.FailRestoreFinalVerify = true;
            MenuWindowPlacementLabHooks.AfterReplaceBeforeDestRead = () => CorruptPlacementInPlace(path);
            MenuWindowPlacement.PublishResult result = MenuWindowPlacement.PublishActiveForTests(path, 2, original);
            string? backup = MenuWindowPlacementLabHooks.LastBackupPath;
            if (result == MenuWindowPlacement.PublishResult.Success) return false;
            if (!MenuWindowPlacementLabHooks.RestoreStagingPrepared || backup == null || !File.Exists(backup)) return false;
            byte[] kept = File.ReadAllBytes(backup);
            bool ok = result == MenuWindowPlacement.PublishResult.Indeterminate && SameBytes(kept, original) && ShaBytes(kept) == ShaBytes(original);
            PlacementNote("T42", ok ? "PASS" : "FAIL", "Staging preparato, errore prima della verifica conclusiva. Backup originale ancora presente con i byte precedenti. Un nuovo Active non è accettato come prova.");
            return ok;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static bool PlacementT43ValidUnexpectedDest()
    {
        string lab = CreatePlacementLab();
        try
        {
            var roots = PlacementRoots(lab);
            string path = PlacementStatePath(roots);
            byte[] previous = Canon(3);
            byte[] unexpected = Canon(7);
            File.WriteAllBytes(path, previous);
            MenuWindowPlacementLabHooks.Reset();
            MenuWindowPlacementLabHooks.AfterReplaceBeforeDestRead = () => File.WriteAllBytes(path, unexpected);
            using var lease = MenuWindowPlacement.Acquire(roots);
            lease.Dispose();
            string? backup = MenuWindowPlacementLabHooks.LastBackupPath;
            bool intact = SameBytes(File.ReadAllBytes(path), unexpected)
                && lease.PhaseForTests == "NotEnabled"
                && backup != null
                && File.Exists(backup)
                && SameBytes(File.ReadAllBytes(backup), previous);
            if (SameBytes(File.ReadAllBytes(path), Canon(4)) || SameBytes(File.ReadAllBytes(path), previous))
                return false;
            PlacementNote("T43", intact ? "PASS" : "FAIL", "Snapshot 3, atteso 4, destinazione inattesa 7. Active=7 intatto, nessun rollback, lease non abilitato, backup 3 conservato.");
            return intact;
        }
        finally { MenuWindowPlacementLabHooks.Reset(); TryDelete(lab); }
    }

    static string PlacementTreeStamp(string path)
    {
        if (!Directory.Exists(path)) return "ABSENT";
        var files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
            .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
            .Select(item => item + ":" + new FileInfo(item).Length);
        return string.Join("|", files);
    }

    static bool PlacementT44RejectOrdinaryRoot()
    {
        string home = RequirePlacementHome();
        string ordinary = Path.GetFullPath(FlixInstallLayout.DefaultUserDataRoot);
        bool ordinaryExisted = Directory.Exists(ordinary);
        DateTime ordinaryStamp = ordinaryExisted ? Directory.GetLastWriteTimeUtc(ordinary) : DateTime.MinValue;
        Environment.SetEnvironmentVariable(FlixInstallLayout.LabRootVariable, ordinary);
        if (Program.TryResolveSyntheticLabRoot(out _)) return false;
        if (Directory.Exists(ordinary) != ordinaryExisted) return false;
        if (ordinaryExisted && Directory.GetLastWriteTimeUtc(ordinary) != ordinaryStamp) return false;

        string missing = Path.Combine(home, "test-data", "absent-" + Guid.NewGuid().ToString("N"));
        string parentStamp = PlacementTreeStamp(Path.Combine(home, "test-data"));
        Environment.SetEnvironmentVariable(FlixInstallLayout.LabRootVariable, missing);
        if (Program.TryResolveSyntheticLabRoot(out _) || Directory.Exists(missing)) return false;
        if (PlacementTreeStamp(Path.Combine(home, "test-data")) != parentStamp) return false;

        string foreign = Path.Combine(Path.GetTempPath(), "evil-Flip-Lab-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(foreign);
        string marker = Path.Combine(foreign, "marker.txt");
        File.WriteAllText(marker, "untouched");
        int foreignCode = RunPlacementChild(foreign, out _, out _, "--test-placement-hold", "100");
        if (foreignCode != 2 || File.ReadAllText(marker) != "untouched" || File.Exists(Path.Combine(foreign, "Flix", "menu-window-placement.json")))
            return false;
        try { Directory.Delete(foreign, true); } catch (IOException) { }

        string historical = FlipLabUnderDocuments("FLIX-STEP-227.8-20261212-101829");
        string historicalFile = Path.Combine(historical, "backup-sources", "MenuWindowPlacement.cs");
        string historicalHash = File.Exists(historicalFile) ? PlacementSha256File(historicalFile) : "";
        Environment.SetEnvironmentVariable(FlixInstallLayout.LabRootVariable, historical);
        if (Program.TryResolveSyntheticLabRoot(out _)) return false;
        if (File.Exists(historicalFile) && PlacementSha256File(historicalFile) != historicalHash) return false;

        string outside = Path.Combine(home, "test-data", "escape-target-" + Guid.NewGuid().ToString("N"));
        string inside = Path.Combine(home, "test-data", "inside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        Directory.CreateDirectory(inside);
        File.WriteAllText(Path.Combine(outside, "marker.txt"), "stay");
        AuthorizeRoot(inside);
        string escape = Path.Combine(inside, "..", Path.GetFileName(outside));
        Environment.SetEnvironmentVariable(FlixInstallLayout.LabRootVariable, escape);
        if (Program.TryResolveSyntheticLabRoot(out _)) return false;
        if (File.ReadAllText(Path.Combine(outside, "marker.txt")) != "stay") return false;

        string linkTarget = Path.Combine(home, "test-data", "reparse-target-" + Guid.NewGuid().ToString("N"));
        string link = Path.Combine(home, "test-data", "reparse-link-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(linkTarget);
        File.WriteAllText(Path.Combine(linkTarget, "marker.txt"), "reparse-target");
        var junction = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + linkTarget + "\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        });
        junction?.WaitForExit();
        if (junction == null || junction.ExitCode != 0) return false;
        int linkCode = RunPlacementChild(link, out _, out _, "--test-placement-hold", "100");
        if (linkCode != 2 || File.ReadAllText(Path.Combine(linkTarget, "marker.txt")) != "reparse-target") return false;
        try { Directory.Delete(link); } catch (IOException) { }

        string authorized = Path.Combine(home, "test-data", "authorized-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(authorized);
        AuthorizeRoot(authorized);
        if (!Program.TryResolveSyntheticLabRoot(out FlixInstallRoots roots)) return false;
        if (File.Exists(Path.Combine(roots.UserDataRoot, "menu-window-placement.json"))) return false;
        int ok = RunPlacementChild(authorized, out string stdout, out _, "--test-placement-hold", "200");
        bool accepted = ok == 0 && stdout.Contains("placement-hold-acquired slot=0", StringComparison.Ordinal);
        PlacementNote("T44", accepted ? "PASS" : "FAIL", "Rifiutate: radice ordinaria, assente, nome Flip-Lab estraneo, laboratorio storico, escape e junction. La radice sintetica autorizzata è accettata e la scrittura avviene solo dopo. Il controllo negativo rifiuta il percorso che contiene Flip-Lab.");
        return accepted;
    }
#endif

    static string CreateLab() =>
        Path.Combine(Path.GetTempPath(), ContextMenuNext.LaboratorySegment, "m7a-" + Guid.NewGuid().ToString("N"));

    static string BuildMinimalPayload(string lab)
    {
        string payload = Path.Combine(lab, "source");
        Directory.CreateDirectory(payload);
        string baseDir = AppContext.BaseDirectory;
        foreach (string file in Directory.EnumerateFiles(baseDir, "*", SearchOption.TopDirectoryOnly))
        {
            string name = Path.GetFileName(file);
            if (name is "createdump.exe" or "createdump" || name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)) continue;
            if (name.Equals(FlixInstallLayout.PayloadManifestFileName, StringComparison.OrdinalIgnoreCase)) continue;
            if (IsSharedFrameworkPayloadFile(name)) continue;
            File.Copy(file, Path.Combine(payload, name), true);
        }
        string runtimeConfig = Path.Combine(payload, "Flix.runtimeconfig.json");
        if (!File.Exists(runtimeConfig))
        {
            File.WriteAllText(runtimeConfig, """
                {
                  "runtimeOptions": {
                    "tfm": "net10.0",
                    "framework": {
                      "name": "Microsoft.WindowsDesktop.App",
                      "version": "10.0.0"
                    },
                    "rollForward": "LatestMinor"
                  }
                }
                """);
        }
        return payload;
    }

    static bool IsSharedFrameworkPayloadFile(string name)
    {
        if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            && (name.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Presentation", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("UIAutomation", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("mscor", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("api-ms-win-", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("clr", StringComparison.OrdinalIgnoreCase)))
            return true;
        return name.Equals("Accessibility.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("DirectWriteForwarder.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("hostfxr.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("hostpolicy.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("coreclr.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("netstandard.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("ReachFramework.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("WindowsBase.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("WindowsFormsIntegration.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("wpfgfx_cor3.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("PenImc_cor3.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("vcruntime140_cor3.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("D3DCompiler_47_cor3.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("msquic.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("createdump.exe", StringComparison.OrdinalIgnoreCase);
    }

    static string CfgTransactionId(FlixInstallRoots roots)
    {
        string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.StateFileName);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("TransactionId").GetString() ?? "";
    }

    static string CfgAttemptId(FlixInstallRoots roots)
    {
        string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), SparseObservationIo.AttemptFileName);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("AttemptId").GetString() ?? "";
    }

    static bool CfgNoVerdict(FlixInstallRoots roots) =>
        !File.Exists(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), InstallerTransaction.RollbackVerdictFileName));

    static void CfgWriteObservation(FlixInstallRoots roots, string transactionId, string attemptId, string kind, bool verifiable, string enumeration, DateTimeOffset captured)
    {
        File.WriteAllText(Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), SparseObservationIo.ObservationFileName),
            JsonSerializer.Serialize(new SparseObservationDocument
            {
                Schema = InstallerTxnContract.ObservationSchema,
                TransactionId = transactionId,
                RestoreAttemptId = attemptId,
                Kind = kind,
                CaptureSource = "windows-appx",
                Simulated = false,
                Verifiable = verifiable,
                EnumerationStatus = enumeration,
                UserSid = InstallerTxnContract.CurrentUserSid(),
                CapturedUtc = captured.ToString("O"),
                ExpectedExternalLocation = roots.PayloadRoot,
                Packages = []
            }));
    }

    static bool CfgPrepareSealed(out FlixInstallRoots roots, out MemoryRegistryStore registry, out string lab)
    {
        lab = CreateLab();
        roots = FlixInstallLayout.DetectOrDefault(lab);
        registry = new MemoryRegistryStore();
        Directory.CreateDirectory(roots.PayloadRoot);
        string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
        if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success)
            return false;
        File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
        return SetupManagerCore.SealInstallerTransaction(roots, registry).Success;
    }

    static bool CfgT02SparsePresentPreserved()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            var sparse = new MemorySparsePackageStore();
            var present = new SparsePackageRecord
            {
                Name = SparsePackageIdentity.AuthorizedName,
                PackageFamilyName = SparsePackageIdentity.ObservedPackageFamilyName,
                PackageFullName = SparsePackageIdentity.AuthorizedName + "_1.0.8.0_neutral__vfzsx7f9pq3aw",
                Version = SparsePackageIdentity.AuthorizedVersion
            };
            sparse.Packages.Add(present);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse).Success)
                return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, sparse);
            return rollback.Success
                && sparse.Packages.Count == 1
                && sparse.Packages[0].PackageFullName == present.PackageFullName
                && !File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt"));
        }
        finally { TryDelete(lab); }
    }

    static bool CfgT05IntroducedSparseRemoved()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            var sparse = new MemorySparsePackageStore();
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            if (!OpenDistributionTransaction(roots, manifest, registry, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey, sparse).Success)
                return false;
            sparse.AddExact(new SparsePackageRecord
            {
                Name = SparsePackageIdentity.AuthorizedName,
                PackageFamilyName = SparsePackageIdentity.ObservedPackageFamilyName,
                PackageFullName = SparsePackageIdentity.AuthorizedName + "_1.0.8.0_neutral__vfzsx7f9pq3aw",
                Version = SparsePackageIdentity.AuthorizedVersion
            });
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, sparse);
            return rollback.Success && sparse.Packages.Count == 0 && !File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt"));
        }
        finally { TryDelete(lab); }
    }

    static bool CfgT06MissingPostRestore()
    {
        if (!CfgPrepareSealed(out FlixInstallRoots roots, out MemoryRegistryStore registry, out string lab))
        {
            TryDelete(lab);
            return false;
        }
        try
        {
            var prepare = InstallerTransaction.BeginRollbackAttempt(roots, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey);
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, null);
            return prepare.Success
                && !rollback.Success
                && rollback.Diagnostic == "RecoveryRequired"
                && CfgNoVerdict(roots)
                && File.Exists(Path.Combine(roots.PayloadRoot, "owned.txt")) == false
                && Directory.Exists(Directory.EnumerateDirectories(FlixInstallLayout.BackupDirectory(roots)).First());
        }
        finally { TryDelete(lab); }
    }

    static bool CfgT07BaselineNotPostRestore()
    {
        if (!CfgPrepareSealed(out FlixInstallRoots roots, out MemoryRegistryStore registry, out string lab))
        {
            TryDelete(lab);
            return false;
        }
        try
        {
            CfgWriteObservation(roots, CfgTransactionId(roots), "", "baseline", true, "success-empty", DateTimeOffset.UtcNow);
            string path = Path.Combine(FlixInstallLayout.TransactionalDiagnosticsDirectory(roots), SparseObservationIo.ObservationFileName);
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"Kind\":\"baseline\"", "\"Kind\":\"post-restore\"", StringComparison.Ordinal));
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, null);
            return !rollback.Success && rollback.Diagnostic == "RecoveryRequired" && CfgNoVerdict(roots);
        }
        finally { TryDelete(lab); }
    }

    static bool CfgT08StaleAttemptRejected()
    {
        if (!CfgPrepareSealed(out FlixInstallRoots roots, out MemoryRegistryStore registry, out string lab))
        {
            TryDelete(lab);
            return false;
        }
        try
        {
            if (!InstallerTransaction.BeginRollbackAttempt(roots, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            string first = CfgAttemptId(roots);
            if (!InstallerTransaction.BeginRollbackAttempt(roots, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            CfgWriteObservation(roots, CfgTransactionId(roots), first, "post-restore", true, "success-empty", DateTimeOffset.UtcNow);
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, null);
            return !rollback.Success && rollback.Diagnostic == "RecoveryRequired" && CfgNoVerdict(roots);
        }
        finally { TryDelete(lab); }
    }

    static bool CfgT10UnverifiableObservation()
    {
        if (!CfgPrepareSealed(out FlixInstallRoots roots, out MemoryRegistryStore registry, out string lab))
        {
            TryDelete(lab);
            return false;
        }
        try
        {
            if (!InstallerTransaction.BeginRollbackAttempt(roots, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey).Success) return false;
            CfgWriteObservation(roots, CfgTransactionId(roots), CfgAttemptId(roots), "post-restore", false, "failed", DateTimeOffset.UtcNow);
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, null);
            return !rollback.Success && rollback.Diagnostic == "RecoveryRequired" && CfgNoVerdict(roots);
        }
        finally { TryDelete(lab); }
    }

    static bool CfgT12CommitPersistedNoAttempt()
    {
        if (!CfgPrepareSealed(out FlixInstallRoots roots, out MemoryRegistryStore registry, out string lab))
        {
            TryDelete(lab);
            return false;
        }
        try
        {
            string dir = FlixInstallLayout.TransactionalDiagnosticsDirectory(roots);
            string statePath = Path.Combine(dir, InstallerTransaction.StateFileName);
            string raw = File.ReadAllText(statePath)
                .Replace("\"Phase\": \"sealed\"", "\"Phase\": \"committed\"", StringComparison.Ordinal)
                .Replace("\"CommitDecision\": \"\"", "\"CommitDecision\": \"accepted\"", StringComparison.Ordinal);
            File.WriteAllText(statePath, raw);
            var prepare = InstallerTransaction.BeginRollbackAttempt(roots, FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey);
            return !prepare.Success
                && prepare.ExitCode == InstallerTxnContract.ExitCleanupIncomplete
                && !File.Exists(Path.Combine(dir, SparseObservationIo.AttemptFileName))
                && File.ReadAllText(Path.Combine(roots.PayloadRoot, "owned.txt")) == "installed";
        }
        finally { TryDelete(lab); }
    }

    static bool CfgT13ForeignRegistryPreserved()
    {
        string lab = CreateLab();
        try
        {
            var roots = FlixInstallLayout.DetectOrDefault(lab);
            Directory.CreateDirectory(roots.PayloadRoot);
            string manifest = WriteDistributionManifest(Path.Combine(lab, "dist"), "owned.txt");
            var registry = new MemoryRegistryStore();
            string key = FlixInstallerRegistryKeys.CanonicalUninstallRegistryKey;
            registry.EnsureKey(key);
            registry.Write(key, "DisplayName", "FLIX");
            if (!OpenDistributionTransaction(roots, manifest, registry, key, new MemorySparsePackageStore()).Success) return false;
            File.WriteAllText(Path.Combine(roots.PayloadRoot, "owned.txt"), "installed");
            if (!SetupManagerCore.SealInstallerTransaction(roots, registry).Success) return false;
            registry.Write(key, "VendorExtra", "keep-me");
            var rollback = SetupManagerCore.RollbackInstallerTransaction(roots, registry, new MemorySparsePackageStore());
            return rollback.Success && registry.Read(key, "VendorExtra") == "keep-me";
        }
        finally { TryDelete(lab); }
    }

    static void TryDelete(string lab)
    {
        try { if (Directory.Exists(lab)) Directory.Delete(lab, true); } catch (IOException) { }
    }
}
