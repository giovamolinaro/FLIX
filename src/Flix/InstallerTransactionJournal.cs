using System.IO;
using System.Text;
using System.Text.Json;

namespace Flix;

/// <summary>
/// Persistenza journal a sostituzioni controllate. Una rinomina non è durabilità assoluta
/// in caso di perdita di alimentazione. La copia di generazione è ridondanza, non la decisione.
/// </summary>
internal static class InstallerTransactionJournal
{
    internal const string BackupSuffix = ".bak";
    internal const string TmpSuffix = ".tmp";
    internal const string GenerationPrefix = "active-transaction.gen.";

    internal sealed class JournalWriteResult
    {
        public bool PrimaryPersisted { get; init; }
        public bool GenerationCopied { get; init; }
        public string Error { get; init; } = "";
    }

    internal static JournalWriteResult WriteDurable(string path, string json, int generation)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new IOException("Percorso journal assente.");
        if (SetupManagerCore.IsReparsePointPublic(path)) throw new IOException("Journal su reparse point.");
        string? dir = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(dir)) throw new IOException("Directory journal assente.");
        Directory.CreateDirectory(dir);
        if (SetupManagerCore.IsReparsePointPublic(dir)) throw new IOException("Directory journal è un reparse point.");

        string tmp = path + TmpSuffix;
        byte[] payload = Encoding.UTF8.GetBytes(json);
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.WriteThrough))
        {
            fs.Write(payload, 0, payload.Length);
            fs.Flush(flushToDisk: true);
        }

        string bak = path + BackupSuffix;
        if (File.Exists(path))
            File.Replace(tmp, path, bak, ignoreMetadataErrors: true);
        else
            File.Move(tmp, path);

#if FLIX_LAB
        if (string.Equals(Environment.GetEnvironmentVariable("FLIX_TEST_JOURNAL_FAULT"), "after-replace", StringComparison.OrdinalIgnoreCase))
            return new JournalWriteResult { PrimaryPersisted = true, GenerationCopied = false, Error = "fault-after-replace" };
#endif

        string gen = Path.Combine(dir, GenerationPrefix + generation.ToString("D4") + ".json");
        try
        {
            File.Copy(path, gen, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new JournalWriteResult { PrimaryPersisted = true, GenerationCopied = false, Error = ex.Message };
        }

        return new JournalWriteResult { PrimaryPersisted = true, GenerationCopied = true };
    }

    internal static string ReadAuthoritative(string path, out string source)
    {
        var docs = new List<Candidate>();
        TryAdd(docs, path, path);
        TryAdd(docs, path + BackupSuffix, path + BackupSuffix);
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) && !SetupManagerCore.IsReparsePointPublic(dir))
        {
            foreach (string gen in Directory.EnumerateFiles(dir, GenerationPrefix + "*.json"))
                TryAdd(docs, gen, gen);
        }

        if (docs.Count == 0)
            throw new IOException("Journal transazione assente, corrotto o illeggibile. Nessuna compensazione distruttiva.");

        var committed = docs.Where(IsCommitted).ToList();
        if (committed.Count > 0)
        {
            int max = committed.Max(item => item.Generation);
            var top = committed.Where(item => item.Generation == max).ToList();
            if (top.Select(item => item.Phase.ToLowerInvariant()).Distinct(StringComparer.Ordinal).Count() > 1)
                throw new IOException("Punto di commit non determinabile: generazioni committate divergenti.");
            source = top[0].Source;
            return top[0].Json;
        }

        int newest = docs.Max(item => item.Generation);
        var latest = docs.Where(item => item.Generation == newest).ToList();
        if (latest.Select(item => item.Phase.ToLowerInvariant()).Distinct(StringComparer.Ordinal).Count() > 1)
            throw new IOException("Punto di commit non determinabile: generazioni divergenti.");
        source = latest[0].Source;
        return latest[0].Json;
    }

    static bool IsCommitted(Candidate item) =>
        item.Decision.Equals("accepted", StringComparison.OrdinalIgnoreCase)
        || item.Phase.Equals(InstallerTxnContract.PhaseCommitted, StringComparison.OrdinalIgnoreCase)
        || item.Phase.Equals(InstallerTxnContract.PhaseCleanupPending, StringComparison.OrdinalIgnoreCase)
        || item.Phase.Equals(InstallerTxnContract.PhaseFinalized, StringComparison.OrdinalIgnoreCase);

    static void TryAdd(List<Candidate> docs, string file, string label)
    {
        if (!File.Exists(file) || SetupManagerCore.IsReparsePointPublic(file)) return;
        string text;
        try { text = File.ReadAllText(file); }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(text);
            JsonElement root = doc.RootElement;
            int generation = root.TryGetProperty("JournalGeneration", out JsonElement generationElement) && generationElement.TryGetInt32(out int parsed)
                ? parsed
                : 0;
            string phase = root.TryGetProperty("Phase", out JsonElement phaseElement) ? phaseElement.GetString() ?? "" : "";
            string decision = root.TryGetProperty("CommitDecision", out JsonElement decisionElement) ? decisionElement.GetString() ?? "" : "";
            docs.Add(new Candidate(label, text, generation, phase, decision));
        }
        catch (JsonException)
        {
        }
    }

    sealed record Candidate(string Source, string Json, int Generation, string Phase, string Decision);
}
