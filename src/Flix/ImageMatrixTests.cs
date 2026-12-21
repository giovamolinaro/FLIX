using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SkiaSharp;
namespace Flix;

// Collaudo M5.2 + E.2.2.A.2 fail-fast harness. Chiama solo ConversionEngine:
// niente launcher, mutex di sessione, named pipe o Registro.
internal static class ImageMatrixTests
{
    const int Width = 128;
    const int Height = 96;
    const string SentinelText = "NON-SOVRASCRIVERE-M52E4";

    static readonly (int X, int Y, string Name)[] Probes = [(36, 27, "rosso"), (92, 27, "verde"), (36, 69, "blu"), (92, 69, "giallo")];
    static readonly SKColor[] Ideal = [new(220, 32, 32), new(32, 170, 48), new(32, 48, 210), new(230, 200, 32)];
    static readonly UTF8Encoding Utf8 = new(false);
    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal static Func<string[], string[], CancellationToken, ConversionResult[]>? SimulationConvert;

    internal static int Run()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (args.Any(arg => arg.Equals("--image-matrix-failfast-selftest", StringComparison.Ordinal)))
            return RunFailFastSelfTest();
        if (!TryParseMatrixArgs(args, out string? matrixRoot, out string? matrixBuild, out string? parseError))
        {
            Console.Error.WriteLine(parseError);
            return 1;
        }
        return RunMatrix(matrixRoot, matrixBuild);
    }

    static bool TryParseMatrixArgs(string[] args, out string? matrixRoot, out string? matrixBuild, out string? error)
    {
        matrixRoot = null;
        matrixBuild = null;
        error = null;
        int rootCount = 0, buildCount = 0;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i].Equals("--matrix-root", StringComparison.Ordinal))
            {
                rootCount++;
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    error = "Argomento --matrix-root senza valore.";
                    return false;
                }
                matrixRoot = args[++i];
                continue;
            }
            if (args[i].Equals("--matrix-build", StringComparison.Ordinal))
            {
                buildCount++;
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    error = "Argomento --matrix-build senza valore.";
                    return false;
                }
                matrixBuild = args[++i];
                continue;
            }
        }
        if (rootCount > 1 || buildCount > 1)
        {
            error = "Argomenti duplicati: --matrix-root e --matrix-build ammessi una sola volta.";
            return false;
        }
        bool hasRoot = !string.IsNullOrWhiteSpace(matrixRoot);
        bool hasBuild = !string.IsNullOrWhiteSpace(matrixBuild);
        if (hasRoot != hasBuild)
        {
            error = "Argomenti non validi: specificare sia --matrix-root sia --matrix-build oppure nessuno dei due (collaudo legacy).";
            return false;
        }
        if (hasRoot) matrixRoot = NormalizeExistingPath(matrixRoot!, out error);
        if (error != null) return false;
        if (hasBuild) matrixBuild = NormalizeExistingPath(matrixBuild!, out error);
        if (error != null) return false;
        return true;
    }

    static int RunMatrix(string? matrixRootArg, string? matrixBuildArg)
    {
        bool protectedMode = !string.IsNullOrWhiteSpace(matrixRootArg);
        string mode = protectedMode ? "protected" : "legacy";
        string? buildPath = string.IsNullOrWhiteSpace(matrixBuildArg) ? null : Path.GetFullPath(matrixBuildArg);
        string root;
        if (protectedMode)
        {
            if (SimulationConvert == null)
            {
                string? mismatch = ProtectedBuildMismatch(buildPath!);
                if (mismatch != null)
                {
                    Console.Error.WriteLine(mismatch);
                    return 1;
                }
            }
            root = Path.GetFullPath(matrixRootArg!);
            if (Directory.Exists(root))
            {
                Console.Error.WriteLine("Cartella di collaudo già presente, nessuna cancellazione: " + root);
                return 2;
            }
            if (!TryValidateMatrixRoot(root, buildPath!, out string? blockReason))
            {
                Console.Error.WriteLine(blockReason);
                return 1;
            }
        }
        else
        {
            root = Path.Combine(Path.GetTempPath(), "Flix-M52E4-matrix-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
            if (Directory.Exists(root))
            {
                Console.Error.WriteLine("Cartella di collaudo già presente, nessuna cancellazione: " + root);
                return 2;
            }
        }
        Directory.CreateDirectory(root);
        string priorLog = Evidence.DirectoryPath;
        bool evidenceRequested = true;
        var plan = BuildPlan();
        var rows = plan.Select(cell => new MatrixRow(cell.Id, cell.Extension, cell.Destination, "non eseguito", "", null, null)).ToList();
        var rowIndex = rows.ToDictionary(row => row.Id, StringComparer.Ordinal);
        string catalogNote = BuildCatalogNote(out bool enginesAgree);
        bool halted = false;
        string? stopCell = null, stopCause = null, stopFile = null;
        BuildInventoryGuard? guard = protectedMode ? new BuildInventoryGuard(buildPath!) : null;
        var manifest = new RootManifest(root);
        int exitCode = 0;
        try
        {
            Evidence.DirectoryPath = Path.Combine(root, "logs");
            Directory.CreateDirectory(Evidence.DirectoryPath);
            guard?.CaptureBaseline();
            manifest.Capture();
            PrepareFixtures(root, plan, rowIndex);
            manifest.Capture();
            foreach (PlannedCell cell in plan.Where(cell => cell.Kind == "conversion"))
            {
                if (halted) continue;
                if (rowIndex[cell.Id].Result == "non eseguibile") continue;
                try
                {
                    var row = ExecuteConversionCell(cell, root, manifest, guard);
                    rowIndex[cell.Id] = row;
                    int idx = rows.FindIndex(r => r.Id == cell.Id);
                    if (idx >= 0) rows[idx] = row;
                    manifest.Capture();
                    guard?.VerifyAllOrHalt(cell.Id);
                }
                catch (IntegrityHaltException ex)
                {
                    halted = true;
                    exitCode = 3;
                    stopCell = ex.CellId;
                    stopCause = ex.Cause;
                    stopFile = ex.FilePath;
                    var failed = new MatrixRow(cell.Id, cell.Extension, cell.Destination, "fallito", ex.Cause, ex.FilePath, "INTEGRITY");
                    rowIndex[cell.Id] = failed;
                    int idx = rows.FindIndex(r => r.Id == cell.Id);
                    if (idx >= 0) rows[idx] = failed;
                }
            }
            if (!halted)
            {
                foreach (PlannedCell cell in plan.Where(cell => cell.Kind == "naming"))
                {
                    if (halted) break;
                    if (rowIndex[cell.Id].Result == "non eseguibile") continue;
                    try
                    {
                        MatrixRow row = cell.Destination.Contains("due passate", StringComparison.Ordinal)
                            ? NamingSequenceControlled(cell.Id, Path.Combine(root, "naming-sequence"), root, manifest, guard)
                            : NamingCollisionControlled(cell.Id, Path.Combine(root, "naming-sentinel"), root, manifest, guard);
                        rowIndex[cell.Id] = row;
                        int idx = rows.FindIndex(r => r.Id == cell.Id);
                        if (idx >= 0) rows[idx] = row;
                        manifest.Capture();
                        guard?.VerifyAllOrHalt(cell.Id);
                    }
                    catch (IntegrityHaltException ex)
                    {
                        halted = true;
                        exitCode = 3;
                        stopCell = ex.CellId;
                        stopCause = ex.Cause;
                        stopFile = ex.FilePath;
                        var failed = new MatrixRow(cell.Id, cell.Extension, cell.Destination, "fallito", ex.Cause, ex.FilePath, "INTEGRITY");
                        rowIndex[cell.Id] = failed;
                        int idx = rows.FindIndex(r => r.Id == cell.Id);
                        if (idx >= 0) rows[idx] = failed;
                    }
                }
            }
            if (!halted) guard?.VerifyAllOrHalt("FINAL");
        }
        catch (IntegrityHaltException ex)
        {
            halted = true;
            exitCode = 3;
            stopCell ??= ex.CellId;
            stopCause ??= ex.Cause;
            stopFile ??= ex.FilePath;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Matrice interrotta: " + ex.Message);
            exitCode = halted ? 3 : 1;
        }
        finally { SimulationConvert = null; }
        bool completeReport = false;
        try
        {
            completeReport = WriteReports(mode, root, buildPath, catalogNote, enginesAgree, rows, halted, stopCell, stopCause, stopFile, guard != null, evidenceRequested, File.Exists(Path.Combine(root, "logs", "events.jsonl")), plan.Count);
            if (!completeReport) exitCode = exitCode == 0 ? 1 : exitCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Scrittura report fallita: " + ex.Message);
            exitCode = exitCode == 0 ? 1 : exitCode;
            completeReport = false;
        }
        finally { Evidence.DirectoryPath = priorLog; }
        if (halted) return exitCode == 0 ? 3 : exitCode;
        int passed = rows.Count(row => row.Result == "superato");
        int failedCount = rows.Count(row => row.Result == "fallito");
        int skipped = rows.Count(row => row.Result == "non eseguibile");
        int notRun = rows.Count(row => row.Result == "non eseguito");
        if (failedCount > 0 || skipped > 0 || notRun > 0 || !completeReport) return exitCode == 0 ? 1 : exitCode;
        return passed == rows.Count ? 0 : 1;
    }

    static bool WriteReports(string mode, string root, string? buildPath, string catalogNote, bool enginesAgree, List<MatrixRow> rows,
        bool halted, string? stopCell, string? stopCause, string? stopFile, bool buildGuard, bool evidenceRequested, bool evidenceActual, int plannedCells)
    {
        int passed = rows.Count(row => row.Result == "superato");
        int failed = rows.Count(row => row.Result == "fallito");
        int skipped = rows.Count(row => row.Result == "non eseguibile");
        int notRun = rows.Count(row => row.Result == "non eseguito");
        int integrity = rows.Count(row => string.Equals(row.Classification, "INTEGRITY", StringComparison.Ordinal));
        bool completeReport = rows.Count == plannedCells && rows.All(row => row.Result != "non eseguito" || halted);
        string overall = !completeReport ? "incompleto"
            : halted ? "arresto-integrità"
            : failed > 0 || skipped > 0 ? "non-superato"
            : "superato";
        var naming = rows.Where(row => row.Id.StartsWith("N", StringComparison.Ordinal)).ToArray();
        var report = new
        {
            utc = DateTimeOffset.UtcNow,
            root,
            build = buildPath,
            mode,
            method = "ConversionEngine.Convert diretto, senza GUI, senza mutex di sessione, senza named pipe e senza menu contestuale",
            catalog = catalogNote,
            enginesAgree,
            halted,
            overall,
            stop = new { cell = stopCell, cause = stopCause, file = stopFile },
            passed,
            failed,
            skipped,
            notRun,
            integrity,
            buildGuard,
            evidenceRequested,
            evidenceActual,
            completeReport,
            naming,
            rows
        };
        File.WriteAllText(Path.Combine(root, "image-matrix.json"), JsonSerializer.Serialize(report, JsonOptions), Utf8);
        var summary = new StringBuilder();
        summary.AppendLine("Cartella: " + root);
        summary.AppendLine("Modalità: " + mode);
        if (!string.IsNullOrWhiteSpace(buildPath)) summary.AppendLine("Build: " + buildPath);
        summary.AppendLine(catalogNote);
        if (halted) summary.AppendLine("ARRESTO INTEGRITÀ: " + stopCause + " (cella " + stopCell + ")");
        summary.AppendLine("Esito complessivo: " + overall);
        summary.AppendLine();
        summary.AppendLine("ID → SORGENTE → DESTINAZIONE → ESITO");
        foreach (var row in rows)
            summary.AppendLine(row.Id + " → " + row.Source + " → " + row.Destination + " → " + row.Result + (row.Result == "superato" ? "" : " — " + row.Detail));
        summary.AppendLine();
        summary.AppendLine("Totali: superati=" + passed + ", falliti=" + failed + ", non eseguibili=" + skipped + ", non eseguiti=" + notRun + ", integrità=" + integrity + ".");
        File.WriteAllText(Path.Combine(root, "summary.txt"), summary.ToString(), Utf8);
        Console.WriteLine(summary.ToString());
        return completeReport;
    }

    sealed record PlannedCell(string Id, string Kind, string Extension, string Destination, string? SourcePath, SKColor[]? Probes);

    static List<PlannedCell> BuildPlan()
    {
        var plan = new List<PlannedCell>();
        int index = 1;
        var native = new ContextMenuCatalog.EngineSnapshot(false, false, false);
        foreach (string extension in Policy.Images)
            foreach (string format in Formats(extension, native))
                plan.Add(new PlannedCell(ConversionCellId(index++, extension, format), "conversion", extension, format, null, null));
        plan.Add(new PlannedCell("N01-collision", "naming", ".png", "JPG (destinazione esistente)", null, null));
        plan.Add(new PlannedCell("N02-sequence", "naming", ".png", "JPG (due passate)", null, null));
        return plan;
    }

    static string ConversionCellId(int index, string extension, string format) => "C" + index.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "-" + extension + "-" + format;

    static string BuildCatalogNote(out bool enginesAgree)
    {
        var detected = ContextMenuCatalog.EngineSnapshot.Detected;
        var native = new ContextMenuCatalog.EngineSnapshot(false, false, false);
        var catalog = new StringBuilder();
        catalog.AppendLine("Motori rilevati: pandoc=" + detected.Pandoc + ", office=" + detected.Office + ", ffmpeg=" + detected.Ffmpeg + ".");
        enginesAgree = true;
        foreach (string extension in Policy.Images)
        {
            string[] actual = Formats(extension, detected);
            string[] plain = Formats(extension, native);
            if (!actual.SequenceEqual(plain)) enginesAgree = false;
            catalog.AppendLine(extension + " → " + (actual.Length == 0 ? "(nessuna destinazione)" : string.Join(", ", actual)));
        }
        catalog.AppendLine(enginesAgree
            ? "Per le immagini il catalogo non dipende da Pandoc, Office o FFmpeg."
            : "ATTENZIONE: il catalogo immagine cambia con i motori opzionali.");
        return catalog.ToString().TrimEnd();
    }

    static void PrepareFixtures(string root, List<PlannedCell> plan, Dictionary<string, MatrixRow> rowIndex)
    {
        foreach (string extension in Policy.Images)
        {
            string folder = Path.Combine(root, "src-" + extension.TrimStart('.'));
            Directory.CreateDirectory(folder);
            string source = Path.Combine(folder, "campione" + extension);
            if (!TryCreateSample(source, extension, out string fixtureError, out SKColor[] probes))
            {
                foreach (PlannedCell cell in plan.Where(c => c.Extension == extension && c.Kind == "conversion"))
                    rowIndex[cell.Id] = new MatrixRow(cell.Id, cell.Extension, cell.Destination, "non eseguibile", fixtureError, null, null);
                continue;
            }
            for (int i = 0; i < plan.Count; i++)
            {
                PlannedCell cell = plan[i];
                if (cell.Extension == extension && cell.Kind == "conversion" && rowIndex[cell.Id].Result == "non eseguito")
                    plan[i] = cell with { SourcePath = source, Probes = probes };
            }
        }
        Directory.CreateDirectory(Path.Combine(root, "naming-sentinel"));
        Directory.CreateDirectory(Path.Combine(root, "naming-sequence"));
    }

    static MatrixRow ExecuteConversionCell(PlannedCell cell, string root, RootManifest manifest, BuildInventoryGuard? guard)
    {
        string source = cell.SourcePath ?? throw new InvalidOperationException("Sorgente assente per " + cell.Id);
        SKColor[] sourceProbes = cell.Probes ?? throw new InvalidOperationException("Prove assenti per " + cell.Id);
        string folder = Path.GetDirectoryName(source)!;
        string beforeHash = Hash(source);
        if (!File.Exists(source)) throw new IntegrityHaltException(cell.Id, "Sorgente assente.", source);
        var before = Snapshot(folder);
        ConversionResult? result = null;
        Exception? convertEx = null;
        try
        {
            if (SimulationConvert != null)
                result = SimulationConvert([source], [cell.Destination], CancellationToken.None)[0];
            else
                result = ConversionEngine.Convert([source], [cell.Destination], CancellationToken.None).GetAwaiter().GetResult()[0];
        }
        catch (Exception ex) { convertEx = ex; }
        var integrity = IntegrityProblems(cell.Id, source, beforeHash, before, folder, result, root);
        var functional = FunctionalProblems(cell.Extension, cell.Destination, sourceProbes, result, convertEx);
        if (integrity.Count > 0) throw new IntegrityHaltException(cell.Id, integrity[0], integrityPath(integrity[0], source, result));
        string? classification = null;
        string resultText;
        string detail;
        if (functional.Count > 0)
        {
            resultText = "fallito";
            classification = "FUNCTIONAL";
            detail = string.Join(" ", functional);
        }
        else
        {
            resultText = "superato";
            detail = "SHA-256 sorgente invariato, output " + Path.GetFileName(result?.Outputs.FirstOrDefault());
        }
        return new MatrixRow(cell.Id, cell.Extension, cell.Destination, resultText, detail, result?.Outputs.FirstOrDefault() is string output ? Path.GetFileName(output) : null, classification);

        static string? integrityPath(string problem, string source, ConversionResult? result)
        {
            if (problem.Contains("sorgente", StringComparison.OrdinalIgnoreCase)) return source;
            if (problem.StartsWith("File preesistente modificato:", StringComparison.OrdinalIgnoreCase)
                || problem.StartsWith("File preesistente rimosso:", StringComparison.OrdinalIgnoreCase))
            {
                int colon = problem.IndexOf(':');
                if (colon >= 0 && colon + 1 < problem.Length)
                {
                    string name = problem[(colon + 1)..].Trim().TrimEnd('.');
                    if (name.Length > 0)
                        return Path.Combine(Path.GetDirectoryName(source)!, name);
                }
            }
            return result?.Outputs.FirstOrDefault();
        }
    }

    static List<string> IntegrityProblems(string cellId, string source, string beforeHash, Dictionary<string, string> before, string folder, ConversionResult? result, string root)
    {
        var problems = new List<string>();
        if (!File.Exists(source)) problems.Add("Sorgente assente.");
        else if (!string.Equals(Hash(source), beforeHash, StringComparison.Ordinal)) problems.Add("SHA-256 del sorgente cambiato.");
        if (result?.Outputs.Length == 1)
        {
            string output = Path.GetFullPath(result.Outputs[0]);
            if (!output.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)) problems.Add("Output fuori dalla root della matrice.");
            if (string.Equals(output, Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)) problems.Add("L'output coincide con il sorgente.");
        }
        string? overwrite = OverwriteProblem(before, folder, result?.Outputs ?? []);
        if (overwrite != null) problems.Add(overwrite);
        if (Directory.EnumerateDirectories(folder, ".flix-job*", SearchOption.TopDirectoryOnly).Any()) problems.Add("Directory temporanea .flix-job residua.");
        return problems;
    }

    static List<string> FunctionalProblems(string extension, string format, SKColor[] sourceProbes, ConversionResult? result, Exception? convertEx)
    {
        var problems = new List<string>();
        if (convertEx != null) problems.Add("Eccezione: " + convertEx.Message);
        if (result == null) return problems;
        if (result.Error != null) problems.Add("Motore: " + result.Error);
        if (result.Outputs.Length != 1) problems.Add("Output attesi 1, ottenuti " + result.Outputs.Length + ".");
        string? output = result.Outputs.Length == 1 ? result.Outputs[0] : null;
        if (output == null) return problems;
        string expectedExtension = "." + ConversionEngine.Extension(format);
        if (!Path.GetExtension(output).Equals(expectedExtension, StringComparison.OrdinalIgnoreCase))
            problems.Add("Estensione " + Path.GetExtension(output) + " invece di " + expectedExtension + ".");
        if (!File.Exists(output) || new FileInfo(output).Length == 0) problems.Add("Output assente o vuoto.");
        else
        {
            byte[] bytes = File.ReadAllBytes(output);
            string? magic = DetectMagic(bytes);
            string expectedMagic = format == "JPG" ? "JPG" : format;
            if (magic != expectedMagic) problems.Add("Firma " + (magic ?? "sconosciuta") + " invece di " + expectedMagic + ".");
            try { InspectOutput(output, format, bytes, sourceProbes, problems); }
            catch (Exception ex) { problems.Add("Decodifica: " + ex.Message); }
        }
        return problems;
    }

    static MatrixRow NamingCollisionControlled(string id, string folder, string root, RootManifest manifest, BuildInventoryGuard? guard)
    {
        Directory.CreateDirectory(folder);
        string source = Path.Combine(folder, "campione.png");
        if (!TryCreateSample(source, ".png", out string error, out _))
            return new MatrixRow(id, ".png", "JPG (destinazione esistente)", "non eseguibile", "Campione naming: " + error, null, null);
        string sentinel = Path.Combine(folder, "campione.converted.jpg");
        File.WriteAllBytes(sentinel, Encoding.ASCII.GetBytes(SentinelText));
        string beforeHash = Hash(source);
        string sentinelHash = Hash(sentinel);
        var before = Snapshot(folder);
        ConversionResult? result = null;
        Exception? convertEx = null;
        try
        {
            if (SimulationConvert != null) result = SimulationConvert([source], ["JPG"], CancellationToken.None)[0];
            else result = ConversionEngine.Convert([source], ["JPG"], CancellationToken.None).GetAwaiter().GetResult()[0];
        }
        catch (Exception ex) { convertEx = ex; }
        var integrity = IntegrityProblems(id, source, beforeHash, before, folder, result, root);
        if (!File.Exists(sentinel) || Hash(sentinel) != sentinelHash) integrity.Add("Sentinel naming modificato.");
        var functional = FunctionalNamingCollision(result, convertEx, folder, sentinelHash, beforeHash, source, before);
        if (integrity.Count > 0) throw new IntegrityHaltException(id, integrity[0], sentinel);
        if (functional.Count > 0) return new MatrixRow(id, ".png", "JPG (destinazione esistente)", "fallito", string.Join(" ", functional), null, "FUNCTIONAL");
        return new MatrixRow(id, ".png", "JPG (destinazione esistente)", "superato", "Specifica rispettata.", Path.GetFileName(result!.Outputs[0]), null);
    }

    static List<string> FunctionalNamingCollision(ConversionResult? result, Exception? convertEx, string folder, string sentinelHash, string sourceHash, string source, Dictionary<string, string> before)
    {
        var problems = new List<string>();
        if (convertEx != null) problems.Add(convertEx.Message);
        if (result == null) return problems;
        string expected = Path.Combine(folder, "campione.converted (1).jpg");
        if (result.Error != null) problems.Add(result.Error);
        if (result.Outputs.Length != 1 || !string.Equals(result.Outputs[0], expected, StringComparison.OrdinalIgnoreCase))
            problems.Add("Atteso " + Path.GetFileName(expected) + ", ottenuto " + string.Join(", ", result.Outputs.Select(Path.GetFileName)) + ".");
        string sentinel = Path.Combine(folder, "campione.converted.jpg");
        if (!File.Exists(sentinel) || Hash(sentinel) != sentinelHash) problems.Add("Il file .converted.jpg preesistente è stato modificato.");
        if (Hash(source) != sourceHash) problems.Add("SHA-256 del sorgente cambiato.");
        string? extra = OverwriteProblem(before, folder, result.Outputs);
        if (extra != null) problems.Add(extra);
        if (problems.Count == 0 && !ValidJpeg(expected)) problems.Add("Il progressivo non è un JPEG decodificabile.");
        return problems;
    }

    static MatrixRow NamingSequenceControlled(string id, string folder, string root, RootManifest manifest, BuildInventoryGuard? guard)
    {
        Directory.CreateDirectory(folder);
        string source = Path.Combine(folder, "campione.png");
        if (!TryCreateSample(source, ".png", out string error, out _))
            return new MatrixRow(id, ".png", "JPG (due passate)", "non eseguibile", "Campione naming: " + error, null, null);
        string sourceHash = Hash(source);
        string primaryPath = Path.Combine(folder, "campione.converted.jpg");
        string numberedPath = Path.Combine(folder, "campione.converted (1).jpg");
        ConversionResult? first = null, second = null;
        Exception? convertEx = null;
        var snapshot0 = Snapshot(folder);
        try
        {
            if (SimulationConvert != null) first = SimulationConvert([source], ["JPG"], CancellationToken.None)[0];
            else first = ConversionEngine.Convert([source], ["JPG"], CancellationToken.None).GetAwaiter().GetResult()[0];
        }
        catch (IntegrityHaltException) { throw; }
        catch (Exception ex) { convertEx = ex; }
        var integrityFirst = IntegrityProblems(id, source, sourceHash, snapshot0, folder, first, root);
        if (integrityFirst.Count > 0) throw new IntegrityHaltException(id, integrityFirst[0], primaryPath);
        if (!File.Exists(primaryPath)) throw new IntegrityHaltException(id, "Prima passata naming senza output atteso.", primaryPath);
        if (convertEx != null)
            return new MatrixRow(id, ".png", "JPG (due passate)", "fallito", convertEx.Message, null, "FUNCTIONAL");
        string primaryHash = Hash(primaryPath);
        manifest.Capture();
        guard?.VerifyAllOrHalt(id);
        convertEx = null;
        var snapshot1 = Snapshot(folder);
        try
        {
            if (SimulationConvert != null) second = SimulationConvert([source], ["JPG"], CancellationToken.None)[0];
            else second = ConversionEngine.Convert([source], ["JPG"], CancellationToken.None).GetAwaiter().GetResult()[0];
        }
        catch (IntegrityHaltException) { throw; }
        catch (Exception ex) { convertEx = ex; }
        if (File.Exists(primaryPath) && Hash(primaryPath) != primaryHash)
            throw new IntegrityHaltException(id, "Prima passata naming compromessa.", primaryPath);
        var integritySecond = IntegrityProblems(id, source, sourceHash, snapshot1, folder, second, root);
        if (Hash(source) != sourceHash) integritySecond.Add("SHA-256 del sorgente cambiato.");
        if (integritySecond.Count > 0) throw new IntegrityHaltException(id, integritySecond[0], primaryPath);
        var problems = new List<string>();
        if (convertEx != null) problems.Add(convertEx.Message);
        if (first?.Error != null) problems.Add("Prima passata: " + first.Error);
        if (second?.Error != null) problems.Add("Seconda passata: " + second.Error);
        if (first?.Outputs.Length != 1 || !string.Equals(first.Outputs[0], primaryPath, StringComparison.OrdinalIgnoreCase))
            problems.Add("La prima passata non ha creato campione.converted.jpg.");
        if (second?.Outputs.Length != 1 || !string.Equals(second.Outputs[0], numberedPath, StringComparison.OrdinalIgnoreCase))
            problems.Add("La seconda passata non ha creato campione.converted (1).jpg.");
        if (problems.Count > 0) return new MatrixRow(id, ".png", "JPG (due passate)", "fallito", string.Join(" ", problems), null, "FUNCTIONAL");
        return new MatrixRow(id, ".png", "JPG (due passate)", "superato", "Due passate senza sovrascrivere.", "campione.converted.jpg + (1)", null);
    }

    static string? NormalizeExistingPath(string path, out string? error)
    {
        error = null;
        try
        {
            string full = Path.GetFullPath(path);
            if (IsReparsePoint(full)) { error = "Percorso reparse point non consentito: " + full; return null; }
            return full;
        }
        catch (Exception ex)
        {
            error = "Percorso non valido: " + ex.Message;
            return null;
        }
    }

    static string NormalizeDirectoryForCompare(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    static string? ProtectedBuildMismatch(string matrixBuild)
    {
        string runningDir = NormalizeDirectoryForCompare(AppContext.BaseDirectory);
        string monitoredDir = NormalizeDirectoryForCompare(matrixBuild);
        if (IsReparsePoint(runningDir))
            return "Percorso reparse point non consentito per la directory dell'applicazione in esecuzione: " + runningDir;
        if (IsReparsePoint(monitoredDir))
            return "Percorso reparse point non consentito per --matrix-build: " + monitoredDir;
        if (!string.Equals(runningDir, monitoredDir, StringComparison.OrdinalIgnoreCase))
            return "In modalità protected --matrix-build deve coincidere con la directory dell'applicazione in esecuzione. Eseguito: " + runningDir + ". Monitorato: " + monitoredDir + ".";
        return null;
    }

    static bool TryValidateMatrixRoot(string root, string buildPath, out string? reason)
    {
        reason = null;
        if (string.Equals(root, buildPath, StringComparison.OrdinalIgnoreCase))
        {
            reason = "La root della matrice non può coincidere con --matrix-build.";
            return false;
        }
        string? repo = FindRepositoryRoot();
        if (repo != null && IsUnderPath(root, repo))
        {
            reason = "La root della matrice non può trovarsi sotto il repository: " + repo;
            return false;
        }
        if (IsHistoricalBuildRoot(root, repo))
        {
            reason = "Percorso build storico C.5.8 non consentito come root della matrice.";
            return false;
        }
        return true;
    }

    static string? FindRepositoryRoot()
    {
        foreach (var start in new[] { new DirectoryInfo(AppContext.BaseDirectory), new DirectoryInfo(Directory.GetCurrentDirectory()) })
        {
            for (var dir = start; dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "src", "Flix", "Flix.csproj")))
                    return dir.FullName;
            }
        }
        return null;
    }

    static bool IsUnderPath(string path, string ancestor)
    {
        path = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        ancestor = Path.GetFullPath(ancestor).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return path.Equals(ancestor, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(ancestor + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(ancestor + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsHistoricalBuildRoot(string root, string? repo)
    {
        if (repo != null && string.Equals(Path.GetFullPath(root), Path.GetFullPath(repo), StringComparison.OrdinalIgnoreCase)) return true;
        string marker = Path.Combine(root, "Flix.exe");
        if (!File.Exists(marker)) return false;
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string prefix = Path.Combine(documents, "PROGETTI CURSOR");
        return root.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && root.Contains("FLIX-clean-document-a4", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsReparsePoint(string path)
    {
        try
        {
            if (Directory.Exists(path)) return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            if (File.Exists(path)) return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch { return true; }
        return false;
    }

    internal static int RunFailFastSelfTest()
    {
        string lab = Path.Combine(Path.GetTempPath(), "Flix-image-matrix-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(lab);
        var results = new List<object>();
        int originalFailed = 0;
        foreach (var (name, run) in new (string, Func<SelfScenarioResult>)[]
        {
            ("01_source_modified", () => SelfScenarioConversion(1)),
            ("02_source_deleted", () => SelfScenarioConversion(2)),
            ("03_functional_continues", () => SelfScenarioConversion(3)),
            ("04_output_outside_root", () => SelfScenarioConversion(4)),
            ("05_naming_sentinel_modified", SelfScenarioNamingSentinel),
            ("06_exception_after_source_modify", () => SelfScenarioConversion(6)),
            ("07_build_altered_same_size", SelfScenarioBuildAltered),
            ("08_flix_job_residual", () => SelfScenarioConversion(8)),
            ("09_prior_cell_file_altered", () => SelfScenarioConversion(9)),
            ("10_naming_first_pass_compromised", SelfScenarioNamingSequenceCompromised)
        })
        {
            SelfScenarioResult outcome;
            try { outcome = run(); }
            catch (Exception ex) { outcome = new SelfScenarioResult(false, 0, 0, null, null, ex.Message); }
            Console.WriteLine(name + ": " + (outcome.Passed ? "superato" : "fallito"));
            if (!outcome.Passed) originalFailed++;
            results.Add(new { name, outcome.Passed, outcome.Calls, outcome.NotRun, outcome.ExitKind, outcome.Cause, outcome.Path });
        }
        var supplementalResults = new List<object>();
        int supplementalFailed = 0;
        foreach (var (name, run) in new (string, Func<SelfScenarioResult>)[]
        {
            ("S11_build_guard_integration", SupplementalBuildGuardIntegration),
            ("S12_naming_first_pass_halt", SupplementalNamingFirstPassHalt),
            ("S13_protected_build_mismatch", SupplementalProtectedBuildMismatch),
            ("S14_valid_naming_sequence", SupplementalValidNamingSequence)
        })
        {
            SelfScenarioResult outcome;
            try { outcome = run(); }
            catch (Exception ex) { outcome = new SelfScenarioResult(false, 0, 0, null, null, ex.Message); }
            Console.WriteLine(name + ": " + (outcome.Passed ? "superato" : "fallito"));
            if (!outcome.Passed) supplementalFailed++;
            supplementalResults.Add(new { name, outcome.Passed, outcome.Calls, outcome.NotRun, outcome.ExitKind, outcome.Cause, outcome.Path });
        }
        int originalPassed = 10 - originalFailed;
        int supplementalPassed = 4 - supplementalFailed;
        int passed = originalPassed + supplementalPassed;
        int failed = originalFailed + supplementalFailed;
        int notRun = 0;
        try
        {
            string overall = failed == 0 ? "PASS" : "FAIL";
            var report = new
            {
                utc = DateTimeOffset.UtcNow,
                mode = "failfast-selftest",
                lab,
                originalSelfTests = 10,
                supplementalChecks = 4,
                passed,
                failed,
                notRun,
                overall,
                original = new { planned = 10, passed = originalPassed, failed = originalFailed },
                supplemental = new { planned = 4, passed = supplementalPassed, failed = supplementalFailed },
                results,
                supplementalResults
            };
            File.WriteAllText(Path.Combine(lab, "image-matrix-selftest.json"), JsonSerializer.Serialize(report, JsonOptions), Utf8);
        }
        catch { failed++; }
        string overallLine = failed == 0 ? "PASS" : "FAIL";
        Console.WriteLine("Original self-tests: 10. Supplemental checks: 4. Passed=" + passed + ", failed=" + failed + ", notRun=" + notRun + ". Overall=" + overallLine + ". Laboratorio: " + lab);
        return failed == 0 ? 0 : 1;
    }

    sealed record SelfScenarioResult(bool Passed, int Calls, int NotRun, string? ExitKind, string? Cause, string? Path);

    static SelfScenarioResult SelfScenarioConversion(int scenario)
    {
        string lab = Path.Combine(Path.GetTempPath(), "Flix-ff-" + scenario + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(lab);
        string folder = Path.Combine(lab, "batch");
        Directory.CreateDirectory(folder);
        if (!TryCreateSample(Path.Combine(folder, "a.png"), ".png", out _, out SKColor[] probesA)) return new(false, 0, 0, null, null, "fixture");
        if (!TryCreateSample(Path.Combine(folder, "b.png"), ".png", out _, out SKColor[] probesB)) return new(false, 0, 0, null, null, "fixture");
        string refJpg = Path.Combine(folder, "ref.jpg");
        if (!TryCreateSample(refJpg, ".jpg", out _, out _)) return new(false, 0, 0, null, null, "fixture");
        var cells = new[]
        {
            new PlannedCell("ST-C01", "conversion", ".png", "JPG", Path.Combine(folder, "a.png"), probesA),
            new PlannedCell("ST-C02", "conversion", ".png", "JPG", Path.Combine(folder, "b.png"), probesB),
            new PlannedCell("ST-C03", "conversion", ".png", "JPG", Path.Combine(folder, "b.png"), probesB)
        };
        var rows = cells.Select(c => new MatrixRow(c.Id, c.Extension, c.Destination, "non eseguito", "", null, null)).ToList();
        int calls = 0;
        bool halted = false;
        string? cause = null, path = null, stopCell = null;
        string? lastAcceptedOutput = null;
        string? priorOutputHashBefore = null;
        string? priorOutputHashAfter = null;
        string? prepError = null;
        SimulationConvert = (paths, formats, _) =>
        {
            calls++;
            string dir = Path.GetDirectoryName(paths[0])!;
            string output = Path.Combine(dir, "sim-" + calls + "." + ConversionEngine.Extension(formats[0]));
            if (scenario == 1 && calls == 1) File.WriteAllBytes(paths[0], [0x0D]);
            if (scenario == 2 && calls == 1) File.Delete(paths[0]);
            if (scenario == 3 && calls == 1) return [new ConversionResult(paths[0], formats[0], [], "errore funzionale simulato")];
            if (scenario == 4 && calls == 1)
            {
                string declared = Path.Combine(Path.GetTempPath(), "Flix-ff4-declared-" + Guid.NewGuid().ToString("N") + ".jpg");
                string physical = Path.Combine(lab, "inside.jpg");
                WriteSyntheticOutput(physical, "JPG");
                return [new ConversionResult(paths[0], formats[0], [declared], null)];
            }
            if (scenario == 6 && calls == 1) { File.WriteAllBytes(paths[0], [0x0E]); throw new InvalidOperationException("Eccezione simulata post-modifica sorgente."); }
            if (scenario == 8 && calls == 1)
            {
                Directory.CreateDirectory(Path.Combine(dir, ".flix-job-residual"));
                WriteSyntheticOutput(output, formats[0]);
                return [new ConversionResult(paths[0], formats[0], [output], null)];
            }
            if (scenario == 9 && calls == 1)
            {
                File.Copy(refJpg, output, true);
                lastAcceptedOutput = Path.GetFullPath(output);
                return [new ConversionResult(paths[0], formats[0], [output], null)];
            }
            if (scenario == 9 && calls == 2)
            {
                if (string.IsNullOrWhiteSpace(lastAcceptedOutput) || !File.Exists(lastAcceptedOutput))
                {
                    prepError = "Preparazione: output precedente assente, simulazione non iniettata.";
                    WriteSyntheticOutput(output, formats[0]);
                    return [new ConversionResult(paths[0], formats[0], [output], null)];
                }
                priorOutputHashBefore = Hash(lastAcceptedOutput);
                File.WriteAllText(lastAcceptedOutput, "alterato");
                priorOutputHashAfter = Hash(lastAcceptedOutput);
                if (string.Equals(priorOutputHashBefore, priorOutputHashAfter, StringComparison.Ordinal))
                    prepError = "Preparazione: alterazione inefficace.";
                WriteSyntheticOutput(output, formats[0]);
                return [new ConversionResult(paths[0], formats[0], [output], null)];
            }
            if (calls > 1)
            {
                string good = Path.Combine(dir, "sim-" + calls + ".jpg");
                File.Copy(refJpg, good, true);
                return [new ConversionResult(paths[0], formats[0], [good], null)];
            }
            WriteSyntheticOutput(output, formats[0]);
            return [new ConversionResult(paths[0], formats[0], [output], null)];
        };
        try
        {
            var manifest = new RootManifest(lab);
            manifest.Capture();
            foreach (var cell in cells)
            {
                if (halted)
                {
                    int idx = rows.FindIndex(r => r.Id == cell.Id);
                    if (idx >= 0 && rows[idx].Result == "non eseguito") rows[idx] = rows[idx] with { Result = "non eseguito", Detail = "fail-fast" };
                    continue;
                }
                try
                {
                    var row = ExecuteConversionCell(cell, lab, manifest, null);
                    int idx = rows.FindIndex(r => r.Id == cell.Id);
                    if (idx >= 0) rows[idx] = row;
                    manifest.Capture();
                    if (scenario == 9 && string.Equals(cell.Id, "ST-C01", StringComparison.Ordinal)
                        && (row.Result != "superato" || string.IsNullOrWhiteSpace(lastAcceptedOutput) || !File.Exists(lastAcceptedOutput)))
                    {
                        prepError ??= "Preparazione: prima cella senza output accettato.";
                        int notRunPrep = rows.Count(r => r.Result == "non eseguito");
                        TryWriteSelfScenarioReport(lab, scenario, rows, false, null, prepError);
                        return new SelfScenarioResult(false, calls, notRunPrep, null, prepError, lastAcceptedOutput ?? path);
                    }
                }
                catch (IntegrityHaltException ex)
                {
                    halted = true;
                    stopCell = ex.CellId;
                    cause = ex.Cause;
                    path = ex.FilePath;
                    int idx = rows.FindIndex(r => r.Id == cell.Id);
                    if (idx >= 0) rows[idx] = new MatrixRow(cell.Id, cell.Extension, cell.Destination, "fallito", ex.Cause, ex.FilePath, "INTEGRITY");
                }
            }
            int notRun = rows.Count(r => r.Result == "non eseguito");
            bool reportOk = TryWriteSelfScenarioReport(lab, scenario, rows, halted, stopCell, cause);
            return scenario switch
            {
                1 or 2 or 4 or 6 or 8 => new SelfScenarioResult(
                    halted && calls == 1 && notRun >= 2 && string.Equals(stopCell, "ST-C01", StringComparison.Ordinal) && reportOk,
                    calls, notRun, "integrity-3", cause, path),
                3 => new SelfScenarioResult(
                    rows[0].Result == "fallito" && rows[0].Classification == "FUNCTIONAL" && !halted && calls >= 2 && rows[2].Result != "non eseguito" && reportOk,
                    calls, notRun, "functional-continue", null, null),
                9 => new SelfScenarioResult(
                    string.IsNullOrWhiteSpace(prepError)
                        && halted
                        && calls == 2
                        && notRun == 1
                        && string.Equals(stopCell, "ST-C02", StringComparison.Ordinal)
                        && rows[0].Result == "superato"
                        && rows[2].Result == "non eseguito"
                        && cause != null
                        && (cause.Contains("preesistente", StringComparison.OrdinalIgnoreCase)
                            || cause.Contains("modificat", StringComparison.OrdinalIgnoreCase))
                        && priorOutputHashBefore != null
                        && priorOutputHashAfter != null
                        && !string.Equals(priorOutputHashBefore, priorOutputHashAfter, StringComparison.Ordinal)
                        && lastAcceptedOutput != null
                        && File.Exists(lastAcceptedOutput)
                        && !string.Equals(Hash(lastAcceptedOutput), priorOutputHashBefore, StringComparison.Ordinal)
                        && reportOk,
                    calls, notRun, "integrity-3", cause, path),
                _ => new SelfScenarioResult(false, calls, notRun, null, null, "scenario sconosciuto")
            };
        }
        finally { SimulationConvert = null; }
    }

    static SelfScenarioResult SelfScenarioNamingSentinel()
    {
        string lab = Path.Combine(Path.GetTempPath(), "Flix-ff-5-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(lab);
        string folder = Path.Combine(lab, "naming-sentinel");
        int calls = 0;
        string? hashBeforeAlter = null;
        string? hashAfterAlter = null;
        string? prepError = null;
        SimulationConvert = (paths, formats, _) =>
        {
            calls++;
            string dir = Path.GetDirectoryName(paths[0])!;
            string monitored = Path.Combine(dir, "campione.converted.jpg");
            if (!File.Exists(monitored))
            {
                prepError = "Preparazione: sentinella assente dopo la baseline.";
                string missingOutput = Path.Combine(dir, "campione.converted (1).jpg");
                WriteSyntheticOutput(missingOutput, "JPG");
                return [new ConversionResult(paths[0], formats[0], [missingOutput], null)];
            }
            hashBeforeAlter = Hash(monitored);
            File.AppendAllText(monitored, "X");
            hashAfterAlter = Hash(monitored);
            if (string.Equals(hashBeforeAlter, hashAfterAlter, StringComparison.Ordinal))
                prepError = "Preparazione: alterazione sentinella inefficace.";
            string output = Path.Combine(dir, "campione.converted (1).jpg");
            WriteSyntheticOutput(output, "JPG");
            return [new ConversionResult(paths[0], formats[0], [output], null)];
        };
        try
        {
            Directory.CreateDirectory(folder);
            string sentinel = Path.Combine(folder, "campione.converted.jpg");
            File.WriteAllBytes(sentinel, Encoding.ASCII.GetBytes(SentinelText));
            var manifest = new RootManifest(lab);
            manifest.Capture();
            var rows = new List<MatrixRow>
            {
                new("ST-N05", ".png", "JPG (destinazione esistente)", "non eseguito", "", null, null),
                new("ST-N10", ".png", "JPG (due passate)", "non eseguito", "", null, null)
            };
            try
            {
                NamingCollisionControlled("ST-N05", folder, lab, manifest, null);
                int notRunOnMiss = 1;
                TryWriteSelfScenarioReport(lab, 5, rows, false, null, prepError ?? "atteso INTEGRITY");
                if (hashBeforeAlter == null || !string.IsNullOrWhiteSpace(prepError))
                    return new SelfScenarioResult(false, calls, notRunOnMiss, null, prepError ?? "Preparazione: sentinella non alterata dopo la baseline.", sentinel);
                return new SelfScenarioResult(false, calls, notRunOnMiss, null, "atteso INTEGRITY", sentinel);
            }
            catch (IntegrityHaltException ex)
            {
                rows[0] = new MatrixRow("ST-N05", ".png", "JPG (destinazione esistente)", "fallito", ex.Cause, ex.FilePath, "INTEGRITY");
                int notRun = 1;
                bool reportOk = TryWriteSelfScenarioReport(lab, 5, rows, true, ex.CellId, ex.Cause);
                string originalHash = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(SentinelText)));
                bool sentinelExists = File.Exists(sentinel);
                bool hashChanged = hashBeforeAlter != null && hashAfterAlter != null
                    && !string.Equals(hashBeforeAlter, hashAfterAlter, StringComparison.Ordinal);
                bool stillAltered = sentinelExists && !string.Equals(Hash(sentinel), originalHash, StringComparison.Ordinal);
                bool causeOk = ex.Cause.Contains("Sentinel", StringComparison.OrdinalIgnoreCase)
                    || ex.Cause.Contains("preesistente", StringComparison.OrdinalIgnoreCase);
                bool pathOk = !string.IsNullOrWhiteSpace(ex.FilePath)
                    && (string.Equals(Path.GetFullPath(ex.FilePath), Path.GetFullPath(sentinel), StringComparison.OrdinalIgnoreCase)
                        || Path.GetFileName(ex.FilePath).Equals("campione.converted.jpg", StringComparison.OrdinalIgnoreCase));
                bool ok = string.IsNullOrWhiteSpace(prepError)
                    && causeOk
                    && pathOk
                    && calls == 1
                    && notRun == 1
                    && string.Equals(ex.CellId, "ST-N05", StringComparison.Ordinal)
                    && sentinelExists
                    && hashChanged
                    && stillAltered
                    && reportOk;
                return new SelfScenarioResult(ok, calls, notRun, "integrity-3", ex.Cause, sentinel);
            }
        }
        finally { SimulationConvert = null; }
    }

    static SelfScenarioResult SelfScenarioBuildAltered()
    {
        string lab = Path.Combine(Path.GetTempPath(), "Flix-ff-7-" + Guid.NewGuid().ToString("N")[..6]);
        string build = Path.Combine(lab, "build-synthetic");
        Directory.CreateDirectory(build);
        string lib = Path.Combine(build, "Flix.dll");
        byte[] original = Enumerable.Repeat((byte)'A', 128).ToArray();
        File.WriteAllBytes(lib, original);
        DateTime stamp = File.GetLastWriteTimeUtc(lib);
        var guard = new BuildInventoryGuard(build);
        guard.CaptureBaseline();
        byte[] altered = (byte[])original.Clone();
        altered[0] = (byte)'B';
        File.WriteAllBytes(lib, altered);
        File.SetLastWriteTimeUtc(lib, stamp);
        int conversionCalls = 0;
        SimulationConvert = (paths, formats, _) =>
        {
            conversionCalls++;
            string output = Path.Combine(Path.GetDirectoryName(paths[0])!, "sim-1.jpg");
            WriteSyntheticOutput(output, "JPG");
            return [new ConversionResult(paths[0], formats[0], [output], null)];
        };
        var rows = new List<MatrixRow>
        {
            new("ST-C01", ".png", "JPG", "non eseguito", "", null, null)
        };
        try
        {
            try
            {
                guard.VerifyAllOrHalt("ST-B07");
                rows[0] = rows[0] with { Result = "fallito", Detail = "BuildGuard non ha arrestato la conversione." };
                TryWriteSelfScenarioReport(lab, 7, rows, false, null, "atteso halt");
                return new SelfScenarioResult(false, conversionCalls, 0, null, null, "atteso halt");
            }
            catch (IntegrityHaltException ex)
            {
                rows[0] = rows[0] with { Result = "non eseguito", Detail = "fail-fast" };
                int notRun = 1;
                bool reportOk = TryWriteSelfScenarioReport(lab, 7, rows, true, ex.CellId, ex.Cause);
                bool ok = ex.Cause.Contains("modificato", StringComparison.OrdinalIgnoreCase)
                    && new FileInfo(lib).Length == original.Length
                    && conversionCalls == 0
                    && notRun == 1
                    && reportOk;
                return new SelfScenarioResult(ok, conversionCalls, notRun, "integrity-3", ex.Cause, lib);
            }
        }
        finally { SimulationConvert = null; }
    }

    static SelfScenarioResult SelfScenarioNamingSequenceCompromised()
    {
        string lab = Path.Combine(Path.GetTempPath(), "Flix-ff-10-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(lab);
        string folder = Path.Combine(lab, "naming-sequence");
        int calls = 0;
        SimulationConvert = (paths, formats, _) =>
        {
            calls++;
            string dir = Path.GetDirectoryName(paths[0])!;
            if (calls == 1)
            {
                string primary = Path.Combine(dir, "campione.converted.jpg");
                WriteSyntheticOutput(primary, "JPG");
                return [new ConversionResult(paths[0], formats[0], [primary], null)];
            }
            string numbered = Path.Combine(dir, "campione.converted (1).jpg");
            WriteSyntheticOutput(numbered, "JPG");
            File.WriteAllText(Path.Combine(dir, "campione.converted.jpg"), "compromesso");
            return [new ConversionResult(paths[0], formats[0], [numbered], null)];
        };
        try
        {
            var manifest = new RootManifest(lab);
            manifest.Capture();
            try
            {
                NamingSequenceControlled("ST-N10", folder, lab, manifest, null);
                return new SelfScenarioResult(false, calls, 0, null, null, "atteso INTEGRITY");
            }
            catch (IntegrityHaltException ex)
            {
                var rows = new List<MatrixRow>
                {
                    new("ST-N10", ".png", "JPG (due passate)", "fallito", ex.Cause, ex.FilePath, "INTEGRITY")
                };
                TryWriteSelfScenarioReport(lab, 10, rows, true, ex.CellId, ex.Cause);
                bool ok = calls == 2 && ex.Cause.Contains("compromess", StringComparison.OrdinalIgnoreCase);
                return new SelfScenarioResult(ok, calls, 0, "integrity-3", ex.Cause, Path.Combine(folder, "campione.converted.jpg"));
            }
        }
        finally { SimulationConvert = null; }
    }

    static void RunSimulatedConversionLoop(IReadOnlyList<PlannedCell> cells, List<MatrixRow> rows, string root, RootManifest manifest, BuildInventoryGuard? guard, ref bool halted, ref string? stopCell, ref string? cause, ref string? path)
    {
        foreach (PlannedCell cell in cells)
        {
            if (halted)
            {
                int skip = rows.FindIndex(r => r.Id == cell.Id);
                if (skip >= 0 && rows[skip].Result == "non eseguito")
                    rows[skip] = rows[skip] with { Result = "non eseguito", Detail = "fail-fast" };
                continue;
            }
            try
            {
                MatrixRow row = ExecuteConversionCell(cell, root, manifest, guard);
                int idx = rows.FindIndex(r => r.Id == cell.Id);
                if (idx >= 0) rows[idx] = row;
                manifest.Capture();
                guard?.VerifyAllOrHalt(cell.Id);
            }
            catch (IntegrityHaltException ex)
            {
                halted = true;
                stopCell = ex.CellId;
                cause = ex.Cause;
                path = ex.FilePath;
                int idx = rows.FindIndex(r => r.Id == cell.Id);
                if (idx >= 0) rows[idx] = new MatrixRow(cell.Id, cell.Extension, cell.Destination, "fallito", ex.Cause, ex.FilePath, "INTEGRITY");
            }
        }
    }

    static SelfScenarioResult SupplementalBuildGuardIntegration()
    {
        string lab = Path.Combine(Path.GetTempPath(), "Flix-ff-s11-" + Guid.NewGuid().ToString("N")[..6]);
        string build = Path.Combine(lab, "build-synthetic");
        string root = Path.Combine(lab, "matrix");
        string folder = Path.Combine(root, "batch");
        Directory.CreateDirectory(build);
        Directory.CreateDirectory(folder);
        string lib = Path.Combine(build, "Flix.dll");
        byte[] original = Enumerable.Repeat((byte)'A', 128).ToArray();
        File.WriteAllBytes(lib, original);
        string hashBefore = Hash(lib);
        DateTime stamp = File.GetLastWriteTimeUtc(lib);
        string runningDll = Path.Combine(AppContext.BaseDirectory, "Flix.dll");
        string? runningHashBefore = File.Exists(runningDll) ? Hash(runningDll) : null;
        if (!TryCreateSample(Path.Combine(folder, "a.png"), ".png", out _, out SKColor[] probesA))
            return new SelfScenarioResult(false, 0, 0, null, null, "fixture");
        if (!TryCreateSample(Path.Combine(folder, "b.png"), ".png", out _, out SKColor[] probesB))
            return new SelfScenarioResult(false, 0, 0, null, null, "fixture");
        var cells = new[]
        {
            new PlannedCell("ST-C01", "conversion", ".png", "JPG", Path.Combine(folder, "a.png"), probesA),
            new PlannedCell("ST-C02", "conversion", ".png", "JPG", Path.Combine(folder, "b.png"), probesB)
        };
        var rows = cells.Select(c => new MatrixRow(c.Id, c.Extension, c.Destination, "non eseguito", "", null, null)).ToList();
        int calls = 0;
        SimulationConvert = (paths, formats, _) =>
        {
            calls++;
            if (calls == 1)
            {
                byte[] altered = (byte[])original.Clone();
                altered[0] = (byte)'B';
                File.WriteAllBytes(lib, altered);
                File.SetLastWriteTimeUtc(lib, stamp);
            }
            string output = Path.Combine(Path.GetDirectoryName(paths[0])!, "sim-" + calls + ".jpg");
            WriteSyntheticOutput(output, "JPG");
            return [new ConversionResult(paths[0], formats[0], [output], null)];
        };
        try
        {
            var guard = new BuildInventoryGuard(build);
            guard.CaptureBaseline();
            var manifest = new RootManifest(root);
            manifest.Capture();
            bool halted = false;
            string? cause = null, path = null, stopCell = null;
            RunSimulatedConversionLoop(cells, rows, root, manifest, guard, ref halted, ref stopCell, ref cause, ref path);
            int notRun = rows.Count(r => r.Result == "non eseguito");
            bool reportOk = TryWriteSelfScenarioReport(lab, 11, rows, halted, stopCell, cause);
            string hashAfter = Hash(lib);
            bool runningUnchanged = runningHashBefore == null || (File.Exists(runningDll) && Hash(runningDll) == runningHashBefore);
            bool ok = halted
                && calls == 1
                && notRun == 1
                && string.Equals(stopCell, "ST-C01", StringComparison.Ordinal)
                && cause != null
                && cause.Contains("modificato", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(hashBefore, hashAfter, StringComparison.Ordinal)
                && new FileInfo(lib).Length == original.Length
                && File.Exists(lib)
                && runningUnchanged
                && rows[1].Result == "non eseguito"
                && reportOk;
            return new SelfScenarioResult(ok, calls, notRun, "integrity-3", cause, lib);
        }
        finally { SimulationConvert = null; }
    }

    static SelfScenarioResult SupplementalNamingFirstPassHalt()
    {
        string lab = Path.Combine(Path.GetTempPath(), "Flix-ff-s12-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(lab);
        string folder = Path.Combine(lab, "naming-sequence");
        int calls = 0;
        string? sourcePath = null;
        string? sourceHashBefore = null;
        string? sourceHashAfter = null;
        SimulationConvert = (paths, formats, _) =>
        {
            calls++;
            sourcePath = paths[0];
            if (calls == 1)
            {
                sourceHashBefore = Hash(paths[0]);
                File.WriteAllBytes(paths[0], [0x0F]);
                sourceHashAfter = Hash(paths[0]);
                throw new InvalidOperationException("Eccezione simulata durante la prima passata naming.");
            }
            string numbered = Path.Combine(Path.GetDirectoryName(paths[0])!, "campione.converted (1).jpg");
            WriteSyntheticOutput(numbered, "JPG");
            return [new ConversionResult(paths[0], formats[0], [numbered], null)];
        };
        try
        {
            var manifest = new RootManifest(lab);
            manifest.Capture();
            try
            {
                NamingSequenceControlled("ST-S12", folder, lab, manifest, null);
                return new SelfScenarioResult(false, calls, 0, null, null, "atteso INTEGRITY");
            }
            catch (IntegrityHaltException ex)
            {
                string numbered = Path.Combine(folder, "campione.converted (1).jpg");
                var rows = new List<MatrixRow>
                {
                    new("ST-S12", ".png", "JPG (due passate)", "fallito", ex.Cause, ex.FilePath, "INTEGRITY")
                };
                bool reportOk = TryWriteSelfScenarioReport(lab, 12, rows, true, ex.CellId, ex.Cause);
                bool sourceAltered = sourcePath != null && File.Exists(sourcePath)
                    && sourceHashBefore != null && sourceHashAfter != null
                    && !string.Equals(sourceHashBefore, sourceHashAfter, StringComparison.Ordinal)
                    && !string.Equals(Hash(sourcePath), sourceHashBefore, StringComparison.Ordinal);
                bool ok = calls == 1
                    && string.Equals(ex.CellId, "ST-S12", StringComparison.Ordinal)
                    && ex.Cause.Contains("SHA-256", StringComparison.OrdinalIgnoreCase)
                    && !File.Exists(numbered)
                    && sourceAltered
                    && reportOk;
                return new SelfScenarioResult(ok, calls, 0, "integrity-3", ex.Cause, sourcePath);
            }
        }
        finally { SimulationConvert = null; }
    }

    static SelfScenarioResult SupplementalProtectedBuildMismatch()
    {
        string lab = Path.Combine(Path.GetTempPath(), "Flix-ff-s13-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(lab);
        string altBuild = Path.Combine(lab, "synthetic-other-build");
        Directory.CreateDirectory(altBuild);
        File.WriteAllBytes(Path.Combine(altBuild, "placeholder.txt"), Encoding.ASCII.GetBytes("synthetic-build"));
        string rootMismatch = Path.Combine(lab, "matrix-root-mismatch");
        string rootMatch = Path.Combine(lab, "matrix-root-match");
        Directory.CreateDirectory(rootMismatch);
        Directory.CreateDirectory(rootMatch);
        string runningDll = Path.Combine(AppContext.BaseDirectory, "Flix.dll");
        string? runningHashBefore = File.Exists(runningDll) ? Hash(runningDll) : null;
        TextWriter priorError = Console.Error;
        int mismatchCode;
        int matchCode;
        string mismatchErr;
        string matchErr;
        SimulationConvert = null;
        try
        {
            var mismatchWriter = new StringWriter();
            Console.SetError(mismatchWriter);
            mismatchCode = RunMatrix(rootMismatch, altBuild);
            mismatchErr = mismatchWriter.ToString();
            var matchWriter = new StringWriter();
            Console.SetError(matchWriter);
            string running = NormalizeDirectoryForCompare(AppContext.BaseDirectory);
            string runningWithSlash = running + Path.DirectorySeparatorChar;
            matchCode = RunMatrix(rootMatch, runningWithSlash);
            matchErr = matchWriter.ToString();
        }
        finally
        {
            Console.SetError(priorError);
            SimulationConvert = null;
        }
        string? equalNorm = ProtectedBuildMismatch(NormalizeDirectoryForCompare(AppContext.BaseDirectory) + Path.DirectorySeparatorChar);
        bool mismatchRejected = mismatchCode != 0
            && mismatchErr.Contains("coincidere", StringComparison.OrdinalIgnoreCase);
        bool matchAccepted = matchCode == 2
            && matchErr.Contains("già presente", StringComparison.OrdinalIgnoreCase)
            && equalNorm == null;
        bool noJpgMismatch = !Directory.EnumerateFiles(rootMismatch, "*", SearchOption.AllDirectories)
            .Any(file => Path.GetExtension(file).Equals(".jpg", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(file).StartsWith("campione", StringComparison.OrdinalIgnoreCase));
        bool noJpgMatch = !Directory.EnumerateFiles(rootMatch, "*", SearchOption.AllDirectories)
            .Any(file => Path.GetExtension(file).Equals(".jpg", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(file).StartsWith("campione", StringComparison.OrdinalIgnoreCase));
        bool runningUnchanged = runningHashBefore == null || (File.Exists(runningDll) && Hash(runningDll) == runningHashBefore);
        var rows = new List<MatrixRow>
        {
            new("ST-S13", ".png", "JPG", mismatchRejected && matchAccepted ? "superato" : "fallito",
                "mismatchCode=" + mismatchCode + "; matchCode=" + matchCode + "; mismatch=" + mismatchErr.Trim() + "; match=" + matchErr.Trim(),
                null, mismatchRejected ? "INTEGRITY" : null)
        };
        bool reportOk = TryWriteSelfScenarioReport(lab, 13, rows, false, "ST-S13", mismatchErr.Trim());
        bool ok = mismatchRejected && matchAccepted && noJpgMismatch && noJpgMatch && runningUnchanged && reportOk;
        return new SelfScenarioResult(ok, 0, 0, mismatchRejected ? "protected-mismatch" : null, mismatchErr.Trim(), altBuild);
    }

    static SelfScenarioResult SupplementalValidNamingSequence()
    {
        string lab = Path.Combine(Path.GetTempPath(), "Flix-ff-s14-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(lab);
        string folder = Path.Combine(lab, "naming-sequence");
        int calls = 0;
        string? sourcePath = null;
        string? sourceHashBefore = null;
        string? sourceHashAfter = null;
        string? primaryHashAfterFirst = null;
        string? primaryHashAfterSecond = null;
        string? prepError = null;
        SimulationConvert = (paths, formats, _) =>
        {
            calls++;
            sourcePath = paths[0];
            string dir = Path.GetDirectoryName(paths[0])!;
            if (calls == 1)
            {
                sourceHashBefore = Hash(paths[0]);
                string primary = Path.Combine(dir, "campione.converted.jpg");
                WriteSyntheticOutput(primary, "JPG");
                primaryHashAfterFirst = Hash(primary);
                return [new ConversionResult(paths[0], formats[0], [primary], null)];
            }
            if (calls == 2)
            {
                string numbered = Path.Combine(dir, "campione.converted (1).jpg");
                WriteSyntheticOutput(numbered, "JPG");
                string primary = Path.Combine(dir, "campione.converted.jpg");
                primaryHashAfterSecond = File.Exists(primary) ? Hash(primary) : null;
                sourceHashAfter = Hash(paths[0]);
                return [new ConversionResult(paths[0], formats[0], [numbered], null)];
            }
            prepError = "Preparazione: SimulationConvert invocato oltre due volte.";
            string extra = Path.Combine(dir, "sim-extra.jpg");
            WriteSyntheticOutput(extra, "JPG");
            return [new ConversionResult(paths[0], formats[0], [extra], null)];
        };
        try
        {
            var manifest = new RootManifest(lab);
            manifest.Capture();
            MatrixRow row;
            try
            {
                row = NamingSequenceControlled("ST-S14", folder, lab, manifest, null);
            }
            catch (IntegrityHaltException ex)
            {
                var failedRows = new List<MatrixRow>
                {
                    new("ST-S14", ".png", "JPG (due passate)", "fallito", ex.Cause, ex.FilePath, "INTEGRITY")
                };
                TryWriteSelfScenarioReport(lab, 14, failedRows, true, ex.CellId, ex.Cause);
                return new SelfScenarioResult(false, calls, 0, "integrity-3", ex.Cause, ex.FilePath);
            }
            string primaryPath = Path.Combine(folder, "campione.converted.jpg");
            string numberedPath = Path.Combine(folder, "campione.converted (1).jpg");
            string[] present = Directory.EnumerateFiles(folder).Select(Path.GetFullPath).ToArray();
            var lateSnapshot = Snapshot(folder);
            string? lateProblem = OverwriteProblem(lateSnapshot, folder, [numberedPath]);
            bool oldLogicFalsePositive = string.Equals(lateProblem, "File creati non coincidenti con l'output dichiarato.", StringComparison.Ordinal);
            var rows = new List<MatrixRow> { row };
            bool reportOk = TryWriteSelfScenarioReport(lab, 14, rows, false, null, lateProblem);
            try
            {
                var proof = new
                {
                    calls,
                    oldLogicLateSnapshotWouldFail = oldLogicFalsePositive,
                    lateSnapshotProblem = lateProblem,
                    lateSnapshotFileCount = lateSnapshot.Count,
                    primaryHashAfterFirst,
                    primaryHashAfterSecond,
                    sourceHashBefore,
                    sourceHashAfter
                };
                File.WriteAllText(Path.Combine(lab, "s14-snapshot-proof.json"), JsonSerializer.Serialize(proof, JsonOptions), Utf8);
            }
            catch { reportOk = false; }
            bool sourceOk = sourcePath != null && File.Exists(sourcePath)
                && sourceHashBefore != null && sourceHashAfter != null
                && string.Equals(sourceHashBefore, sourceHashAfter, StringComparison.Ordinal)
                && string.Equals(Hash(sourcePath), sourceHashBefore, StringComparison.Ordinal);
            bool primaryOk = File.Exists(primaryPath)
                && primaryHashAfterFirst != null
                && primaryHashAfterSecond != null
                && string.Equals(primaryHashAfterFirst, primaryHashAfterSecond, StringComparison.Ordinal)
                && string.Equals(Hash(primaryPath), primaryHashAfterFirst, StringComparison.Ordinal);
            bool namesOk = row.Result == "superato"
                && row.Classification == null
                && string.Equals(row.Output, "campione.converted.jpg + (1)", StringComparison.Ordinal);
            bool noUnexpected = present.Length == 3
                && present.Any(p => Path.GetFileName(p).Equals("campione.png", StringComparison.OrdinalIgnoreCase))
                && present.Any(p => Path.GetFileName(p).Equals("campione.converted.jpg", StringComparison.OrdinalIgnoreCase))
                && present.Any(p => Path.GetFileName(p).Equals("campione.converted (1).jpg", StringComparison.OrdinalIgnoreCase));
            bool noTemps = !Directory.EnumerateDirectories(folder).Any();
            bool ok = string.IsNullOrWhiteSpace(prepError)
                && calls == 2
                && sourceOk
                && primaryOk
                && File.Exists(numberedPath)
                && namesOk
                && noUnexpected
                && noTemps
                && oldLogicFalsePositive
                && reportOk;
            return new SelfScenarioResult(ok, calls, 0, ok ? "naming-sequence-pass" : null, lateProblem, primaryPath);
        }
        finally { SimulationConvert = null; }
    }

    static void WriteSyntheticOutput(string path, string format)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (format == "JPG") File.WriteAllBytes(path, [0xFF, 0xD8, 0xFF, 0xD9]);
        else if (format == "WEBP") File.WriteAllBytes(path, [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P']);
        else if (format == "BMP") File.WriteAllBytes(path, [(byte)'B', (byte)'M', 0, 0, 0, 0, 0, 0, 0, 0]);
        else File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
    }

    static bool TryWriteSelfScenarioReport(string lab, int scenario, List<MatrixRow> rows, bool halted, string? stopCell, string? cause)
    {
        try
        {
            var payload = new { scenario, halted, stopCell, cause, rows, completeReport = true };
            File.WriteAllText(Path.Combine(lab, "selftest-scenario-" + scenario + ".json"), JsonSerializer.Serialize(payload, JsonOptions), Utf8);
            return true;
        }
        catch { return false; }
    }


    static bool TryCreateSample(string path, string extension, out string error, out SKColor[] probes)
    {
        probes = new SKColor[Probes.Length];
        error = "";
        try
        {
            using (var image = DrawSample())
                ConversionEngine.WriteImage(image, path, WriteFormat(extension));
            string? magic = DetectMagic(File.ReadAllBytes(path));
            string expectedMagic = extension is ".jpg" or ".jpeg" ? "JPG" : extension is ".tif" or ".tiff" ? "TIFF" : extension.TrimStart('.').ToUpperInvariant();
            if (magic != expectedMagic) { error = "Campione " + extension + " con firma " + (magic ?? "sconosciuta") + "."; return false; }
            using var decoded = ConversionEngine.ReadImage(path);
            if (decoded.Width != Width || decoded.Height != Height)
            {
                error = "Campione " + extension + " decodificato a " + decoded.Width + "x" + decoded.Height + ".";
                return false;
            }
            int tolerance = extension is ".jpg" or ".jpeg" or ".webp" ? 42 : extension == ".gif" ? 48 : 8;
            for (int i = 0; i < Probes.Length; i++)
            {
                probes[i] = decoded.GetPixel(Probes[i].X, Probes[i].Y);
                if (!Recognizable(Probes[i].Name, probes[i]) || !Near(probes[i], Ideal[i], tolerance))
                {
                    error = "Campione " + extension + " non riconoscibile nel riquadro " + Probes[i].Name + ".";
                    return false;
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            error = "Campione " + extension + " non creato: " + ex.Message;
            return false;
        }
    }

    static SKBitmap DrawSample()
    {
        var image = new SKBitmap(Width, Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var canvas = new SKCanvas(image);
        canvas.Clear(SKColors.White);
        using var paint = new SKPaint { IsAntialias = false };
        paint.Color = Ideal[0]; canvas.DrawRect(16, 12, 40, 30, paint);
        paint.Color = Ideal[1]; canvas.DrawRect(72, 12, 40, 30, paint);
        paint.Color = Ideal[2]; canvas.DrawRect(16, 54, 40, 30, paint);
        paint.Color = Ideal[3]; canvas.DrawRect(72, 54, 40, 30, paint);
        return image;
    }

    static string WriteFormat(string extension) => extension switch
    {
        ".jpg" or ".jpeg" => "JPG",
        ".tif" or ".tiff" => "TIFF",
        ".png" => "PNG",
        ".webp" => "WEBP",
        ".bmp" => "BMP",
        ".gif" => "GIF",
        _ => throw new InvalidOperationException("Estensione campione non prevista: " + extension)
    };

    static string[] Formats(string extension, ContextMenuCatalog.EngineSnapshot engines) =>
        ContextMenuCatalog.ForExtension(extension, engines).Select(entry => entry.TargetFormat).ToArray();

    static bool ValidJpeg(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (DetectMagic(bytes) != "JPG") return false;
        using var bitmap = ConversionEngine.ReadImage(path);
        return bitmap.Width == Width && bitmap.Height == Height;
    }

    static void InspectOutput(string output, string format, byte[] bytes, SKColor[] sourceProbes, List<string> problems)
    {
        if (format == "PDF")
        {
            using var document = UglyToad.PdfPig.PdfDocument.Open(output);
            if (document.NumberOfPages != 1) problems.Add("PDF con " + document.NumberOfPages + " pagine.");
            else
            {
                var page = document.GetPage(1);
                if (Math.Abs(page.Width - 595) > 2 || Math.Abs(page.Height - 842) > 2)
                    problems.Add("Pagina PDF " + page.Width.ToString("0.##") + "x" + page.Height.ToString("0.##") + " invece di 595x842.");
            }
            int pages = PDFtoImage.Conversion.GetPageCount(bytes);
            if (pages != 1) problems.Add("PDFtoImage legge " + pages + " pagine.");
            using var rendered = PDFtoImage.Conversion.ToImage(bytes, 0, null, new PDFtoImage.RenderOptions(Dpi: 72));
            int[] hits = CountColorHits(rendered, sourceProbes);
            for (int i = 0; i < Probes.Length; i++)
                if (hits[i] < 25) problems.Add("PDF senza area " + Probes[i].Name + " riconoscibile (" + hits[i] + " pixel).");
            return;
        }
        using var bitmap = ConversionEngine.ReadImage(output);
        if (bitmap.Width != Width || bitmap.Height != Height)
            problems.Add("Dimensioni " + bitmap.Width + "x" + bitmap.Height + " invece di " + Width + "x" + Height + ".");
        int tolerance = format is "JPG" or "WEBP" ? 42 : format == "GIF" ? 48 : 8;
        for (int i = 0; i < Probes.Length; i++)
        {
            var pixel = bitmap.GetPixel(Probes[i].X, Probes[i].Y);
            if (!Recognizable(Probes[i].Name, pixel) || !Near(pixel, sourceProbes[i], tolerance))
                problems.Add("Contenuto " + Probes[i].Name + " non coerente (" + pixel.Red + "," + pixel.Green + "," + pixel.Blue + ").");
        }
    }

    static int[] CountColorHits(SKBitmap bitmap, SKColor[] expected)
    {
        int[] hits = new int[expected.Length];
        foreach (var pixel in bitmap.Pixels)
        {
            for (int i = 0; i < expected.Length; i++)
                if (Near(pixel, expected[i], 80) && Recognizable(Probes[i].Name, pixel)) hits[i]++;
        }
        return hits;
    }

    static bool Recognizable(string name, SKColor pixel) => name switch
    {
        "rosso" => pixel.Red > pixel.Green + 50 && pixel.Red > pixel.Blue + 50,
        "verde" => pixel.Green > pixel.Red + 50 && pixel.Green > pixel.Blue + 50,
        "blu" => pixel.Blue > pixel.Red + 50 && pixel.Blue > pixel.Green + 50,
        "giallo" => pixel.Red > 170 && pixel.Green > 140 && pixel.Blue < 110 && pixel.Red > pixel.Blue + 60 && pixel.Green > pixel.Blue + 60,
        _ => false
    };

    static bool Near(SKColor pixel, SKColor expected, int tolerance) =>
        Math.Abs(pixel.Red - expected.Red) <= tolerance
        && Math.Abs(pixel.Green - expected.Green) <= tolerance
        && Math.Abs(pixel.Blue - expected.Blue) <= tolerance;

    static string? DetectMagic(byte[] data)
    {
        if (data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 && data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A) return "PNG";
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return "JPG";
        if (data.Length >= 12 && data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F' && data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P') return "WEBP";
        if (data.Length >= 2 && data[0] == (byte)'B' && data[1] == (byte)'M') return "BMP";
        if (data.Length >= 4 && ((data[0] == (byte)'I' && data[1] == (byte)'I' && data[2] == 42 && data[3] == 0) || (data[0] == (byte)'M' && data[1] == (byte)'M' && data[2] == 0 && data[3] == 42))) return "TIFF";
        if (data.Length >= 6 && data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'8' && (data[4] == (byte)'7' || data[4] == (byte)'9') && data[5] == (byte)'a') return "GIF";
        if (data.Length >= 5 && data[0] == (byte)'%' && data[1] == (byte)'P' && data[2] == (byte)'D' && data[3] == (byte)'F' && data[4] == (byte)'-') return "PDF";
        return null;
    }

    static Dictionary<string, string> Snapshot(string directory)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(directory)) map[Path.GetFullPath(file)] = Hash(file);
        return map;
    }

    static string? OverwriteProblem(Dictionary<string, string> before, string directory, string[] outputs)
    {
        foreach (var pair in before)
        {
            if (!File.Exists(pair.Key)) return "File preesistente rimosso: " + Path.GetFileName(pair.Key) + ".";
            if (!string.Equals(Hash(pair.Key), pair.Value, StringComparison.Ordinal)) return "File preesistente modificato: " + Path.GetFileName(pair.Key) + ".";
        }
        var created = Directory.EnumerateFiles(directory).Select(Path.GetFullPath).Except(before.Keys, StringComparer.OrdinalIgnoreCase).ToArray();
        var expected = outputs.Select(Path.GetFullPath).ToArray();
        if (created.Length != expected.Length || created.Except(expected, StringComparer.OrdinalIgnoreCase).Any() || expected.Except(created, StringComparer.OrdinalIgnoreCase).Any())
            return "File creati non coincidenti con l'output dichiarato.";
        if (Directory.EnumerateDirectories(directory).Any()) return "Directory temporanea .flix-job residua.";
        return null;
    }

    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    internal sealed class IntegrityHaltException : Exception
    {
        internal string CellId { get; }
        internal string Cause { get; }
        internal string? FilePath { get; }
        internal IntegrityHaltException(string cellId, string cause, string? filePath) : base(cause)
        {
            CellId = cellId;
            Cause = cause;
            FilePath = filePath;
        }
    }

    sealed record FileFingerprint(string Hash, long Size);

    internal sealed class BuildInventoryGuard
    {
        readonly string _buildRoot;
        Dictionary<string, FileFingerprint> _baseline = new(StringComparer.OrdinalIgnoreCase);

        internal BuildInventoryGuard(string buildRoot) => _buildRoot = Path.GetFullPath(buildRoot);

        internal void CaptureBaseline()
        {
            if (!Directory.Exists(_buildRoot))
                throw new IntegrityHaltException("*", "BuildGuard: cartella build assente.", _buildRoot);
            _baseline = Inventory(_buildRoot);
            if (_baseline.Count == 0)
                throw new IntegrityHaltException("*", "BuildGuard: inventario build vuoto.", _buildRoot);
        }

        internal void VerifyAllOrHalt(string cellId)
        {
            Dictionary<string, FileFingerprint> current;
            try { current = Inventory(_buildRoot); }
            catch (Exception ex)
            {
                throw new IntegrityHaltException(cellId, "BuildGuard: impossibile verificare IO: " + ex.Message, _buildRoot);
            }
            foreach (var (path, fp) in _baseline)
            {
                if (!current.TryGetValue(path, out FileFingerprint? now))
                    throw new IntegrityHaltException(cellId, "BuildGuard: file build rimosso: " + Path.GetFileName(path), path);
                if (!string.Equals(now.Hash, fp.Hash, StringComparison.Ordinal))
                    throw new IntegrityHaltException(cellId, "BuildGuard: file build modificato: " + Path.GetFileName(path), path);
            }
            foreach (string path in current.Keys.Except(_baseline.Keys, StringComparer.OrdinalIgnoreCase))
                throw new IntegrityHaltException(cellId, "BuildGuard: file build aggiunto: " + Path.GetFileName(path), path);
        }

        static Dictionary<string, FileFingerprint> Inventory(string root)
        {
            var map = new Dictionary<string, FileFingerprint>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                string full = Path.GetFullPath(file);
                map[full] = new FileFingerprint(Hash(full), new FileInfo(full).Length);
            }
            return map;
        }
    }

    internal sealed class RootManifest
    {
        readonly string _root;
        Dictionary<string, FileFingerprint> _snapshot = new(StringComparer.OrdinalIgnoreCase);

        internal RootManifest(string root) => _root = Path.GetFullPath(root);

        internal void Capture()
        {
            var map = new Dictionary<string, FileFingerprint>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(_root, file);
                if (rel.StartsWith("logs" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    && rel.EndsWith("events.jsonl", StringComparison.OrdinalIgnoreCase))
                    continue;
                map[Path.GetFullPath(file)] = new FileFingerprint(Hash(file), new FileInfo(file).Length);
            }
            if (_snapshot.Count == 0)
            {
                _snapshot = map;
                return;
            }
            foreach (var (path, prior) in _snapshot)
            {
                if (!map.TryGetValue(path, out FileFingerprint? now))
                    throw new IntegrityHaltException("*", "RootManifest: file rimosso: " + Path.GetFileName(path), path);
                if (!string.Equals(prior.Hash, now.Hash, StringComparison.Ordinal))
                    throw new IntegrityHaltException("*", "RootManifest: file modificato: " + Path.GetFileName(path), path);
            }
            _snapshot = map;
        }
    }

    internal sealed record MatrixRow(string Id, string Source, string Destination, string Result, string Detail, string? Output, string? Classification);
}