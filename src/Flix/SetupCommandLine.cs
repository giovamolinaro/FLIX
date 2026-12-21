using System.IO;
using System.Text.Json;

namespace Flix;

internal static class SetupCommandLine
{
    internal static bool TryHandle(string[] args, out int exitCode)
    {
        exitCode = 0;
        if (args.Length == 0) return false;
        string? command = args.FirstOrDefault(arg =>
            arg.StartsWith("--setup-", StringComparison.Ordinal)
            || arg is "--bootstrap-dotnet" or "--validate-engine-catalog" or "--describe-explorer-command"
            || arg is "--setup-clean-owned-user-data" or "--setup-explorer-menu-guide"
            || arg.StartsWith("--setup-installer-txn-", StringComparison.Ordinal)
            || arg is "--setup-prune-uninstall-residuals" or "--setup-uninstall-prepare-restore" or "--setup-recovery-host-admit");
        if (command == null) return false;

        try
        {
            exitCode = command switch
            {
                "--setup-install" => RunInstall(args),
                "--setup-configure" => RunConfigure(args),
                "--setup-update" => RunUpdate(args),
                "--setup-repair" => RunRepair(args),
                "--setup-uninstall" => RunUninstall(args),
                "--setup-clean-owned-user-data" => RunCleanOwnedUserData(args),
                "--setup-menus" => RunMenus(args),
                "--setup-status" => RunStatus(args),
                "--bootstrap-dotnet" => RunBootstrap(args),
                "--validate-engine-catalog" => RunValidateCatalog(args),
                "--describe-explorer-command" => RunDescribeExplorer(args),
                "--setup-explorer-menu-guide" => RunExplorerMenuGuide(args),
                "--setup-installer-txn-begin" => RunInstallerTxnBegin(args),
                "--setup-installer-txn-seal" => RunInstallerTxnSeal(args),
                "--setup-installer-txn-commit" => RunInstallerTxnCommit(args),
                "--setup-installer-txn-rollback-prepare" => RunInstallerTxnRollbackPrepare(args),
                "--setup-installer-txn-rollback" => RunInstallerTxnRollback(args),
                "--setup-installer-txn-uninstall-commit" => RunInstallerTxnUninstallCommit(args),
                "--setup-prune-uninstall-residuals" => RunPruneUninstallResiduals(args),
                "--setup-uninstall-prepare-restore" => RunUninstallPrepareRestore(args),
                "--setup-recovery-host-admit" => RunRecoveryHostAdmit(args),
                _ => Unknown(command)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            exitCode = 1;
        }
        return true;
    }

    static int Unknown(string command)
    {
        Console.Error.WriteLine("Comando setup sconosciuto: " + command);
        return 1;
    }

    static int RunInstall(string[] args)
    {
        string source = Required(args, "--source-payload");
        var roots = RootsFromArgs(args);
        bool skipRegistry = HasFlag(args, "--skip-registry");
        bool activateMenus = !HasFlag(args, "--no-menus");
        IRegistryStore? registry = skipRegistry ? null : new HkcuRegistryStore();
        bool simulateMenuFailure = false;
#if FLIX_LAB
        simulateMenuFailure = HasFlag(args, "--simulate-menu-registration-failure");
#endif
        var result = SetupManagerCore.Install(roots, source, registry, activateMenus, simulateMenuFailure);
        return Emit(result, "setup-install", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunConfigure(string[] args)
    {
        var roots = RootsFromArgs(args);
        string? payload = Optional(args, "--payload-root");
        if (!string.IsNullOrWhiteSpace(payload))
            roots = new FlixInstallRoots(Path.GetFullPath(payload), roots.UserDataRoot);
        bool skipRegistry = HasFlag(args, "--skip-registry");
        bool activateMenus = !HasFlag(args, "--no-menus");
        IRegistryStore? registry = skipRegistry ? null : new HkcuRegistryStore();
        bool simulateMenuFailure = false;
#if FLIX_LAB
        simulateMenuFailure = HasFlag(args, "--simulate-menu-registration-failure")
            || string.Equals(Environment.GetEnvironmentVariable("FLIX_LAB_INJECT_FAULT"), "configure", StringComparison.OrdinalIgnoreCase);
#endif
        var result = SetupManagerCore.ConfigureInPlace(roots, registry, activateMenus, simulateMenuFailure);
        return Emit(result, "setup-configure", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunUpdate(string[] args)
    {
        string source = Required(args, "--source-payload");
        var roots = RootsFromArgs(args);
        bool skipRegistry = HasFlag(args, "--skip-registry");
        IRegistryStore? registry = skipRegistry ? null : new HkcuRegistryStore();
        var result = SetupManagerCore.Update(roots, source, registry);
        return Emit(result, "setup-update", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunRepair(string[] args)
    {
        string source = Required(args, "--source-payload");
        var roots = RootsFromArgs(args);
        bool skipRegistry = HasFlag(args, "--skip-registry");
        IRegistryStore? registry = skipRegistry ? null : new HkcuRegistryStore();
        var result = SetupManagerCore.Repair(roots, source, registry);
        return Emit(result, "setup-repair", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunUninstall(string[] args)
    {
        var roots = RootsFromArgs(args);
        bool skipRegistry = HasFlag(args, "--skip-registry");
        bool removePrefs = HasFlag(args, "--remove-preferences");
        bool removeLogs = HasFlag(args, "--remove-logs");
        bool removeOwnedUserData = HasFlag(args, "--remove-owned-user-data");
        bool deferPayload = HasFlag(args, "--defer-payload-file-removal");
        string? source = Optional(args, "--source-payload");
        IRegistryStore? registry = skipRegistry ? null : new HkcuRegistryStore();
        var result = SetupManagerCore.Uninstall(roots, registry, removePrefs, removeLogs, source == null ? null : Path.GetFullPath(source), removeOwnedUserData, deferPayload);
        return Emit(result, "setup-uninstall", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunCleanOwnedUserData(string[] args)
    {
        var roots = RootsFromArgs(args);
        bool removeLogs = HasFlag(args, "--remove-logs");
        var result = SetupManagerCore.CleanOwnedUserData(roots, removeLogs);
        return Emit(result, roots);
    }

    static int RunMenus(string[] args)
    {
        string mode = OptionValue(args, "--setup-menus");
        var roots = RootsFromArgs(args);
        bool skipRegistry = HasFlag(args, "--skip-registry");
        if (mode.Equals("status", StringComparison.OrdinalIgnoreCase))
        {
            var status = SetupManagerCore.DescribeContextMenus(roots);
            Console.WriteLine(status.Message);
            return status.Success ? 0 : 1;
        }

        if (skipRegistry)
        {
            bool enable = mode.Equals("enable", StringComparison.OrdinalIgnoreCase)
                || mode.Equals("reinstall", StringComparison.OrdinalIgnoreCase);
            if (mode.Equals("disable", StringComparison.OrdinalIgnoreCase)) enable = false;
            var markerOnly = SetupManagerCore.SetContextMenusMarkerOnly(roots, enable);
            return Emit(markerOnly, roots);
        }
        IRegistryStore registry = new HkcuRegistryStore();
        SetupOperationResult result = mode.ToLowerInvariant() switch
        {
            "enable" => SetupManagerCore.SetContextMenus(roots, true, registry),
            "disable" => SetupManagerCore.SetContextMenus(roots, false, registry),
            "reinstall" => SetupManagerCore.ReinstallContextMenus(roots, registry),
            _ => new SetupOperationResult { Success = false, Message = "Modalità menu non valida: " + mode }
        };
        return Emit(result, roots);
    }

    static int RunStatus(string[] args)
    {
        var roots = RootsFromArgs(args);
        Console.WriteLine(SetupManagerCore.DescribeStatus(roots));
        return 0;
    }

    static int RunBootstrap(string[] args)
    {
        var roots = RootsFromArgs(args);
        bool simulate = HasFlag(args, "--simulate-only");
        bool acquire = HasFlag(args, "--acquire");
        if (acquire && !simulate)
        {
            var acquired = DotNetBootstrap.TryAcquirePrivateRuntime(roots, out string? error);
            if (!acquired)
            {
                Console.Error.WriteLine(error ?? "Acquisizione runtime fallita.");
                return 1;
            }
        }
        var plan = DotNetBootstrap.Resolve(roots, simulateAcquisitionOnly: simulate && !acquire);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            plan.Resolution,
            plan.Message,
            plan.HostPath,
            plan.DotNetRootX64,
            plan.SimulatedAcquisition
        }));
        return plan.Resolution is DotNetRuntimeResolution.Incompatible or DotNetRuntimeResolution.InstallFailed ? 1 : 0;
    }

    static int RunDescribeExplorer(string[] args)
    {
        var roots = RootsFromArgs(args);
        string format = OptionValue(args, "--format");
        string? privateHost = Optional(args, "--private-runtime-host");
        string exe = Path.Combine(roots.PayloadRoot, "Flix.exe");
        var store = new MemoryRegistryStore();
        string command = DotNetBootstrap.FormatExplorerCommand(roots, exe, format, privateHost);
        store.Write(@"Flix.SimulatedStore\ExplorerCommand", "", command);
        Console.WriteLine(store.Read(@"Flix.SimulatedStore\ExplorerCommand", ""));
        Console.WriteLine("STORE=simulated");
        return 0;
    }

    static int RunValidateCatalog(string[] args)
    {
        string? path = Optional(args, "--catalog");
        var doc = EngineCatalogContract.Load(path);
        EngineCatalogContract.Validate(doc);
        Console.WriteLine("Catalogo motori valido: " + doc.Engines.Length + " motori.");
        return 0;
    }

    static SetupOperationResult? RejectSkipRegistryProductiveTxn(string[] args)
    {
        if (!HasFlag(args, "--skip-registry")) return null;
        return new SetupOperationResult
        {
            Success = false,
            Diagnostic = "OwnershipConflict",
            Message = "Il bypass --skip-registry non è consentito nel percorso transazionale installer produttivo schema 2."
                + Environment.NewLine + "DIAGNOSTIC=OwnershipConflict"
        };
    }

    static int RunInstallerTxnBegin(string[] args)
    {
        var roots = PayloadRoots(args);
        string? manifest = Optional(args, "--distribution-manifest");
        if (!string.IsNullOrWhiteSpace(manifest))
        {
            var skipRejected = RejectSkipRegistryProductiveTxn(args);
            if (skipRejected != null)
                return Emit(skipRejected, "installer-txn-begin", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
            IRegistryStore registry = new HkcuRegistryStore();
            var opened = SetupManagerCore.BeginInstallerTransaction(
                roots,
                Path.GetFullPath(manifest),
                Optional(args, "--distribution-sha"),
                registry,
                Optional(args, "--uninstall-key"),
                resumeTransactionId: Optional(args, "--resume-transaction-id"));
            return Emit(opened, "installer-txn-begin", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
        }
        return Emit(SetupManagerCore.BeginInstallerTransaction(roots), "installer-txn-begin", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunInstallerTxnSeal(string[] args)
    {
        var roots = PayloadRoots(args);
        var cliKeyCheck = InstallerTransaction.ValidateInstallerCliUninstallKey(roots, Optional(args, "--uninstall-key"));
        if (cliKeyCheck != null)
            return Emit(cliKeyCheck, "installer-txn-seal", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
        var skipRejected = RejectSkipRegistryProductiveTxn(args);
        if (skipRejected != null)
            return Emit(skipRejected, "installer-txn-seal", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
        IRegistryStore registry = new HkcuRegistryStore();
        return Emit(SetupManagerCore.SealInstallerTransaction(roots, registry), "installer-txn-seal", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunInstallerTxnCommit(string[] args)
    {
        var roots = PayloadRoots(args);
        return Emit(SetupManagerCore.CommitInstallerTransaction(roots, registry: new HkcuRegistryStore()), "installer-txn-commit", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunInstallerTxnUninstallCommit(string[] args)
    {
        var roots = PayloadRoots(args);
        return Emit(SetupManagerCore.CommitUninstallTransaction(roots), "installer-txn-uninstall-commit", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunInstallerTxnRollbackPrepare(string[] args)
    {
        var roots = PayloadRoots(args);
        return Emit(InstallerTransaction.BeginRollbackAttempt(roots, Optional(args, "--uninstall-key")), "installer-txn-rollback-prepare", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunInstallerTxnRollback(string[] args)
    {
        var roots = PayloadRoots(args);
        var cliKeyCheck = InstallerTransaction.ValidateInstallerCliUninstallKey(roots, Optional(args, "--uninstall-key"));
        if (cliKeyCheck != null)
            return Emit(cliKeyCheck, "installer-txn-rollback", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
        var skipRejected = RejectSkipRegistryProductiveTxn(args);
        if (skipRejected != null)
            return Emit(skipRejected, "installer-txn-rollback", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
        IRegistryStore registry = new HkcuRegistryStore();
        return Emit(SetupManagerCore.RollbackInstallerTransaction(roots, registry), "installer-txn-rollback", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunUninstallPrepareRestore(string[] args)
    {
        var roots = PayloadRoots(args);
        bool skipRegistry = HasFlag(args, "--skip-registry");
        IRegistryStore? registry = skipRegistry ? null : new HkcuRegistryStore();
        return Emit(SetupManagerCore.RestoreUninstallPrepare(roots, registry), "setup-uninstall-prepare-restore", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunRecoveryHostAdmit(string[] args)
    {
        var roots = PayloadRoots(args);
        string destination = Required(args, "--recovery-host");
        return Emit(InstallerTransaction.AdmitRecoveryHost(roots, destination), "setup-recovery-host-admit", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static int RunPruneUninstallResiduals(string[] args)
    {
        var roots = PayloadRoots(args);
        bool removeLogs = HasFlag(args, "--remove-logs");
        var result = SetupManagerCore.PruneUninstallResiduals(roots, removeLogs);
        if (removeLogs && result.Success)
        {
            Console.WriteLine(result.Message);
            return 0;
        }
        return Emit(result, "setup-prune-uninstall-residuals", Environment.ProcessPath ?? "Flix", JoinArgs(args), roots);
    }

    static FlixInstallRoots PayloadRoots(string[] args)
    {
        var roots = RootsFromArgs(args);
        string? payload = Optional(args, "--payload-root");
        if (!string.IsNullOrWhiteSpace(payload))
            roots = new FlixInstallRoots(Path.GetFullPath(payload), roots.UserDataRoot);
        return roots;
    }

    static int RunExplorerMenuGuide(string[] args)
    {
        var roots = RootsFromArgs(args);
        if (HasFlag(args, "--dismiss"))
        {
            ExplorerMenuPlacementGuide.Dismiss(roots);
            return 0;
        }
        string? outPath = Optional(args, "--guide-out");
        if (string.IsNullOrWhiteSpace(outPath))
        {
            Console.Error.WriteLine("Manca --guide-out per la guida menu.");
            return 2;
        }
        string? culture = Optional(args, "--guide-culture");
        return ExplorerMenuPlacementGuide.TryWriteInstallerGuide(roots, Path.GetFullPath(outPath), culture) ? 0 : 3;
    }

    static int Emit(SetupOperationResult result, FlixInstallRoots roots) =>
        Emit(result, "setup", Environment.ProcessPath ?? "Flix", "", roots);

    static int Emit(SetupOperationResult result, string phase, string process, string arguments, FlixInstallRoots roots)
    {
        if (result.Success) Console.WriteLine(result.Message);
        else Console.Error.WriteLine(result.Message);
        int code = result.ExitCode != 0
            ? result.ExitCode
            : (result.Success ? InstallerTxnContract.ExitOk : InstallerTxnContract.ExitFromDiagnostic(result.Diagnostic, result.Success));
        try
        {
            InstallerDiagnostic.Append(roots, phase, Path.GetFileName(process), arguments, code, result.Success, result.Diagnostic);
        }
        catch (IOException) { }
        return code;
    }

    static string JoinArgs(string[] args)
    {
        var redacted = args.Where(a => !a.Contains('@', StringComparison.Ordinal) && !a.Contains("token", StringComparison.OrdinalIgnoreCase)).ToArray();
        return string.Join(' ', redacted);
    }

    static SetupOperationResult Fail(string message) => new() { Success = false, Message = message };

    static FlixInstallRoots RootsFromArgs(string[] args)
    {
#if FLIX_LAB
        string? lab = Optional(args, "--lab-root");
        if (!string.IsNullOrWhiteSpace(lab)) return FlixInstallLayout.DetectOrDefault(lab);
#endif
        string? payload = Optional(args, "--payload-root");
        string? data = Optional(args, "--userdata-root");
        if (!string.IsNullOrWhiteSpace(payload) && !string.IsNullOrWhiteSpace(data))
            return new FlixInstallRoots(Path.GetFullPath(payload), Path.GetFullPath(data));
        return FlixInstallLayout.DetectOrDefault(null);
    }

    static bool HasFlag(string[] args, string flag) => args.Contains(flag, StringComparer.Ordinal);

    static string Required(string[] args, string option)
    {
        int index = Array.IndexOf(args, option);
        if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException("Manca il valore per " + option + ".");
        return Path.GetFullPath(args[index + 1]);
    }

    static string? Optional(string[] args, string option)
    {
        int index = Array.IndexOf(args, option);
        if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            return null;
        return args[index + 1];
    }

    static string OptionValue(string[] args, string option)
    {
        int index = Array.IndexOf(args, option);
        if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Manca la modalità per " + option + ".");
        return args[index + 1];
    }

}