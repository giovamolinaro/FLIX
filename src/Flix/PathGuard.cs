using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Flix;

/// <summary>
/// Camminata radice-verso-file. Gli handle di protezione non concedono FILE_SHARE_DELETE.
/// Directory: accesso FILE_READ_ATTRIBUTES | FILE_LIST_DIRECTORY, condivisione lettura e scrittura, durata del job, chiusura in Dispose.
/// File sorgente: accesso GENERIC_READ, sola FILE_SHARE_READ, stesso ciclo di vita. Le letture interne usano questo handle.
/// Il confronto dell'identità sull'handle tenuto non sostituisce la riapertura del percorso.
/// </summary>
internal static class PathGuard
{
    internal const string ReparseMessage = "Percorso non ammesso: un elemento del percorso è un reparse point.";
    internal const string RejectMessage = "Percorso non ammesso.";

    internal enum Reason { Lexical, Volume, Reparse, Offline, Identity, Attribute, Unverified }

    internal sealed class Rejection : IOException
    {
        internal Reason Reason { get; }
        internal int Win32 { get; }
        internal Rejection(Reason reason, int win32, string? message = null)
            : base(message ?? (reason == Reason.Reparse ? ReparseMessage : RejectMessage))
        {
            Reason = reason;
            Win32 = win32;
        }
    }

    internal readonly record struct ObjectId(ulong Volume, ulong Low, ulong High);

    internal sealed class Component
    {
        internal required string Path;
        internal ObjectId Id;
        internal uint Attributes;
        internal uint ReparseTag;
        internal bool Directory;
        internal SafeFileHandle? Handle;
    }

    internal sealed class Session : IDisposable
    {
        readonly List<Component> source;
        List<Component>? job;
        bool disposed;
        internal string FullPath { get; }
        internal string ParentPath { get; }
        internal int PathWalks { get; private set; } = 1;
        internal int HandlesOpened { get; private set; }
        internal int HandlesClosed { get; private set; }
        internal void NoteClosed() => HandlesClosed++;

        internal Session(string fullPath, string parentPath, List<Component> source)
        {
            FullPath = fullPath;
            ParentPath = parentPath;
            this.source = source;
            HandlesOpened = source.Count(c => c.Handle != null);
        }

        internal long Length
        {
            get
            {
                var file = source[^1];
                if (file.Handle == null || !GetFileSizeEx(file.Handle, out long size))
                    throw new Rejection(Reason.Unverified, Marshal.GetLastWin32Error());
                return size;
            }
        }

        internal void Recheck()
        {
            ThrowIfDisposed();
            CheckHeld(source);
            if (job != null) CheckHeld(job);
            ComparePath(FullPath, source, finalIsFile: true);
            if (job != null) ComparePath(job[^1].Path, job, finalIsFile: false);
        }

        internal bool TryRecheck()
        {
            try { Recheck(); return true; }
            catch (Rejection) { return false; }
        }

        internal void BindJob(string jobDirectory)
        {
            ThrowIfDisposed();
            if (job != null) throw new InvalidOperationException("Directory di job già associata.");
            Recheck();
            string jobPath = Normalize(jobDirectory, directory: true);
            string? parent = ParentOf(jobPath);
            if (!string.Equals(parent, ParentPath, StringComparison.OrdinalIgnoreCase))
                throw new Rejection(Reason.Lexical, 0);
            var walked = Walk(jobPath, retain: true, finalIsFile: false);
            try
            {
                int parentCount = source.Count - 1;
                if (walked.Count != parentCount + 1)
                    throw new Rejection(Reason.Identity, 0);
                for (int i = 0; i < parentCount; i++)
                    if (!SameObject(source[i], walked[i]))
                        throw new Rejection(Reason.Identity, 0);
                job = walked;
                HandlesOpened += walked.Count(c => c.Handle != null);
                walked = null;
            }
            finally { if (walked != null) Close(walked, this); }
        }

