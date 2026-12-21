using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows;

namespace Flix;

/// <summary>Posizionamento finestre progresso concorrenti senza host residente (FV-010).</summary>
internal static class MenuWindowPlacement
{
    internal const int OffsetStep = 28;
    internal const int MaxCascadeSlots = 16;
    internal const int MaxActive = 64;
    internal const int MaxJsonReadBytes = 64;
    internal const int MutexWaitMilliseconds = 250;

    const string StateFileName = "menu-window-placement.json";
    const string TempPrefix = "menu-window-placement.";
    const string TempSuffix = ".tmp";
    const string BackupSuffix = ".bak";

    static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    internal static MenuWindowLease Acquire(FlixInstallRoots? roots = null)
    {
        FlixInstallRoots layout = roots ?? FlixInstallLayout.DetectOrDefault();
        string path = ResolveStatePath(layout);
        if (!TryPrepareUserData(layout, path, out string unsafeReason))
        {
            LogUnsafe(path, unsafeReason);
            return MenuWindowLease.Cosmetic(path, 0);
        }

        if (!TryRunUnderMutex(path, out Mutex? mutex, out bool abandoned))
            return MenuWindowLease.Cosmetic(path, 0);

        try
        {
            if (abandoned)
                Evidence.Log("menu.placement.lock.abandoned", new { pathKind = "menu-window-placement" });

            PlacementReadResult read = ReadPlacement(path);
            if (read.Kind is PlacementReadKind.Unsafe or PlacementReadKind.Unreadable
                or PlacementReadKind.AccessDenied or PlacementReadKind.Indeterminate
                or PlacementReadKind.SharingViolation or PlacementReadKind.DirectoryAbsent)
            {
                Evidence.Log("menu.placement.read.failed", new { kind = read.Kind.ToString() });
                return MenuWindowLease.Cosmetic(path, 0);
            }

            int baseline = read.Kind switch
            {
                PlacementReadKind.Absent => 0,
                PlacementReadKind.Valid => read.Active,
                PlacementReadKind.Invalid => RecoverBaseline(),
                _ => 0
            };

            if (read.Kind == PlacementReadKind.Invalid)
                Evidence.Log("menu.placement.json.invalid", new { recovered = true });

            if (baseline >= MaxActive)
                return MenuWindowLease.Cosmetic(path, 0);

            int next = baseline + 1;
            int slot = baseline % MaxCascadeSlots;
            byte[]? snapshot = read.Kind == PlacementReadKind.Valid ? read.ValidSnapshot : null;
            PublishResult published = PublishActive(path, next, snapshot);
            if (published == PublishResult.Success)
            {
                if (read.Kind == PlacementReadKind.Invalid)
                    Evidence.Log("menu.placement.recovered", new { active = next });
                return MenuWindowLease.Persisted(path, slot);
            }
            return MenuWindowLease.Cosmetic(path, 0);
        }
        finally
        {
            ReleaseMutex(mutex);
        }
    }

    internal static void Apply(Window window, int slot)
    {
        double width = MenuProgressWindow.CardWidth + 80;
        double height = MenuProgressWindow.CardHeight + 80;
        Rect area = SystemParameters.WorkArea;
        double left = area.Left + Math.Max(0, (area.Width - width) / 2) + slot * OffsetStep;
        double top = area.Top + Math.Max(0, (area.Height - height) / 2) + slot * OffsetStep;
        left = Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - width));
        top = Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - height));
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = left;
        window.Top = top;
    }

    internal static bool WithinWorkArea(double left, double top, double width, double height)
    {
        Rect area = SystemParameters.WorkArea;
        return left >= area.Left - 1
            && top >= area.Top - 1
            && left + width <= area.Right + 1
            && top + height <= area.Bottom + 1;
    }

#if FLIX_LAB
    internal enum PlacementFileStatus
    {
        Absent,
        DirectoryAbsent,
        Valid,
        Invalid,
        Unreadable,
        AccessDenied,
        SharingViolation,
        Unsafe,
        Indeterminate
    }

    internal static string CoordinationNameForPath(string jsonPath) => BuildCoordinationName(jsonPath);

    internal static PlacementFileStatus GetFileStatus(string path) => ReadPlacement(path).Kind switch
    {
        PlacementReadKind.Absent => PlacementFileStatus.Absent,
        PlacementReadKind.DirectoryAbsent => PlacementFileStatus.DirectoryAbsent,
        PlacementReadKind.Valid => PlacementFileStatus.Valid,
        PlacementReadKind.Invalid => PlacementFileStatus.Invalid,
        PlacementReadKind.Unreadable => PlacementFileStatus.Unreadable,
        PlacementReadKind.AccessDenied => PlacementFileStatus.AccessDenied,
        PlacementReadKind.SharingViolation => PlacementFileStatus.SharingViolation,
        PlacementReadKind.Unsafe => PlacementFileStatus.Unsafe,
        _ => PlacementFileStatus.Indeterminate
    };

    internal static bool TryGetValidActive(string path, out int active)
    {
        PlacementReadResult read = ReadPlacement(path);
        if (read.Kind != PlacementReadKind.Valid)
        {
            active = 0;
            return false;
        }
        active = read.Active;
        return true;
    }

    internal static byte[] SerializeCanonicalForTests(int active) => SerializeCanonical(active);

    internal static PublishResult PublishActiveForTests(string path, int active, byte[]? previousSnapshot) =>
        PublishActive(path, active, previousSnapshot);
