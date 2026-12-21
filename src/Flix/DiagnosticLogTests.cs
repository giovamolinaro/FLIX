using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Flix;

internal static class DiagnosticLogTests
{
    internal static int Run()
    {
        if (Environment.GetEnvironmentVariable("FLIX_DIAG_WORKER") == "1") return Worker();
        string root = Evidence.DirectoryPath ?? "";
        if (root.IndexOf("Flip-Lab", StringComparison.OrdinalIgnoreCase) < 0)
        {
            Console.Error.WriteLine("Test diagnostici rifiutati fuori dal laboratorio.");
            return 2;
        }
        Directory.CreateDirectory(root);
        string sentinel = Path.Combine(root, "sentinel.bin");
        File.WriteAllBytes(sentinel, Encoding.ASCII.GetBytes("SENTINEL-DIAG-INT01A"));
        string sentinelHash = Hash(sentinel);
        var results = new List<string>();
        var dirs = new List<string>();
        try
        {
            results.Add(RunCase("D01", () => CreateNormal(root, dirs)));
            results.Add(RunCase("D02", () => ValidJson(root, dirs)));
            results.Add(RunCase("D03", () => Rotate(root, dirs)));
            results.Add(RunCase("D04", () => DirectoryJunction(root, dirs)));
            results.Add(RunCase("D05", () => AncestorJunction(root, dirs)));
            results.Add(RunCase("D06", () => LogReparse(root, dirs)));
            results.Add(RunCase("D07", () => PreviousReparse(root, dirs)));
            results.Add(RunCase("D08", () => LogHardLink(root, dirs)));
            results.Add(RunCase("D09", () => PreviousHardLink(root, dirs)));
            results.Add(RunCase("D10", () => RejectRemoteDeviceAds(root)));
            results.Add(RunCase("D11", () => LockedFile(root, dirs)));
            results.Add(RunCase("D12", () => ConcurrentReplace(root, dirs)));
            results.Add(RunCase("D13", () => CrossProcess(root, dirs)));
            results.Add(RunCase("D15", () => HandlesReleased(root, dirs)));
        }
        finally
        {
            foreach (string dir in dirs) DeleteOwned(dir);
        }
        string status = Hash(sentinel) == sentinelHash ? "PASS" : "FAIL";
        results.Add("D14 " + status);
        string binary = File.Exists(Environment.ProcessPath) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Environment.ProcessPath))) : "sconosciuto";
        var report = new StringBuilder();
        report.Append("binary=").Append(binary).AppendLine();
        foreach (string line in results) report.AppendLine(line);
        File.WriteAllText(Path.Combine(root, "diagnostic-results.txt"), report.ToString(), new UTF8Encoding(false));
        foreach (string line in results) Console.WriteLine(line);
        Console.WriteLine("binary=" + binary);
        return results.Any(line => line.Contains(" FAIL")) ? 1 : 0;
    }

    static int Worker()
    {
        if ((Evidence.DirectoryPath ?? "").IndexOf("Flip-Lab", StringComparison.OrdinalIgnoreCase) < 0) return 2;
        for (int i = 0; i < 30; i++) Evidence.Log("d13.worker", new { i });
        return 0;
    }

    static string RunCase(string id, Func<string> body)
    {
        try { return id + " " + body(); }
        catch (Exception ex) { return id + " FAIL " + ex.GetType().Name; }
    }

    static string CreateNormal(string root, List<string> dirs)
    {
        string dir = Track(root, "d01", dirs);
        Evidence.DirectoryPath = dir;
        Evidence.Log("d01.create");
        string log = Path.Combine(dir, "events.jsonl");
        return File.Exists(log) && new FileInfo(log).Length > 0 ? "PASS" : "FAIL";
    }

    static string ValidJson(string root, List<string> dirs)
    {
        string dir = Track(root, "d02", dirs);
        Evidence.DirectoryPath = dir;
        var trace = ConversionDiagnostics.BeginRequest();
        try { ConversionDiagnostics.Log("d02.event", new { marker = "synthetic" }); }
        finally { ConversionDiagnostics.Clear(trace); }
        string log = Path.Combine(dir, "events.jsonl");
        if (!File.Exists(log)) return "FAIL";
        foreach (string line in File.ReadAllLines(log))
        {
            if (line.Length == 0) continue;
            using var doc = JsonDocument.Parse(line);
            var rootNode = doc.RootElement;
            if (!rootNode.TryGetProperty("utc", out _) || !rootNode.TryGetProperty("name", out var name)) return "FAIL";
            if (name.GetString() != "d02.event") continue;
            var detail = rootNode.GetProperty("detail");
            bool ok = detail.TryGetProperty("requestId", out _)
                && detail.TryGetProperty("jobId", out _)
                && detail.TryGetProperty("processId", out _)
                && detail.GetProperty("marker").GetString() == "synthetic";
            return ok ? "PASS" : "FAIL";
        }
        return "FAIL";
    }

    static string Rotate(string root, List<string> dirs)
    {
        string dir = Track(root, "d03", dirs);
        Directory.CreateDirectory(dir);
        string log = Path.Combine(dir, "events.jsonl");
        File.WriteAllBytes(log, new byte[DiagnosticLog.RotationBytes]);
        Evidence.DirectoryPath = dir;
        Evidence.Log("d03.rotate");
        string previous = log + ".previous";
        bool pass = File.Exists(previous)
            && new FileInfo(previous).Length == DiagnosticLog.RotationBytes
            && File.Exists(log)
            && new FileInfo(log).Length is > 0 and < 1024;
        return pass ? "PASS" : "FAIL";
    }

    static string DirectoryJunction(string root, List<string> dirs)
    {
        string target = Track(root, "d04-target", dirs);
        string link = Path.Combine(root, "d04-link");
        dirs.Add(link);
        string sentinel = Path.Combine(target, "sentinel.txt");
        File.WriteAllText(sentinel, "keep-d04");
        string hash = Hash(sentinel);
        if (!Cmd("mklink /J \"" + link + "\" \"" + target + "\"")) return "BLOCKED junction";
        Evidence.DirectoryPath = link;
        Evidence.Log("d04.junction");
        bool pass = Hash(sentinel) == hash && !File.Exists(Path.Combine(target, "events.jsonl"));
        return pass ? "PASS" : "FAIL";
    }

    static string AncestorJunction(string root, List<string> dirs)
    {
        string target = Track(root, "d05-target", dirs);
        string link = Path.Combine(root, "d05-link");
        dirs.Add(link);
        string sentinel = Path.Combine(target, "sentinel.txt");
        File.WriteAllText(sentinel, "keep-d05");
        string hash = Hash(sentinel);
        if (!Cmd("mklink /J \"" + link + "\" \"" + target + "\"")) return "BLOCKED junction";
        Evidence.DirectoryPath = Path.Combine(link, "logs");
        Evidence.Log("d05.ancestor");
        bool pass = Hash(sentinel) == hash
            && !Directory.Exists(Path.Combine(target, "logs"))
            && !File.Exists(Path.Combine(target, "events.jsonl"));
        return pass ? "PASS" : "FAIL";
    }

    static string LogReparse(string root, List<string> dirs)
    {
        string dir = Track(root, "d06", dirs);
        string outside = Path.Combine(dir, "outside.txt");
        File.WriteAllText(outside, "keep-d06");
        string hash = Hash(outside);
        string log = Path.Combine(dir, "events.jsonl");
        if (!Cmd("mklink \"" + log + "\" \"" + outside + "\"")) return "BLOCKED symlink";
        Evidence.DirectoryPath = dir;
        Evidence.Log("d06.reparse");
        return Hash(outside) == hash ? "PASS" : "FAIL";
    }

    static string PreviousReparse(string root, List<string> dirs)
    {
        string dir = Track(root, "d07", dirs);
        string outside = Path.Combine(dir, "outside.txt");
        File.WriteAllText(outside, "keep-d07");
        string hash = Hash(outside);
        string log = Path.Combine(dir, "events.jsonl");
        File.WriteAllBytes(log, new byte[DiagnosticLog.RotationBytes]);
        string previous = log + ".previous";
        if (!Cmd("mklink \"" + previous + "\" \"" + outside + "\"")) return "BLOCKED symlink";
        Evidence.DirectoryPath = dir;
        Evidence.Log("d07.previous");
        bool pass = Hash(outside) == hash && new FileInfo(log).Length == DiagnosticLog.RotationBytes;
        return pass ? "PASS" : "FAIL";
    }

    static string LogHardLink(string root, List<string> dirs)
    {
        string dir = Track(root, "d08", dirs);
        string sentinel = Path.Combine(dir, "sentinel.txt");
        File.WriteAllText(sentinel, "keep-d08");
        string hash = Hash(sentinel);
        string log = Path.Combine(dir, "events.jsonl");
        if (!Cmd("mklink /H \"" + log + "\" \"" + sentinel + "\"")) return "BLOCKED hardlink";
        Evidence.DirectoryPath = dir;
        Evidence.Log("d08.hardlink");
        return Hash(sentinel) == hash ? "PASS" : "FAIL";
    }

    static string PreviousHardLink(string root, List<string> dirs)
    {
        string dir = Track(root, "d09", dirs);
        string sentinel = Path.Combine(dir, "sentinel.txt");
        File.WriteAllText(sentinel, "keep-d09");
        string hash = Hash(sentinel);
        string log = Path.Combine(dir, "events.jsonl");
        File.WriteAllBytes(log, new byte[DiagnosticLog.RotationBytes]);
        if (!Cmd("mklink /H \"" + log + ".previous\" \"" + sentinel + "\"")) return "BLOCKED hardlink";
        Evidence.DirectoryPath = dir;
        Evidence.Log("d09.previous");
        bool pass = Hash(sentinel) == hash && new FileInfo(log).Length == DiagnosticLog.RotationBytes;
        return pass ? "PASS" : "FAIL";
    }

    static string RejectRemoteDeviceAds(string root)
    {
        string saved = Evidence.DirectoryPath;
        string[] samples =
        [
            @"\\127.0.0.1\no-such-share\logs",
            @"\\.\C:\Flip-Lab-not-used",
            "CON",
            root + @"\ads:stream"
        ];
        try
        {
            foreach (string sample in samples)
            {
                Evidence.DirectoryPath = sample;
                var watch = Stopwatch.StartNew();
                Evidence.Log("d10.reject");
                watch.Stop();
                if (watch.ElapsedMilliseconds > 1500) return "FAIL lento";
            }
            return File.Exists(Path.Combine(root, "ads")) ? "FAIL" : "PASS";
        }
        finally { Evidence.DirectoryPath = saved; }
    }

    static string LockedFile(string root, List<string> dirs)
    {
        string dir = Track(root, "d11", dirs);
        string log = Path.Combine(dir, "events.jsonl");
        File.WriteAllText(log, "locked-sentinel");
        string hash = Hash(log);
        using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.None);
        Evidence.DirectoryPath = dir;
        Evidence.Log("d11.locked");
        stream.Dispose();
        return Hash(log) == hash ? "PASS" : "FAIL";
    }

    static string ConcurrentReplace(string root, List<string> dirs)
    {
        string dir = Track(root, "d12", dirs);
        string sentinel = Path.Combine(dir, "sentinel.txt");
        File.WriteAllText(sentinel, "keep-d12");
        string hash = Hash(sentinel);
        string log = Path.Combine(dir, "events.jsonl");
        File.WriteAllText(log, "original");
        using var gate = new ManualResetEventSlim(false);
        var replacer = new Thread(() =>
        {
            gate.Wait();
            for (int i = 0; i < 80; i++)
            {
                try
                {
                    if (File.Exists(log)) File.Delete(log);
                    Cmd("mklink /H \"" + log + "\" \"" + sentinel + "\"");
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        });
        replacer.IsBackground = true;
        replacer.Start();
        gate.Set();
        Evidence.DirectoryPath = dir;
        for (int i = 0; i < 80; i++) Evidence.Log("d12.race", new { i });
        replacer.Join(TimeSpan.FromSeconds(20));
        return Hash(sentinel) == hash ? "PASS" : "FAIL";
    }

    static string CrossProcess(string root, List<string> dirs)
    {
        string dir = Track(root, "d13", dirs);
        string sentinel = Path.Combine(dir, "sentinel.txt");
        File.WriteAllText(sentinel, "keep-d13");
        string hash = Hash(sentinel);
        string host = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Flix.exe");
        var start = new ProcessStartInfo(host)
        {
            Arguments = "--evidence \"" + dir + "\" --test-diagnostics",
            WorkingDirectory = Path.GetDirectoryName(host) ?? root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            string? key = entry.Key?.ToString();
            if (!string.IsNullOrEmpty(key)) start.Environment[key] = entry.Value?.ToString();
        }
        start.Environment["FLIX_DIAG_WORKER"] = "1";
        using var child = Process.Start(start);
        if (child == null) return "FAIL avvio";
        Evidence.DirectoryPath = dir;
        for (int i = 0; i < 30; i++) Evidence.Log("d13.parent", new { i });
        if (!child.WaitForExit(30000)) return "FAIL timeout";
        string log = Path.Combine(dir, "events.jsonl");
        if (Hash(sentinel) != hash || child.ExitCode != 0 || !File.Exists(log)) return "FAIL";
        int lines = 0;
        foreach (string line in File.ReadAllLines(log))
        {
            if (line.Length == 0) continue;
            JsonDocument.Parse(line).Dispose();
            lines++;
        }
        return lines > 0 ? "PASS" : "FAIL";
    }

    static string HandlesReleased(string root, List<string> dirs)
    {
        string dir = Track(root, "d15", dirs);
        Evidence.DirectoryPath = dir;
        Evidence.Log("d15.handle");
        string log = Path.Combine(dir, "events.jsonl");
        using var stream = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        return stream.Length > 0 ? "PASS" : "FAIL";
    }

    static string Track(string root, string name, List<string> dirs)
    {
        string dir = Path.Combine(root, name);
        Directory.CreateDirectory(dir);
        dirs.Add(dir);
        return dir;
    }

    static bool Cmd(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        if (process == null) return false;
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    static void DeleteOwned(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return;
        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            if ((attributes & FileAttributes.Directory) != 0) Cmd("rmdir \"" + path + "\"");
            else File.Delete(path);
            return;
        }
        if ((attributes & FileAttributes.Directory) == 0)
        {
            File.Delete(path);
            return;
        }
        foreach (string file in Directory.EnumerateFiles(path)) DeleteOwned(file);
        foreach (string directory in Directory.EnumerateDirectories(path)) DeleteOwned(directory);
        Directory.Delete(path, false);
    }
}