        internal void ReleaseJobHandles()
        {
            if (job == null) return;
            Close(job, this);
        }

        internal void ReleaseAll()
        {
            ReleaseJobHandles();
            Close(source, this);
        }

        internal byte[] ReadAllBytes()
        {
            long length = Length;
            if (length > int.MaxValue) throw new IOException("File assente o oltre il limite di 2 GiB.");
            var file = source[^1].Handle ?? throw new Rejection(Reason.Unverified, 0);
            if (!SetFilePointerEx(file, 0, out _, 0))
                throw new Rejection(Reason.Unverified, Marshal.GetLastWin32Error());
            byte[] buffer = new byte[length];
            byte[] chunkBuffer = new byte[Math.Min(1 << 20, buffer.Length == 0 ? 1 : buffer.Length)];
            int offset = 0;
            while (offset < buffer.Length)
            {
                int chunk = Math.Min(chunkBuffer.Length, buffer.Length - offset);
                if (!ReadFile(file, chunkBuffer, chunk, out int read, IntPtr.Zero) || read <= 0)
                    throw new Rejection(Reason.Unverified, Marshal.GetLastWin32Error());
                Buffer.BlockCopy(chunkBuffer, 0, buffer, offset, read);
                offset += read;
            }
            return buffer;
        }

        internal void CopyTo(string destination)
        {
            long length = Length;
            var file = source[^1].Handle ?? throw new Rejection(Reason.Unverified, 0);
            if (!SetFilePointerEx(file, 0, out _, 0))
                throw new Rejection(Reason.Unverified, Marshal.GetLastWin32Error());
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            byte[] buffer = new byte[81920];
            long left = length;
            while (left > 0)
            {
                int chunk = (int)Math.Min(buffer.Length, left);
                if (!ReadFile(file, buffer, chunk, out int read, IntPtr.Zero) || read <= 0)
                    throw new Rejection(Reason.Unverified, Marshal.GetLastWin32Error());
                output.Write(buffer, 0, read);
                left -= read;
            }
            output.Flush(true);
        }

        internal ShareProbe ProbeCompatibility(string stagingParent)
        {
            int readCode = 0;
            bool readOk = false;
            var read = CreateFileW(FullPath, GenericRead, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, FileAttributeNormal, IntPtr.Zero);
            if (read.IsInvalid) readCode = Marshal.GetLastWin32Error();
            else { readOk = true; read.Dispose(); }
            int deleteCode = 0;
            bool deleteBlocked = false;
            var del = CreateFileW(FullPath, DeleteAccess, FileShareRead | FileShareWrite | FileShareDelete, IntPtr.Zero, OpenExisting, FileAttributeNormal, IntPtr.Zero);
            if (del.IsInvalid) { deleteCode = Marshal.GetLastWin32Error(); deleteBlocked = deleteCode == ErrorSharingViolation; }
            else del.Dispose();
            int dirCode = 0;
            bool dirOk = false;
            string staging = Path.Combine(stagingParent, ".flix-probe-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(staging);
                dirOk = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                dirCode = ex.HResult & 0xFFFF;
            }
            finally
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging); } catch (IOException) { }
            }
            return new ShareProbe(readOk, readCode, deleteBlocked, deleteCode, dirOk, dirCode);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ReleaseAll();
#if FLIX_LAB
            string? evidence = Environment.GetEnvironmentVariable("FLIX_SEC_HF01_EVIDENCE");
            if (!string.IsNullOrWhiteSpace(evidence))
            {
                try
                {
                    Directory.CreateDirectory(evidence);
                    File.AppendAllText(Path.Combine(evidence, "handles.log"),
                        DateTimeOffset.UtcNow.ToString("o") + "\t" + HandlesOpened + "\t" + HandlesClosed + "\t" + PathWalks + "\t" + FullPath + Environment.NewLine);
                }
                catch (IOException) { }
            }