#endif

    static string ResolveStatePath(FlixInstallRoots layout) =>
        Path.Combine(layout.UserDataRoot, StateFileName);

    static bool TryPrepareUserData(FlixInstallRoots layout, string path, out string reason)
    {
        reason = "";
        if (!TryNormalizeAbsolute(layout.UserDataRoot, out string userRoot))
        {
            reason = "user-data-root";
            return false;
        }
        string? parent = Path.GetDirectoryName(userRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string boundary = string.IsNullOrEmpty(parent) ? userRoot : parent;
        if (!ReparseFreeAncestors(boundary, userRoot))
        {
            reason = "reparse-user-root";
            return false;
        }
        PathProbe existing = ProbePath(userRoot);
        if (existing.Kind is PathProbeKind.AccessDenied or PathProbeKind.SharingViolation
            or PathProbeKind.IoError or PathProbeKind.Indeterminate or PathProbeKind.Unsafe
            || existing.IsReparse)
        {
            reason = "user-root-unobservable";
            return false;
        }
        if (existing.Kind == PathProbeKind.FilePresent)
        {
            reason = "user-root-file";
            return false;
        }
        try
        {
            Directory.CreateDirectory(userRoot);
        }
        catch (IOException)
        {
            reason = "create-user-root";
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            reason = "create-user-root-denied";
            return false;
        }
        if (!ReparseFreeAncestors(boundary, userRoot) || !IsStatePathSafe(path, userRoot))
        {
            reason = "state-path";
            return false;
        }
        return true;
    }

    static void LogUnsafe(string path, string reason)
    {
        _ = path;
        Evidence.Log("menu.placement.read.failed", new { kind = "unsafe", reason });
    }

    static int RecoverBaseline() => 0;

    static bool TryRunUnderMutex(string jsonPath, out Mutex? mutex, out bool abandoned)
    {
        mutex = null;
        abandoned = false;
        string name = BuildCoordinationName(jsonPath);
        try
        {
            var options = new NamedWaitHandleOptions
            {
                CurrentUserOnly = true,
                CurrentSessionOnly = true
            };
            mutex = new Mutex(initiallyOwned: false, name, options, out bool _);
        }
        catch (IOException)
        {
            Evidence.Log("menu.placement.coord.timeout", new { phase = "create" });
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            Evidence.Log("menu.placement.coord.timeout", new { phase = "create-denied" });
            return false;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            Evidence.Log("menu.placement.coord.timeout", new { phase = "open" });
            return false;
        }
        catch (ArgumentException)
        {
            Evidence.Log("menu.placement.coord.timeout", new { phase = "name" });
            return false;
        }

        try
        {
            if (!mutex.WaitOne(MutexWaitMilliseconds))
            {
                Evidence.Log("menu.placement.coord.timeout", new { phase = "wait" });
                mutex.Dispose();
                mutex = null;
                return false;
            }
        }
        catch (AbandonedMutexException)
        {
            abandoned = true;
        }
        return true;
    }

    static void ReleaseMutex(Mutex? mutex)
    {
        if (mutex == null) return;
        try
        {
            mutex.ReleaseMutex();
        }
        catch (ApplicationException) { }
        finally
        {
            mutex.Dispose();
        }
    }

    static string BuildCoordinationName(string jsonPath)
    {
        string normalized = NormalizeResourcePath(jsonPath);
        byte[] hash = SHA256.HashData(Utf8NoBom.GetBytes(normalized));
        return "Flix.MenuWindowPlacement." + Convert.ToHexString(hash);
    }

    static string NormalizeResourcePath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();

    static PlacementReadResult ReadPlacement(string path)
    {
#if FLIX_LAB
        if (MenuWindowPlacementLabHooks.SuppressDestinationRead)
            return PlacementReadResult.Indeterminate();
        if (MenuWindowPlacementLabHooks.SimulateAccessDenied)
            return PlacementReadResult.AccessDenied();
#endif
        string? dir = Path.GetDirectoryName(path);
        if (dir == null || !IsStatePathSafe(path, dir))
            return PlacementReadResult.Unsafe();

        PathProbe probe = ProbePath(path);
        if (probe.IsReparse || probe.Kind == PathProbeKind.Unsafe)
            return PlacementReadResult.Unsafe();
        if (probe.Kind == PathProbeKind.FileAbsent)
            return PlacementReadResult.Absent();
        if (probe.Kind == PathProbeKind.DirectoryAbsent)
            return PlacementReadResult.DirectoryAbsent();
        if (probe.Kind == PathProbeKind.AccessDenied)
            return PlacementReadResult.AccessDenied();
        if (probe.Kind == PathProbeKind.SharingViolation)
            return PlacementReadResult.SharingViolation();
        if (probe.Kind is PathProbeKind.IoError or PathProbeKind.Indeterminate)
            return PlacementReadResult.Indeterminate();
        if (probe.Kind == PathProbeKind.DirectoryPresent)
            return PlacementReadResult.Invalid();
        if (!ReparseFreeAncestors(dir, path))
            return PlacementReadResult.Unsafe();

        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = stream.Length;
            if (length == 0)
                return PlacementReadResult.Invalid();

            int toRead = (int)Math.Min(length, MaxJsonReadBytes);
            byte[] buffer = new byte[toRead];
            int read = stream.Read(buffer, 0, toRead);
            if (read != toRead)
                return PlacementReadResult.Indeterminate();

            if (length > MaxJsonReadBytes)
                return PlacementReadResult.Invalid(buffer);

            if (buffer.AsSpan().IndexOf((byte)0) >= 0)
                return PlacementReadResult.Invalid(buffer);

            if (!TryParseActive(buffer, out int active))
                return PlacementReadResult.Invalid(buffer);

            if (active < 0 || active > MaxActive)
                return PlacementReadResult.Invalid(buffer);

            if (!MatchesCanonical(buffer, active))
                return PlacementReadResult.Invalid(buffer);

            return PlacementReadResult.Valid(active, buffer);
        }
        catch (FileNotFoundException)
        {
            return PlacementReadResult.Absent();
        }
        catch (DirectoryNotFoundException)
        {
            return PlacementReadResult.DirectoryAbsent();
        }
        catch (UnauthorizedAccessException)
        {
            return PlacementReadResult.AccessDenied();
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            return PlacementReadResult.SharingViolation();
        }
        catch (IOException)
        {
            return PlacementReadResult.Unreadable();
        }
    }

    static bool TryParseActive(ReadOnlySpan<byte> json, out int active)
    {
        active = 0;
        try
        {
            string text = Utf8NoBom.GetString(json);
            PlacementState? state = JsonSerializer.Deserialize<PlacementState>(text);
            if (state == null) return false;
            active = state.Active;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    static bool MatchesCanonical(ReadOnlySpan<byte> bytes, int active)
    {
        byte[] canonical = SerializeCanonical(active);
        return bytes.SequenceEqual(canonical);
    }

    static byte[] SerializeCanonical(int active)
    {
        string json = JsonSerializer.Serialize(new PlacementState { Active = active }, JsonOptions);
        return Utf8NoBom.GetBytes(json);
    }

    static PublishResult PublishActive(string path, int active, byte[]? previousSnapshot)
    {
#if FLIX_LAB
        Interlocked.Increment(ref MenuWindowPlacementLabHooks.PublishAttempts);
        MenuWindowPlacementLabHooks.PublishEntered?.Set();
#endif
        if (active < 0 || active > MaxActive)
            return PublishResult.Failed;

        string? dir = Path.GetDirectoryName(path);
        if (dir == null || !IsStatePathSafe(path, dir))
            return PublishResult.Failed;

        byte[] desired = SerializeCanonical(active);
        string tempPath = Path.Combine(dir, TempPrefix + Guid.NewGuid().ToString("N") + TempSuffix);
        string? backupPath = null;

        try
        {
            if (!ReparseFreeAncestors(dir, path))
                return PublishResult.Failed;

            WriteVerifiedTemp(tempPath, desired);
#if FLIX_LAB
            MenuWindowPlacementLabHooks.InvokeBeforePublishVerify();
            if (MenuWindowPlacementLabHooks.SkipPublishVerify)
                return PublishResult.Indeterminate;
            if (MenuWindowPlacementLabHooks.SimulateAccessDenied)
                return PublishResult.Indeterminate;
#endif
            if (!VerifyFileBytes(tempPath, desired, active))
                return PublishResult.Indeterminate;

            PathProbe dest = ProbePath(path);
            if (dest.IsReparse || dest.Kind == PathProbeKind.Unsafe)
                return PublishResult.Failed;
            if (dest.Kind is PathProbeKind.AccessDenied or PathProbeKind.SharingViolation
                or PathProbeKind.IoError or PathProbeKind.Indeterminate)
                return PublishResult.Indeterminate;
            if (dest.Kind == PathProbeKind.DirectoryPresent || dest.Kind == PathProbeKind.DirectoryAbsent)
                return PublishResult.Failed;

            if (dest.Kind == PathProbeKind.FileAbsent)
            {
                try
                {
                    File.Move(tempPath, path);
                    tempPath = "";
                }
                catch (IOException ex)
                {
                    Evidence.Log("menu.placement.publish.failed", new { phase = "move-create", code = ex.HResult });
                    return ResolvePublication(path, null, tempPath, previousSnapshot, desired, active, allowRestore: false);
                }
                catch (UnauthorizedAccessException)
                {
                    return ResolvePublication(path, null, tempPath, previousSnapshot, desired, active, allowRestore: false);
                }
            }
            else
            {
                backupPath = Path.Combine(dir, TempPrefix + Guid.NewGuid().ToString("N") + BackupSuffix);
                try
                {
                    ReplaceKeepingMetadata(tempPath, path, backupPath);
                    tempPath = "";
#if FLIX_LAB
                    MenuWindowPlacementLabHooks.LastBackupPath = backupPath;
#endif
                }
                catch (IOException ex)
                {
                    Evidence.Log("menu.placement.publish.failed", new { phase = "replace", code = ex.HResult });
                    return ResolvePublication(path, backupPath, tempPath, previousSnapshot, desired, active, allowRestore: true);
                }
                catch (UnauthorizedAccessException)
                {
                    Evidence.Log("menu.placement.publish.failed", new { phase = "replace-denied" });
                    return ResolvePublication(path, backupPath, tempPath, previousSnapshot, desired, active, allowRestore: true);
                }
#if FLIX_LAB
                MenuWindowPlacementLabHooks.InvokeAfterReplaceBeforeDestRead();
#endif
            }

            return ResolvePublication(path, backupPath, tempPath, previousSnapshot, desired, active, allowRestore: backupPath != null);
        }
        catch (IOException ex)
        {
            Evidence.Log("menu.placement.write.failed", new { code = ex.HResult });
            return PublishResult.Failed;
        }
        catch (UnauthorizedAccessException)
        {
            return PublishResult.Failed;
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempPath))
                TryDeleteKnownFile(tempPath);
        }
    }

    /// <summary>
    /// SUCCESS solo se i byte attesi sono riletti. Lo snapshot precedente non è mai trattato come successo.
    /// Il ripristino è consentito solo per destinazione assente o certamente non valida.
    /// </summary>
    static PublishResult ResolvePublication(
        string path, string? backupPath, string tempPath, byte[]? previousSnapshot, byte[] desired, int active, bool allowRestore)
    {
#if FLIX_LAB
        if (MenuWindowPlacementLabHooks.SuppressDestinationRead)
            return PublishResult.Indeterminate;
#endif
        bool verified = VerifyFileBytes(path, desired, active);
#if FLIX_LAB
        if (MenuWindowPlacementLabHooks.ForceDestVerifyIndeterminate)
        {
            Interlocked.Increment(ref MenuWindowPlacementLabHooks.ForcedVerifyHits);
            verified = false;
        }
#endif
        DestClass observed = ClassifyDestination(path, desired, previousSnapshot);
        bool expectedReread = observed == DestClass.MatchesExpected && (verified || !verified);
        if (expectedReread)
        {
            NoteVerified();
            TryDeleteKnownFile(tempPath);
            TryDeleteKnownFile(backupPath);
            return PublishResult.Success;
        }
        if (observed == DestClass.MatchesPrevious)
        {
            TryDeleteKnownFile(tempPath);
            return PublishResult.Failed;
        }
        if (observed is DestClass.ValidOther or DestClass.Unreadable or DestClass.AccessDenied
            or DestClass.SharingViolation or DestClass.Indeterminate)
            return PublishResult.Indeterminate;
        if (observed == DestClass.Unsafe)
            return PublishResult.Indeterminate;
        if (!allowRestore || backupPath == null)
            return observed is DestClass.Absent or DestClass.Invalid ? PublishResult.Failed : PublishResult.Indeterminate;
        if (observed is DestClass.Absent or DestClass.Invalid or DestClass.DirectoryAbsent)
            return TryRestoreFromBackup(path, backupPath, previousSnapshot, desired, tempPath, observed);
        return PublishResult.Indeterminate;
    }

    static void NoteVerified()
    {
#if FLIX_LAB
        Interlocked.Increment(ref MenuWindowPlacementLabHooks.PublishVerified);
#endif
    }

    static DestClass ClassifyDestination(string path, byte[] expected, byte[]? previousSnapshot)
    {
        PlacementReadResult read = ReadPlacement(path);
        switch (read.Kind)
        {
            case PlacementReadKind.Valid:
                if (read.ValidSnapshot != null && read.ValidSnapshot.AsSpan().SequenceEqual(expected))
                    return DestClass.MatchesExpected;
                if (previousSnapshot != null && read.ValidSnapshot != null
                    && read.ValidSnapshot.AsSpan().SequenceEqual(previousSnapshot))
                    return DestClass.MatchesPrevious;
                return DestClass.ValidOther;
            case PlacementReadKind.Absent:
                return DestClass.Absent;
            case PlacementReadKind.DirectoryAbsent:
                return DestClass.DirectoryAbsent;
            case PlacementReadKind.Invalid:
                return DestClass.Invalid;
            case PlacementReadKind.Unreadable:
                return DestClass.Unreadable;
            case PlacementReadKind.AccessDenied:
                return DestClass.AccessDenied;
            case PlacementReadKind.SharingViolation:
                return DestClass.SharingViolation;
            case PlacementReadKind.Unsafe:
                return DestClass.Unsafe;
            default:
                return DestClass.Indeterminate;
        }
    }

    static PublishResult TryRestoreFromBackup(
        string path, string originalBackupPath, byte[]? previousSnapshot, byte[] desired, string orphanTemp, DestClass observed)
    {
        if (observed is not (DestClass.Absent or DestClass.Invalid))
            return PublishResult.Indeterminate;
        if (previousSnapshot == null)
            return PublishResult.Indeterminate;

        PathProbe backupProbe = ProbePath(originalBackupPath);
        if (backupProbe.Kind != PathProbeKind.FilePresent || backupProbe.IsReparse)
            return PublishResult.Indeterminate;

        byte[] backupBytes;
        try
        {
            using var stream = new FileStream(originalBackupPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != previousSnapshot.Length || stream.Length > MaxJsonReadBytes)
                return PublishResult.Indeterminate;
            backupBytes = new byte[stream.Length];
            int read = stream.Read(backupBytes, 0, backupBytes.Length);
            if (read != backupBytes.Length)
                return PublishResult.Indeterminate;
        }
        catch (IOException)
        {
            return PublishResult.Indeterminate;
        }
        catch (UnauthorizedAccessException)
        {
            return PublishResult.Indeterminate;
        }

        if (!backupBytes.AsSpan().SequenceEqual(previousSnapshot))
            return PublishResult.Indeterminate;
        if (!TryParseActive(backupBytes, out int backupActive) || !MatchesCanonical(backupBytes, backupActive))
            return PublishResult.Indeterminate;

        string? dir = Path.GetDirectoryName(path);
        if (dir == null || !IsStatePathSafe(path, dir))
            return PublishResult.Indeterminate;

        string stagingCopy = Path.Combine(dir, TempPrefix + Guid.NewGuid().ToString("N") + TempSuffix);
        string? restoreBackup = null;
        try
        {
            WriteVerifiedTemp(stagingCopy, backupBytes);
            if (!VerifyFileBytes(stagingCopy, backupBytes, backupActive))
                return PublishResult.Indeterminate;
#if FLIX_LAB
            MenuWindowPlacementLabHooks.RestoreStagingPrepared = true;
            if (MenuWindowPlacementLabHooks.BlockRestoreMove)
                return PublishResult.Indeterminate;
#endif
            DestClass again = ClassifyDestination(path, desired, previousSnapshot);
            if (again == DestClass.MatchesExpected)
            {
                NoteVerified();
                TryDeleteKnownFile(originalBackupPath);
                return PublishResult.Success;
            }
            if (again == DestClass.MatchesPrevious)
                return PublishResult.Failed;
            if (again is DestClass.ValidOther or DestClass.Unreadable or DestClass.AccessDenied
                or DestClass.SharingViolation or DestClass.Indeterminate or DestClass.Unsafe
                or DestClass.DirectoryAbsent)
                return PublishResult.Indeterminate;
            if (again == DestClass.Absent)
            {
                // Senza un file di destinazione File.Replace non può conservare il DACL. Il backup resta la copia valida.
                return PublishResult.Failed;
            }
            if (again != DestClass.Invalid)
                return PublishResult.Indeterminate;

            restoreBackup = Path.Combine(dir, TempPrefix + Guid.NewGuid().ToString("N") + BackupSuffix);
            try
            {
                ReplaceKeepingMetadata(stagingCopy, path, restoreBackup);
                stagingCopy = "";
            }
            catch (IOException)
            {
                return PublishResult.Indeterminate;
            }
            catch (UnauthorizedAccessException)
            {
                return PublishResult.Indeterminate;
            }
#if FLIX_LAB
            MenuWindowPlacementLabHooks.InvokeBeforeRestoreFinalVerify();
            if (MenuWindowPlacementLabHooks.FailRestoreFinalVerify)
                return PublishResult.Indeterminate;
#endif
            if (!VerifyFileBytes(path, backupBytes, backupActive))
                return PublishResult.Indeterminate;

            TryDeleteKnownFile(originalBackupPath);
            TryDeleteKnownFile(restoreBackup);
            if (!string.IsNullOrEmpty(orphanTemp))
                TryDeleteKnownFile(orphanTemp);
            Evidence.Log("menu.placement.recovered", new { restored = true });
            return PublishResult.Failed;
        }
        finally
        {
            if (!string.IsNullOrEmpty(stagingCopy))
                TryDeleteKnownFile(stagingCopy);
        }
    }

    static void ReplaceKeepingMetadata(string source, string destination, string backup) =>
        File.Replace(source, destination, backup, ignoreMetadataErrors: false);

    static void WriteVerifiedTemp(string tempPath, byte[] desired)
    {
        string? parent = Path.GetDirectoryName(tempPath);
        if (parent != null)
        {
            PathProbe probe = ProbePath(parent);
            if (probe.IsReparse || probe.Kind == PathProbeKind.Unsafe)
                throw new IOException("Reparse sul percorso temporaneo.");
        }
        using var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(desired, 0, desired.Length);
    }

    static bool VerifyFileBytes(string path, byte[] expected, int active)
    {
        try
        {
            PathProbe probe = ProbePath(path);
            if (probe.Kind != PathProbeKind.FilePresent || probe.IsReparse)
                return false;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length != expected.Length)
                return false;
            byte[] actual = new byte[expected.Length];
            int read = stream.Read(actual, 0, actual.Length);
            if (read != actual.Length || !actual.AsSpan().SequenceEqual(expected))
                return false;
            return TryParseActive(actual, out int parsed) && parsed == active && MatchesCanonical(actual, active);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    static void TryDeleteKnownFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            string name = Path.GetFileName(path);
            if (dir == null || !name.StartsWith(TempPrefix, StringComparison.OrdinalIgnoreCase))
                return;
            PathProbe probe = ProbePath(path);
            if (probe.IsReparse || probe.Kind == PathProbeKind.Unsafe)
                return;
            if (probe.Kind is PathProbeKind.FileAbsent or PathProbeKind.DirectoryAbsent)
                return;
            if (probe.Kind != PathProbeKind.FilePresent)
            {
                Evidence.Log("menu.placement.temp.cleanup.failed", new { phase = probe.Kind.ToString() });
                return;
            }
            File.Delete(path);
        }
        catch (IOException ex)
        {
            Evidence.Log("menu.placement.temp.cleanup.failed", new { code = ex.HResult });
        }
        catch (UnauthorizedAccessException)
        {
            Evidence.Log("menu.placement.temp.cleanup.failed", new { phase = "denied" });
        }
    }

    static bool TryNormalizeAbsolute(string path, out string full)
    {
        full = "";
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
            return false;
        try
        {
            full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    static bool IsStatePathSafe(string statePath, string userDataRoot)
    {
        if (!TryNormalizeAbsolute(statePath, out string fullState))
            return false;
        if (!TryNormalizeAbsolute(userDataRoot, out string fullRoot))
            return false;
        if (!IsStrictlyInside(fullRoot, fullState))
            return false;
        PathProbe probe = ProbePath(fullState);
        if (probe.IsReparse)
            return false;
        if (probe.Kind is PathProbeKind.AccessDenied or PathProbeKind.IoError or PathProbeKind.Indeterminate)
            return false;
        return ReparseFreeAncestors(fullRoot, fullState);
    }

    static bool IsStrictlyInside(string root, string candidate)
    {
        string normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        string normalizedCandidate = candidate.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return normalizedCandidate.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    static bool SamePath(string left, string right) =>
        string.Equals(
            left.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            right.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    static bool ReparseFreeAncestors(string trustedRoot, string? leaf)
    {
        if (string.IsNullOrWhiteSpace(leaf) || !TryNormalizeAbsolute(trustedRoot, out string stop))
            return false;
        if (!TryNormalizeAbsolute(leaf, out string current))
            return false;
        if (!SamePath(stop, current) && !IsStrictlyInside(stop, current))
            return false;
        while (true)
        {
            PathProbe probe = ProbePath(current);
            if (probe.IsReparse || probe.Kind == PathProbeKind.Unsafe)
                return false;
            if (probe.Kind is PathProbeKind.AccessDenied or PathProbeKind.IoError or PathProbeKind.Indeterminate)
                return false;
            if (SamePath(current, stop))
                break;
            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent))
                break;
            if (!SamePath(parent, stop) && !IsStrictlyInside(stop, parent))
                break;
            current = parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        return true;
    }

    static PathProbe ProbePath(string path)
    {
        try
        {
            FileAttributes attrs = File.GetAttributes(path);
            bool reparse = (attrs & FileAttributes.ReparsePoint) != 0;
            bool directory = (attrs & FileAttributes.Directory) != 0;
            if (reparse)
                return new PathProbe(PathProbeKind.Unsafe, true);
            return new PathProbe(directory ? PathProbeKind.DirectoryPresent : PathProbeKind.FilePresent, false);
        }
        catch (FileNotFoundException)
        {
            return new PathProbe(PathProbeKind.FileAbsent, false);
        }
        catch (DirectoryNotFoundException)
        {
            return new PathProbe(PathProbeKind.DirectoryAbsent, false);
        }
        catch (UnauthorizedAccessException)
        {
            return new PathProbe(PathProbeKind.AccessDenied, false);
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            return new PathProbe(PathProbeKind.SharingViolation, false);
        }
        catch (IOException ex) when (IsAccessDenied(ex))
        {
            return new PathProbe(PathProbeKind.AccessDenied, false);
        }
        catch (IOException)
        {
            return new PathProbe(PathProbeKind.IoError, false);
        }
        catch (ArgumentException)
        {
            return new PathProbe(PathProbeKind.Unsafe, false);
        }
        catch (NotSupportedException)
        {
            return new PathProbe(PathProbeKind.Unsafe, false);
        }
    }

    static bool IsSharingViolation(IOException ex)
    {
        int code = ex.HResult & 0xFFFF;
        return code is 32 or 33;
    }

    static bool IsAccessDenied(IOException ex) => (ex.HResult & 0xFFFF) == 5;

    sealed class PlacementState
    {
        public int Active { get; set; }
    }

    enum PlacementReadKind
    {
        Absent,
        DirectoryAbsent,
        Valid,
        Invalid,
        Unreadable,
        AccessDenied,
        SharingViolation,
        Unsafe,
        Indeterminate
    }

    enum DestClass
    {
        MatchesExpected,
        MatchesPrevious,
        ValidOther,
        Absent,
        DirectoryAbsent,
        Invalid,
        Unreadable,
        AccessDenied,
        SharingViolation,
        Indeterminate,
        Unsafe
    }

    enum PathProbeKind
    {
        FilePresent,
        DirectoryPresent,
        FileAbsent,
        DirectoryAbsent,
        AccessDenied,
        SharingViolation,
        IoError,
        Unsafe,
        Indeterminate
    }

    readonly struct PathProbe
    {
        internal PathProbeKind Kind { get; }
        internal bool IsReparse { get; }
        internal PathProbe(PathProbeKind kind, bool reparse)
        {
            Kind = kind;
            IsReparse = reparse;
        }
    }

    readonly struct PlacementReadResult
    {
        internal PlacementReadKind Kind { get; }
        internal int Active { get; }
        internal byte[]? ValidSnapshot { get; }

        PlacementReadResult(PlacementReadKind kind, int active, byte[]? snapshot)
        {
            Kind = kind;
            Active = active;
            ValidSnapshot = snapshot;
        }

        internal static PlacementReadResult Absent() => new(PlacementReadKind.Absent, 0, null);
        internal static PlacementReadResult DirectoryAbsent() => new(PlacementReadKind.DirectoryAbsent, 0, null);
        internal static PlacementReadResult Unsafe() => new(PlacementReadKind.Unsafe, 0, null);
        internal static PlacementReadResult Unreadable() => new(PlacementReadKind.Unreadable, 0, null);
        internal static PlacementReadResult AccessDenied() => new(PlacementReadKind.AccessDenied, 0, null);
        internal static PlacementReadResult SharingViolation() => new(PlacementReadKind.SharingViolation, 0, null);
        internal static PlacementReadResult Indeterminate() => new(PlacementReadKind.Indeterminate, 0, null);
        internal static PlacementReadResult Invalid(byte[]? snap = null) => new(PlacementReadKind.Invalid, 0, snap);
        internal static PlacementReadResult Valid(int active, byte[] snapshot) =>
            new(PlacementReadKind.Valid, active, snapshot);
    }

    internal enum PublishResult
    {
        Success,
        Failed,
        Indeterminate
    }

    internal sealed class MenuWindowLease : IDisposable
    {
        readonly string path;
        readonly object gate = new();
        LeasePhase phase;
        int certainFailures;
        readonly bool decrementAuthorized;

        internal int Slot { get; }

        MenuWindowLease(string path, int slot, bool decrementAuthorized)
        {
            this.path = path;
            Slot = slot;
            this.decrementAuthorized = decrementAuthorized;
            phase = decrementAuthorized ? LeasePhase.NotAttempted : LeasePhase.NotEnabled;
        }

        internal static MenuWindowLease Cosmetic(string path, int slot) =>
            new(path, slot, decrementAuthorized: false);

        internal static MenuWindowLease Persisted(string path, int slot) =>
            new(path, slot, decrementAuthorized: true);

        internal void ApplyTo(Window window) => Apply(window, Slot);

#if FLIX_LAB
        internal string PhaseForTests
        {
            get { lock (gate) return phase.ToString(); }
        }

        internal int CertainFailuresForTests
        {
            get { lock (gate) return certainFailures; }
        }
#endif

        public void Dispose()
        {
            lock (gate)
            {
                if (phase is LeasePhase.NotEnabled or LeasePhase.VerifiedSuccess or LeasePhase.Indeterminate)
                    return;
                if (!decrementAuthorized)
                {
                    phase = LeasePhase.NotEnabled;
                    return;
                }
                if (phase == LeasePhase.InProgress)
                    return;
                if (phase == LeasePhase.FailedCertain && certainFailures >= 2)
                    return;
                phase = LeasePhase.InProgress;
            }

            if (!TryRunUnderMutex(path, out Mutex? mutex, out bool abandoned))
            {
                lock (gate)
                    phase = certainFailures > 0 ? LeasePhase.FailedCertain : LeasePhase.NotAttempted;
                return;
            }

            try
            {
                if (abandoned)
                    Evidence.Log("menu.placement.lock.abandoned", new { phase = "dispose" });

                PlacementReadResult read = ReadPlacement(path);
                if (read.Kind != PlacementReadKind.Valid || read.Active <= 0 || read.ValidSnapshot == null)
                {
                    lock (gate)
                    {
                        if (read.Kind is PlacementReadKind.Unreadable or PlacementReadKind.AccessDenied
                            or PlacementReadKind.SharingViolation or PlacementReadKind.Indeterminate
                            or PlacementReadKind.Unsafe)
                            phase = LeasePhase.Indeterminate;
                        else
                        {
                            certainFailures = 2;
                            phase = LeasePhase.FailedCertain;
                        }
                    }
                    return;
                }

                int next = read.Active - 1;
                PublishResult result = PublishActive(path, next, read.ValidSnapshot);
                lock (gate)
                {
                    if (result == PublishResult.Success)
                        phase = LeasePhase.VerifiedSuccess;
                    else if (result == PublishResult.Indeterminate)
                        phase = LeasePhase.Indeterminate;
                    else
                    {
                        certainFailures++;
                        phase = LeasePhase.FailedCertain;
                    }
                }
            }
            catch (Exception)
            {
                lock (gate)
                    phase = LeasePhase.Indeterminate;
            }
            finally
            {
                ReleaseMutex(mutex);
            }
        }

        enum LeasePhase
        {
            NotAttempted,
            InProgress,
            FailedCertain,
            VerifiedSuccess,
            Indeterminate,
            NotEnabled
        }
    }
}

#if FLIX_LAB
internal static class MenuWindowPlacementLabHooks
{
    internal static volatile bool SkipPublishVerify;
    internal static volatile bool ForceDestVerifyIndeterminate;
    internal static volatile bool BlockRestoreMove;
    internal static volatile bool FailRestoreFinalVerify;
    internal static volatile bool SuppressDestinationRead;
    internal static volatile bool SimulateAccessDenied;
    internal static volatile bool RestoreStagingPrepared;
    internal static int PublishAttempts;
    internal static int PublishVerified;
    internal static int ForcedVerifyHits;
    internal static string? LastBackupPath;
    internal static Action? BeforePublishVerify;
    internal static Action? AfterReplaceBeforeDestRead;
    internal static Action? BeforeRestoreFinalVerify;
    internal static ManualResetEventSlim? PublishEntered;

    internal static void Reset()
    {
        SkipPublishVerify = false;
        ForceDestVerifyIndeterminate = false;
        BlockRestoreMove = false;
        FailRestoreFinalVerify = false;
        SuppressDestinationRead = false;
        SimulateAccessDenied = false;
        RestoreStagingPrepared = false;
        PublishAttempts = 0;
        PublishVerified = 0;
        ForcedVerifyHits = 0;
        LastBackupPath = null;
        BeforePublishVerify = null;
        AfterReplaceBeforeDestRead = null;
        BeforeRestoreFinalVerify = null;
        PublishEntered = null;
    }

    internal static void InvokeBeforePublishVerify() => BeforePublishVerify?.Invoke();
    internal static void InvokeAfterReplaceBeforeDestRead() => AfterReplaceBeforeDestRead?.Invoke();
    internal static void InvokeBeforeRestoreFinalVerify() => BeforeRestoreFinalVerify?.Invoke();
}
#endif
