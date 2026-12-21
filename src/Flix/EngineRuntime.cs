using System.IO;

namespace Flix;

/// <summary>Rilevamento motori aggiornabile nello stesso processo (M7-B).</summary>
internal static class EngineRuntime
{
    static readonly object Sync = new();
    static EngineProbeScope? _scope;
    static EngineProbe _probe = Probe();

    internal static string? Pandoc => Current.Pandoc;
    internal static string? Office => Current.Office;
    internal static string? Ffmpeg => Current.Ffmpeg;
    internal static bool HasPandoc => Pandoc != null;
    internal static bool HasOffice => Office != null;
    internal static bool HasFfmpeg => Ffmpeg != null;

    internal static ContextMenuCatalog.EngineSnapshot DetectedSnapshot =>
        new(HasPandoc, HasOffice, HasFfmpeg);

    internal static FlixInstallRoots ActiveRoots => _scope?.Roots ?? FlixInstallLayout.DetectOrDefault();

    static EngineProbe Current
    {
        get { lock (Sync) return _probe; }
    }

    internal static void Refresh()
    {
        lock (Sync) _probe = Probe();
    }

    internal static IDisposable PushScope(FlixInstallRoots roots, bool isolatedFromSystem = false)
    {
        lock (Sync)
        {
            var previous = _scope;
            _scope = new EngineProbeScope(roots, isolatedFromSystem, previous);
            _probe = Probe();
            return new ScopePop(previous);
        }
    }

    internal static void RegisterOwnedTool(string relativePathFromPayload, FlixInstallRoots roots)
    {
        string full = Path.Combine(
            FlixInstallLayout.AcquiredEnginesRoot(roots),
            relativePathFromPayload.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full)) return;
        if (!FlixOwnership.IsPathVerifiedOwned(
            relativePathFromPayload.EndsWith("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ? "ffmpeg" : "pandoc",
            full,
            roots))
            return;
        lock (Sync)
        {
            var current = _probe;
            if (relativePathFromPayload.EndsWith("pandoc.exe", StringComparison.OrdinalIgnoreCase))
                _probe = current with { Pandoc = full };
            else if (relativePathFromPayload.EndsWith("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                _probe = current with { Ffmpeg = full };
        }
    }

    static EngineProbe Probe()
    {
        EngineProbeScope? scope = _scope;
        FlixInstallRoots roots = scope?.Roots ?? FlixInstallLayout.DetectOrDefault();
        bool isolated = scope?.IsolatedFromSystem == true;
#if FLIX_LAB
        isolated = isolated || string.Equals(Environment.GetEnvironmentVariable("FLIX_ENGINE_ISOLATION"), "1", StringComparison.Ordinal);
#endif
        string? pandoc = FindPandoc(roots, isolated);
        string? office = isolated ? null : FindOffice();
        string? ffmpeg = FindFfmpeg(roots, isolated);
        return new EngineProbe(pandoc, office, ffmpeg);
    }

    static string? FindPandoc(FlixInstallRoots roots, bool isolated)
    {
        foreach (string candidate in OwnedCandidates(roots, "pandoc.exe", isolated))
            if (AcceptCandidate("pandoc", candidate, roots)) return candidate;

        if (isolated) return null;

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (!File.Exists(Path.Combine(dir.FullName, "Flix.csproj"))) continue;
            string? root = dir.Parent?.Parent?.FullName;
            if (root == null) return null;
            string candidate = Path.Combine(root, "tools", "pandoc", "pandoc-3.12.1", "pandoc.exe");
            return File.Exists(candidate) ? candidate : null;
        }
        return null;
    }

    static string? FindOffice() =>
        new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        }
        .Select(p => Path.Combine(p, "LibreOffice", "program", "soffice.com"))
        .FirstOrDefault(File.Exists);

    static string? FindFfmpeg(FlixInstallRoots roots, bool isolated)
    {
        foreach (string candidate in OwnedCandidates(roots, "ffmpeg.exe", isolated))
            if (AcceptCandidate("ffmpeg", candidate, roots)) return candidate;

        if (isolated) return null;

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            foreach (string entry in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    string candidate = Path.Combine(entry, "ffmpeg.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException) { }
            }
        }

        try
        {
            foreach (string candidate in new[]
            {
                Path.Combine(localAppData, "Flix", "tools", "ffmpeg.exe"),
                Path.Combine(localAppData, "Programs", "Flix", "tools", "ffmpeg.exe"),
                Path.Combine(localAppData, LegacyIdentity.ProgramsFolderName, "tools", "ffmpeg.exe"),
                Path.Combine(localAppData, "Programs", LegacyIdentity.ProgramsFolderName, "tools", "ffmpeg.exe"),
                Path.Combine(localAppData, "Microsoft", "WinGet", "Links", "ffmpeg.exe")
            })
            {
                if (File.Exists(candidate)) return candidate;
            }

            string wingetPkgs = Path.Combine(localAppData, "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(wingetPkgs))
            {
                foreach (string pkgDir in Directory.EnumerateDirectories(wingetPkgs, "*FFmpeg*", SearchOption.TopDirectoryOnly))
                {
                    string? found = Directory.EnumerateFiles(pkgDir, "ffmpeg.exe", SearchOption.AllDirectories).FirstOrDefault();
                    if (found != null) return found;
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        foreach (string root in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            string candidate = Path.Combine(root, "ffmpeg", "bin", "ffmpeg.exe");
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

    static bool AcceptCandidate(string engineId, string candidate, FlixInstallRoots roots)
    {
        if (!File.Exists(candidate)) return false;
        if (FlixOwnership.IsUnderAcquiredEngines(candidate, roots))
            return FlixOwnership.IsPathVerifiedOwned(engineId, candidate, roots);
        return true;
    }

    static IEnumerable<string> OwnedCandidates(FlixInstallRoots roots, string fileName, bool isolated)
    {
        yield return Path.Combine(FlixInstallLayout.AcquiredEnginesRoot(roots), "tools", fileName);
        yield return Path.Combine(roots.PayloadRoot, "tools", fileName);
        if (isolated) yield break;
        yield return Path.Combine(AppContext.BaseDirectory, "tools", fileName);
        string installed = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Flix", "tools", fileName);
        if (!string.Equals(Path.GetFullPath(installed), Path.GetFullPath(Path.Combine(roots.PayloadRoot, "tools", fileName)), StringComparison.OrdinalIgnoreCase))
            yield return installed;
    }

    sealed class EngineProbeScope(FlixInstallRoots Roots, bool IsolatedFromSystem, EngineProbeScope? Previous)
    {
        internal FlixInstallRoots Roots { get; } = Roots;
        internal bool IsolatedFromSystem { get; } = IsolatedFromSystem;
        internal EngineProbeScope? Previous { get; } = Previous;
    }

    sealed class ScopePop(EngineProbeScope? previous) : IDisposable
    {
        int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            lock (Sync)
            {
                _scope = previous;
                _probe = Probe();
            }
        }
    }

    readonly record struct EngineProbe(string? Pandoc, string? Office, string? Ffmpeg);
}