#endif
        }

        void ComparePath(string path, List<Component> stored, bool finalIsFile)
        {
            var fresh = Walk(path, retain: false, finalIsFile: finalIsFile);
            PathWalks++;
            try
            {
                if (fresh.Count != stored.Count) throw new Rejection(Reason.Identity, 0);
                for (int i = 0; i < stored.Count; i++)
                {
                    if (!stored[i].Id.Equals(fresh[i].Id)) throw new Rejection(Reason.Identity, 0);
                    if (Relevant(stored[i].Attributes) != Relevant(fresh[i].Attributes) || stored[i].ReparseTag != fresh[i].ReparseTag)
                        throw AttributeChange(fresh[i]);
                }
            }
            finally { Close(fresh, this); }
        }

        void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(Session));
        }
    }

    internal readonly record struct ShareProbe(bool ReadOpenSucceeded, int ReadWin32, bool DeleteOpenBlocked, int DeleteWin32, bool DirectoryCreateSucceeded, int DirectoryCreateWin32);

    internal static Action<Session, string>? Checkpoint = null;

    internal static void NoteCheckpoint(Session session, string name) => Checkpoint?.Invoke(session, name);

    internal static void Validate(string path) => Close(Walk(Normalize(path, directory: false), retain: false, finalIsFile: true), null);

    internal static Session Open(string path)
    {
        string full = Normalize(path, directory: false);
        var walked = Walk(full, retain: true, finalIsFile: true);
        try
        {
            string parent = ParentOf(full) ?? throw new Rejection(Reason.Lexical, 0);
            var session = new Session(full, parent, walked);
            walked = null;
            return session;
        }
        finally { if (walked != null) Close(walked, null); }
    }

    internal static void EnsureCleanForDeletion(string directory)
    {
        string full = Normalize(directory, directory: true);
        var walked = Walk(full, retain: false, finalIsFile: false);
        Close(walked, null);
    }

    static List<Component> Walk(string normalized, bool retain, bool finalIsFile)
    {
        string root = normalized[..3];
        string rest = normalized.Length == 3 ? "" : normalized[3..];
        string[] segments = rest.Length == 0 ? [] : rest.Split('\\');
        if (finalIsFile && segments.Length == 0) throw new Rejection(Reason.Lexical, 0);
        var list = new List<Component>();
        try
        {
            string current = root;
            list.Add(OpenOne(current, directory: true, retain));
            RequireDirectory(list[^1]);
            for (int i = 0; i < segments.Length; i++)
            {
                bool last = i == segments.Length - 1;
                bool asDirectory = !last || !finalIsFile;
                current = current.EndsWith('\\') ? current + segments[i] : current + "\\" + segments[i];
                var component = OpenOne(current, asDirectory, retain);
                try
                {
                    if (asDirectory) RequireDirectory(component);
                    else RequireFile(component);
                    list.Add(component);
                }
                catch
                {
                    component.Handle?.Dispose();
                    component.Handle = null;
                    throw;
                }
            }
            return list;
        }
        catch
        {
            Close(list, null);
            throw;
        }
    }

    static Component OpenOne(string path, bool directory, bool retain)
    {
        uint access = directory ? FileReadAttributes | FileListDirectory : GenericRead;
        uint flags = FileFlagOpenReparsePoint | (directory ? FileFlagBackupSemantics : FileAttributeNormal);
        uint share = directory ? FileShareRead | FileShareWrite : FileShareRead;
        var handle = CreateFileW(OpenName(path), access, share, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Rejection(Reason.Unverified, error);
        }
        try
        {
            if (!GetFileInformationByHandleEx(handle, FileAttributeTagInfo, out FILE_ATTRIBUTE_TAG_INFO tag, (uint)Marshal.SizeOf<FILE_ATTRIBUTE_TAG_INFO>())
                || !GetFileInformationByHandleEx(handle, FileIdInfo, out FILE_ID_INFO id, (uint)Marshal.SizeOf<FILE_ID_INFO>()))
            {
                int error = Marshal.GetLastWin32Error();
                throw new Rejection(Reason.Unverified, error);
            }
            var component = new Component
            {
                Path = path,
                Id = new ObjectId(id.VolumeSerialNumber, id.FileIdLow, id.FileIdHigh),
                Attributes = tag.FileAttributes,
                ReparseTag = tag.ReparseTag,
                Directory = directory,
                Handle = retain ? handle : null
            };
            if (!retain) handle.Dispose();
            return component;
        }
        catch
        {
            if (!handle.IsClosed) handle.Dispose();
            throw;
        }
    }

    static void RequireDirectory(Component component)
    {
        if ((component.Attributes & FileAttributeReparsePoint) != 0 || component.ReparseTag != 0)
            throw new Rejection(Reason.Reparse, ErrorAccessDenied);
        if ((component.Attributes & FileAttributeOffline) != 0)
            throw new Rejection(Reason.Offline, ErrorAccessDenied);
        if ((component.Attributes & FileAttributeDirectory) == 0)
            throw new Rejection(Reason.Unverified, ErrorAccessDenied);
    }

    static void RequireFile(Component component)
    {
        if ((component.Attributes & FileAttributeReparsePoint) != 0 || component.ReparseTag != 0)
            throw new Rejection(Reason.Reparse, ErrorAccessDenied);
        if ((component.Attributes & FileAttributeOffline) != 0)
            throw new Rejection(Reason.Offline, ErrorAccessDenied);
        if ((component.Attributes & FileAttributeDirectory) != 0)
            throw new Rejection(Reason.Unverified, ErrorAccessDenied);
    }

    static void CheckHeld(List<Component> components)
    {
        foreach (var component in components)
        {
            if (component.Handle == null || component.Handle.IsInvalid || component.Handle.IsClosed) continue;
            if (!GetFileInformationByHandleEx(component.Handle, FileAttributeTagInfo, out FILE_ATTRIBUTE_TAG_INFO tag, (uint)Marshal.SizeOf<FILE_ATTRIBUTE_TAG_INFO>())
                || !GetFileInformationByHandleEx(component.Handle, FileIdInfo, out FILE_ID_INFO id, (uint)Marshal.SizeOf<FILE_ID_INFO>()))
                throw new Rejection(Reason.Unverified, Marshal.GetLastWin32Error());
            var current = new ObjectId(id.VolumeSerialNumber, id.FileIdLow, id.FileIdHigh);
            if (!current.Equals(component.Id)) throw new Rejection(Reason.Identity, 0);
            if (Relevant(component.Attributes) != Relevant(tag.FileAttributes) || component.ReparseTag != tag.ReparseTag)
                throw AttributeChange(tag.FileAttributes, tag.ReparseTag);
        }
    }

    static Rejection AttributeChange(Component component) => AttributeChange(component.Attributes, component.ReparseTag);

    static Rejection AttributeChange(uint attributes, uint tag)
    {
        if ((attributes & FileAttributeReparsePoint) != 0 || tag != 0) return new Rejection(Reason.Reparse, ErrorAccessDenied);
        if ((attributes & FileAttributeOffline) != 0) return new Rejection(Reason.Offline, ErrorAccessDenied);
        return new Rejection(Reason.Attribute, ErrorAccessDenied);
    }

    static bool SameObject(Component held, Component fresh) =>
        held.Id.Equals(fresh.Id) && Relevant(held.Attributes) == Relevant(fresh.Attributes) && held.ReparseTag == fresh.ReparseTag;

    static uint Relevant(uint attributes) => attributes & (FileAttributeReparsePoint | FileAttributeOffline | FileAttributeDirectory);

    internal static string Normalize(string path, bool directory)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new Rejection(Reason.Lexical, 0);
        string text = path.Replace('/', '\\');
        if (text.StartsWith(@"\\", StringComparison.Ordinal) || text.StartsWith(@"\??\", StringComparison.Ordinal))
            throw new Rejection(Reason.Lexical, 0);
        if (text.Length < 3 || !char.IsLetter(text[0]) || text[1] != ':' || text[2] != '\\')
            throw new Rejection(Reason.Lexical, 0);
        if (!directory && text.EndsWith('\\')) throw new Rejection(Reason.Lexical, 0);
        if (text.IndexOf(':', 2) >= 0) throw new Rejection(Reason.Lexical, 0);
        string rest = text[3..].TrimEnd('\\');
        if (rest.Length == 0) throw new Rejection(Reason.Lexical, 0);
        foreach (string segment in rest.Split('\\'))
        {
            if (segment.Length == 0 || segment == "." || segment == ".." || IsDevice(segment))
                throw new Rejection(Reason.Lexical, 0);
        }
        string root = text[..3];
        uint drive = GetDriveTypeW(root);
        if (drive is DriveNoRootDir or DriveRemote or DriveUnknown)
            throw new Rejection(Reason.Volume, ErrorAccessDenied);
        return root + rest;
    }

    static string? ParentOf(string normalized)
    {
        int slash = normalized.LastIndexOf('\\');
        if (slash < 2) return null;
        return slash == 2 ? normalized[..3] : normalized[..slash];
    }

    static bool IsDevice(string segment)
    {
        if (Devices.Contains(segment, StringComparer.OrdinalIgnoreCase)) return true;
        int dot = segment.IndexOf('.');
        if (dot <= 0) return false;
        return Devices.Contains(segment[..dot], StringComparer.OrdinalIgnoreCase);
    }

    static readonly string[] Devices = ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];

    static string OpenName(string path) => path.Length >= 260 ? @"\\?\" + path : path;

    static void Close(List<Component> components, Session? session)
    {
        foreach (var component in components)
        {
            if (component.Handle == null) continue;
            component.Handle.Dispose();
            component.Handle = null;
            session?.NoteClosed();
        }
    }

    const uint GenericRead = 0x80000000;
    const uint FileReadAttributes = 0x80;
    const uint FileListDirectory = 0x1;
    const uint DeleteAccess = 0x00010000;
    const uint FileShareRead = 0x1;
    const uint FileShareWrite = 0x2;
    const uint FileShareDelete = 0x4;
    const uint OpenExisting = 3;
    const uint FileAttributeNormal = 0x80;
    const uint FileFlagOpenReparsePoint = 0x00200000;
    const uint FileFlagBackupSemantics = 0x02000000;
    const uint FileAttributeDirectory = 0x10;
    const uint FileAttributeReparsePoint = 0x400;
    const uint FileAttributeOffline = 0x1000;
    const int FileAttributeTagInfo = 9;
    const int FileIdInfo = 18;
    const int ErrorSharingViolation = 32;
    const int ErrorAccessDenied = 5;
    const uint DriveUnknown = 0;
    const uint DriveNoRootDir = 1;
    const uint DriveRemote = 4;

    [StructLayout(LayoutKind.Sequential)]
    struct FILE_ID_INFO
    {
        public ulong VolumeSerialNumber;
        public ulong FileIdLow;
        public ulong FileIdHigh;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FILE_ATTRIBUTE_TAG_INFO
    {
        public uint FileAttributes;
        public uint ReparseTag;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int fileInformationClass, out FILE_ATTRIBUTE_TAG_INFO info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int fileInformationClass, out FILE_ID_INFO info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileSizeEx(SafeFileHandle handle, out long size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFilePointerEx(SafeFileHandle handle, long distance, out long next, uint method);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadFile(SafeFileHandle handle, byte[] buffer, int count, out int read, IntPtr overlapped);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetDriveTypeW(string root);
}
