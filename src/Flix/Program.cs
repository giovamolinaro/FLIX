using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows;

namespace Flix;

internal static class Program
{
    internal static readonly string[] LaboratoryBlockedArguments =
    [
        "--preview-menu-progress",
        "--test-input",
        "--test-conversions",
        "--lab-root",
        "--install-context-menu-preview",
        "--remove-context-menu-preview",
        "--simulate-menu-registration-failure",
        "--evidence",
        "--test-diagnostics",
        "--test-placement-hold",
        "--test-placement-lock",
        "--test-placement"
    ];

    [STAThread]
    static int Main(string[] args)
    {
#if !FLIX_LAB
        if (LaboratoryOnlyArgument(args, out string reserved))
        {
            Console.Error.WriteLine("Argomento non disponibile: " + reserved);
            return 2;
        }
#endif
        try
        {
#if FLIX_LAB
            if (args.Contains("--evidence"))
            {
                string evidenceValue = OptionValue(args, "--evidence");
                try { Evidence.DirectoryPath = Path.GetFullPath(evidenceValue); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException)
                {
                    Evidence.Suppress();
                }
            }
            else
#endif
                FlixInstallLayout.BindEvidenceIfNeeded(args);
#if FLIX_LAB
            if (args.Contains("--test-diagnostics")) return DiagnosticLogTests.Run();
            if (args.Contains("--test-placement")) return SetupTests.RunPlacementSuite(args);
            if (args.Contains("--test-placement-hold")) return RunPlacementHold(args);
            if (args.Contains("--test-placement-lock")) return RunPlacementLock(args);
#endif
            if (SetupCommandLine.TryHandle(args, out int setupExit)) return setupExit;
            if (ContextMenuNext.IsDocumentMenuCommand(args)) return ContextMenuNext.ApplyDocuments(args);
            if (ContextMenuNext.IsMediaMenuCommand(args)) return ContextMenuNext.ApplyMedia(args);
            if (ContextMenuNext.IsImageMenuCommand(args)) return ContextMenuNext.ApplyImages(args);
            if (ContextMenuNext.IsContentMenuCommand(args)) return ContextMenuNext.ApplyContent(args);
#if FLIX_LAB
            if (args.Contains("--preview-menu-progress")) return MenuProgressWindow.ShowPreview();
#endif
            if (args.Contains("--convert-menu"))
            {
                ConversionDiagnostics.Log("process.menu.invoke", new { argv = args.Length });
                return MenuConversion.Launch(args, new LiveMenuEndpoint());
            }
#if FLIX_LAB
            if (args.Contains("--test-input")) return InputTests.Run();
            if (args.Contains("--test-conversions")) return ConversionTests.Run().GetAwaiter().GetResult();
            if (args.Contains("--install-context-menu-preview") || args.Contains("--remove-context-menu-preview"))
            {
                ContextMenuPreview.Apply(args.Contains("--remove-context-menu-preview"));
                return 0;
            }
#endif
            if (ContextMenuNext.IsPlannedCommand(args))
            {
                ContextMenuNext.Apply(args.Contains("--remove-context-menu-png"));
                return 0;
            }
            if (args.Contains("--convert"))
            {
                int format = Array.IndexOf(args, "--convert");
                int files = Array.IndexOf(args, "--files");
                if (files < 0 || format < 0 || format + 1 >= args.Length || files + 1 >= args.Length || args[format + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("--convert PNG,PDF --files file1 file2");
                var results = ConversionEngine.Convert(FileArguments(args).Select(Path.GetFullPath).ToArray(), args[format + 1].Split(','), CancellationToken.None).GetAwaiter().GetResult();
                string json = JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true });
                Console.WriteLine(json);
                int report = Array.IndexOf(args, "--report");
                if (report >= 0) File.WriteAllText(OptionValue(args, "--report"), json);
                return results.Any(result => result.Error != null) ? 1 : 0;
            }
            Evidence.Log("process.exit.idle", new { args });
            return 0;
        }
        catch (Exception ex)
        {
            Evidence.Log("fatal", ex.ToString());
            if (args.Contains("--convert") || args.Contains("--test-input") || args.Contains("--test-conversions")
                || args.Any(arg => arg.StartsWith("--setup-", StringComparison.Ordinal) || arg == "--bootstrap-dotnet" || arg == "--validate-engine-catalog" || arg == "--describe-explorer-command"))
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
            if (args.Contains("--convert-menu"))
            {
                try { MenuSession.ShowNotice(ex.Message); }
                catch (Exception) { MessageBox.Show(ex.Message, "FLIX", MessageBoxButton.OK, MessageBoxImage.Error); }
                return 1;
            }
            MessageBox.Show(ex.Message, "FLIX", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

#if !FLIX_LAB
    static bool LaboratoryOnlyArgument(string[] args, out string reserved)
    {
        foreach (string name in LaboratoryBlockedArguments)
        {
            if (args.Contains(name))
            {
                reserved = name;
                return true;
            }
        }
        reserved = "";
        return false;
    }
#endif

#if FLIX_LAB
    static int RunPlacementHold(string[] args)
    {
        if (!args.Contains("--evidence"))
            Evidence.Suppress();
        if (!TryParsePlacementDuration(args, "--test-placement-hold", out int durationMs))
            return 2;
        if (!TryResolveSyntheticLabRoot(out FlixInstallRoots roots))
            return 2;
        Directory.CreateDirectory(roots.UserDataRoot);
        using MenuWindowPlacement.MenuWindowLease lease = MenuWindowPlacement.Acquire(roots);
        Console.WriteLine("placement-hold-acquired slot=" + lease.Slot);
        Console.Out.Flush();
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(durationMs);
        while (DateTime.UtcNow < deadline)
        {
            if (!Console.IsInputRedirected && Console.KeyAvailable)
            {
                Console.ReadKey(intercept: true);
                break;
            }
            Thread.Sleep(25);
        }
        return 0;
    }

    static int RunPlacementLock(string[] args)
    {
        if (!args.Contains("--evidence"))
            Evidence.Suppress();
        if (!TryParsePlacementDuration(args, "--test-placement-lock", out int durationMs))
            return 2;
        if (!TryResolveSyntheticLabRoot(out FlixInstallRoots roots))
            return 2;
        Directory.CreateDirectory(roots.UserDataRoot);
        string jsonPath = Path.Combine(roots.UserDataRoot, "menu-window-placement.json");
        string name = MenuWindowPlacement.CoordinationNameForPath(jsonPath);
        Mutex? mutex = null;
        try
        {
            var options = new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = true };
            mutex = new Mutex(initiallyOwned: false, name, options, out bool _);
            Console.WriteLine("handle-open");
            Console.Out.Flush();
            bool abandoned = false;
            try
            {
                if (!mutex.WaitOne(durationMs))
                    return 0;
            }
            catch (AbandonedMutexException)
            {
                abandoned = true;
                Evidence.Log("menu.placement.lock.abandoned", new { phase = "test-lock" });
            }
            Console.WriteLine(abandoned ? "placement-lock-abandoned" : "placement-lock-acquired");
            Console.Out.Flush();
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(durationMs);
            while (DateTime.UtcNow < deadline)
                Thread.Sleep(25);
            return 0;
        }
        catch (IOException)
        {
            return 2;
        }
        catch (UnauthorizedAccessException)
        {
            return 2;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return 2;
        }
        catch (ArgumentException)
        {
            return 2;
        }
        finally
        {
            if (mutex != null)
            {
                try { mutex.ReleaseMutex(); }
                catch (ApplicationException) { }
                mutex.Dispose();
            }
        }
    }

    static bool TryParsePlacementDuration(string[] args, string option, out int durationMs)
    {
        durationMs = 0;
        int index = Array.IndexOf(args, option);
        if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            return false;
        if (!int.TryParse(args[index + 1], out durationMs) || durationMs < 1 || durationMs > 5000)
            return false;
        return true;
    }

    internal const string PlacementGrantVariable = "FLIX_PLACEMENT_LAB_GRANT";
    internal const string PlacementTokenVariable = "FLIX_PLACEMENT_LAB_TOKEN";

    /// <summary>
    /// Autorizza solo la radice sintetica del laboratorio FLIX-STEP-227.8.2 identificata dal grant.
    /// Non è un confine di sicurezza contro chi controlla il binario LAB e le variabili d'ambiente.
    /// Non scrive nulla: il rifiuto precede ogni creazione di directory.
    /// </summary>
    internal static bool TryResolveSyntheticLabRoot(out FlixInstallRoots roots)
    {
        roots = default;
        if (!TryNormalizeRooted(Environment.GetEnvironmentVariable(FlixInstallLayout.LabRootVariable), out string candidate))
            return false;
        if (!TryNormalizeRooted(Environment.GetEnvironmentVariable(PlacementGrantVariable), out string grantPath))
            return false;
        string? token = Environment.GetEnvironmentVariable(PlacementTokenVariable);
        if (string.IsNullOrWhiteSpace(token) || token.Length < 16 || token.Length > 128)
            return false;
        if (IsUnderOrEqual(candidate, grantPath))
            return false;
        if (!TryReadPlacementGrant(grantPath, out string labId, out string grantedRoot, out string grantedToken))
            return false;
        if (!string.Equals(grantedToken, token, StringComparison.Ordinal))
            return false;
        if (!IsCurrentStepLabId(labId))
            return false;
        if (!string.Equals(grantedRoot, candidate, StringComparison.OrdinalIgnoreCase))
            return false;
        string? grantDir = Path.GetDirectoryName(grantPath);
        if (grantDir == null || !string.Equals(Path.GetFileName(grantDir), labId, StringComparison.Ordinal))
            return false;
        if (!IsStrictlyInside(grantDir, candidate))
            return false;
        if (PathHasForeignStepSegment(candidate, labId) || PathHasForeignStepSegment(grantDir, labId))
            return false;
        if (OverlapsOrdinaryFlix(candidate) || OverlapsOrdinaryFlix(grantDir))
            return false;
        if (!IsExistingDirectory(candidate) || !IsExistingDirectory(grantDir))
            return false;
        if (!AncestorsAllow(grantDir, candidate))
            return false;
        roots = FlixInstallLayout.FromLabRoot(candidate);
        if (!IsStrictlyInside(candidate, roots.UserDataRoot) || !IsStrictlyInside(candidate, roots.PayloadRoot))
            return false;
        if (OverlapsOrdinaryFlix(roots.UserDataRoot) || OverlapsOrdinaryFlix(roots.PayloadRoot))
            return false;
        if (!AncestorAllowsMissing(candidate, roots.UserDataRoot) || !AncestorAllowsMissing(candidate, roots.PayloadRoot))
            return false;
        return true;
    }

    static bool TryNormalizeRooted(string? raw, out string full)
    {
        full = "";
        if (string.IsNullOrWhiteSpace(raw) || !Path.IsPathRooted(raw))
            return false;
        try
        {
            full = Path.GetFullPath(raw.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    static bool TryReadPlacementGrant(string grantPath, out string labId, out string root, out string token)
    {
        labId = "";
        root = "";
        token = "";
        if (!IsExistingFile(grantPath))
            return false;
        try
        {
            using var stream = new FileStream(grantPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length < 2 || stream.Length > 4096)
                return false;
            byte[] bytes = new byte[stream.Length];
            if (stream.Read(bytes, 0, bytes.Length) != bytes.Length)
                return false;
            if (bytes[0] == 0xEF)
                return false;
            string text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(bytes);
            using JsonDocument doc = JsonDocument.Parse(text);
            if (!doc.RootElement.TryGetProperty("LabId", out JsonElement idEl)
                || !doc.RootElement.TryGetProperty("Root", out JsonElement rootEl)
                || !doc.RootElement.TryGetProperty("Token", out JsonElement tokenEl))
                return false;
            if (idEl.ValueKind != JsonValueKind.String || rootEl.ValueKind != JsonValueKind.String || tokenEl.ValueKind != JsonValueKind.String)
                return false;
            labId = idEl.GetString() ?? "";
            token = tokenEl.GetString() ?? "";
            if (!TryNormalizeRooted(rootEl.GetString(), out root))
                return false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    static bool IsCurrentStepLabId(string name)
    {
        const string prefix = "FLIX-STEP-227.8.2-";
        if (!name.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        return IsLabStamp(name.Substring(prefix.Length));
    }

    static bool IsLabStamp(string rest)
    {
        if (rest.Length != 15 || rest[8] != '-')
            return false;
        for (int i = 0; i < rest.Length; i++)
        {
            if (i == 8) continue;
            if (rest[i] < '0' || rest[i] > '9')
                return false;
        }
        return true;
    }

    static bool PathHasForeignStepSegment(string path, string labId)
    {
        string[] parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (string part in parts)
        {
            if (part.StartsWith("FLIX-STEP-", StringComparison.Ordinal) && !string.Equals(part, labId, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    static bool OverlapsOrdinaryFlix(string path)
    {
        string data = Path.GetFullPath(FlixInstallLayout.DefaultUserDataRoot);
        string payload = Path.GetFullPath(FlixInstallLayout.DefaultPayloadRoot);
        return IsUnderOrEqual(data, path) || IsUnderOrEqual(path, data)
            || IsUnderOrEqual(payload, path) || IsUnderOrEqual(path, payload);
    }

    static bool IsExistingDirectory(string path)
    {
        try
        {
            FileAttributes attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                return false;
            return (attrs & FileAttributes.Directory) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    static bool IsExistingFile(string path)
    {
        try
        {
            FileAttributes attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                return false;
            return (attrs & FileAttributes.Directory) == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    static bool AncestorsAllow(string trustedRoot, string leaf)
    {
        if (!TryNormalizeRooted(trustedRoot, out string stop) || !TryNormalizeRooted(leaf, out string current))
            return false;
        if (!SameLabPath(stop, current) && !IsStrictlyInside(stop, current))
            return false;
        while (true)
        {
            if (!IsExistingDirectory(current) && !SameLabPath(current, leaf))
                return false;
            if (SameLabPath(current, leaf) && !IsExistingDirectory(current))
                return false;
            if (SameLabPath(current, stop))
                return IsExistingDirectory(current);
            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent))
                return false;
            if (!SameLabPath(parent, stop) && !IsStrictlyInside(stop, parent))
                return false;
            current = parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    static bool AncestorAllowsMissing(string trustedRoot, string leaf)
    {
        if (!TryNormalizeRooted(trustedRoot, out string stop) || !TryNormalizeRooted(leaf, out string current))
            return false;
        if (!SameLabPath(stop, current) && !IsStrictlyInside(stop, current))
            return false;
        while (true)
        {
            bool directory = DirectoryExistsStrict(current, out bool unsafeNode);
            if (unsafeNode)
                return false;
            if (!directory && IsExistingFile(current))
                return false;
            if (SameLabPath(current, stop))
                return IsExistingDirectory(current);
            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent))
                return false;
            current = parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    static bool DirectoryExistsStrict(string path, out bool reparse)
    {
        reparse = false;
        try
        {
            FileAttributes attrs = File.GetAttributes(path);
            reparse = (attrs & FileAttributes.ReparsePoint) != 0;
            return (attrs & FileAttributes.Directory) != 0;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            reparse = true;
            return false;
        }
    }

    static bool IsStrictlyInside(string root, string candidate)
    {
        string rootFull = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string candidateFull = candidate.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return candidateFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase);
    }

    static bool SameLabPath(string left, string right) =>
        string.Equals(
            left.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            right.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    static bool IsUnderOrEqual(string root, string candidate)
    {
        string rootFull = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string candidateFull = candidate.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(rootFull, candidateFull, StringComparison.OrdinalIgnoreCase))
            return true;
        return candidateFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
#endif

    internal static string[] FileArguments(string[] args)
    {
        int index = Array.IndexOf(args, "--files");
        string[] files = index < 0 ? [] : args.Skip(index + 1).TakeWhile(arg => !arg.StartsWith("--", StringComparison.Ordinal)).ToArray();
        if (files.Length == 0) throw new ArgumentException("Manca un file dopo --files.");
        return files;
    }

    internal static string OptionValue(string[] args, string option)
    {
        int index = Array.IndexOf(args, option);
        if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException("Manca il valore per " + option + ".");
        return args[index + 1];
    }

    internal static bool StartsResidentHost(string[] args)
    {
        _ = args;
        return false;
    }

    internal static bool OpensWheelOnStartup(string[] args) => StartsResidentHost(args);

    internal static bool OpensPanelOnStartup(string[] args) => StartsResidentHost(args);

    sealed class LiveMenuEndpoint : MenuConversion.IEndpoint
    {
        public ContextMenuCatalog.EngineSnapshot Engines => ContextMenuCatalog.EngineSnapshot.Detected;
        public int Run(MenuConversion.Request request) => MenuSession.Run(request);
        public void Tell(string message) => MenuSession.ShowNotice(message);
    }
}
