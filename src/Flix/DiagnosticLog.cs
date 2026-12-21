using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Flix;

/// <summary>
/// Scrittura confinata di events.jsonl. Il lock di Evidence è interno al processo.
/// Il LockFileEx coordina solo processi che usano lo stesso protocollo: non è un confine di sicurezza.
/// Resta una finestra fra la chiusura dell'handle e una sostituzione esterna, e CreateHardLink può
/// aggiungersi durante WriteFile. Non è una garanzia assoluta.
/// </summary>
internal static class DiagnosticLog
{
    internal const long RotationBytes = 2L * 1024 * 1024;

    internal static bool TryAppend(string? directory, string line)
    {
        if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrEmpty(line)) return false;
        string normalized;
        try { normalized = PathGuard.Normalize(directory, directory: true); }
        catch (PathGuard.Rejection) { return false; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }

        var held = new List<SafeFileHandle>();
        try
        {
            if (!TryHoldDirectory(normalized, held)) return false;
            string logPath = normalized + "\\events.jsonl";
            string previousPath = logPath + ".previous";
            if (!TryRotate(held[held.Count - 1], logPath, previousPath)) return false;
            return TryWrite(logPath, line);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        finally
        {
            for (int i = held.Count - 1; i >= 0; i--) held[i].Dispose();
        }
    }

    static bool TryHoldDirectory(string normalized, List<SafeFileHandle> held)
    {
        string root = normalized[..3];
        var rootHandle = OpenDirectory(root);
        if (rootHandle == null || !IsRealDirectory(rootHandle))
        {
            rootHandle?.Dispose();
            return false;
        }
        held.Add(rootHandle);
        string rest = normalized.Length == 3 ? "" : normalized[3..];
        if (rest.Length == 0) return false;
        string current = root;
        foreach (string segment in rest.Split('\\'))
        {
            if (segment.Length == 0 || segment is "." or ".." || segment.Contains(':')) return false;
            string next = current.EndsWith('\\') ? current + segment : current + "\\" + segment;
            if (!PathExists(next))
            {
                if (!CreateDirectoryW(OpenName(next), IntPtr.Zero) && Marshal.GetLastWin32Error() != ErrorAlreadyExists)
                    return false;
            }
            var handle = OpenDirectory(next);
            if (handle == null || !IsRealDirectory(handle))
            {
                handle?.Dispose();
                return false;
            }
            held.Add(handle);
            current = next;
        }
        return true;
    }

    static bool TryRotate(SafeFileHandle parent, string logPath, string previousPath)
    {
        var state = Classify(logPath, out long length);
        if (state == Presence.Absent) return true;
        if (state != Presence.Safe || length < RotationBytes) return state == Presence.Safe;
        var previous = Classify(previousPath, out _);
        if (previous == Presence.Unsafe) return false;
        var source = OpenFile(logPath, GenericRead | DeleteAccess, FileShareRead | FileShareWrite, OpenExistingDisposition);
        if (source == null) return false;
        try
        {
            if (!IsReplaceableFile(source, out long heldLength) || heldLength < RotationBytes) return false;
            var again = Classify(previousPath, out _);
            if (again == Presence.Unsafe) return false;
            return RenameWithin(source, previousPath, again == Presence.Safe);
        }
        finally { source.Dispose(); }
    }

    static bool TryWrite(string logPath, string line)
    {
        var handle = OpenFile(logPath, GenericRead | FileAppendData, FileShareRead | FileShareWrite, OpenAlwaysDisposition);
        if (handle == null) return false;
        bool locked = false;
        try
        {
            if (!WaitLock(handle)) return false;
            locked = true;
            if (!IsReplaceableFile(handle, out _)) return false;
            byte[] bytes = Encoding.UTF8.GetBytes(line);
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = bytes.Length - offset;
                byte[] slice = new byte[count];
                Buffer.BlockCopy(bytes, offset, slice, 0, count);
                if (!WriteFile(handle, slice, count, out int written, IntPtr.Zero) || written <= 0) return false;
                offset += written;
            }
            FlushFileBuffers(handle);
            return true;
        }
        finally
        {
            if (locked) Unlock(handle);
            handle.Dispose();
        }
    }

    enum Presence { Absent, Safe, Unsafe }

    static Presence Classify(string path, out long length)
    {
        length = 0;
        uint attributes = GetFileAttributesW(OpenName(path));
        if (attributes == InvalidAttributes)
        {
            int error = Marshal.GetLastWin32Error();
            return error is ErrorFileNotFound or ErrorPathNotFound ? Presence.Absent : Presence.Unsafe;
        }
        if ((attributes & FileAttributeReparsePoint) != 0 || (attributes & FileAttributeDirectory) != 0 || (attributes & FileAttributeOffline) != 0)
            return Presence.Unsafe;
        var handle = OpenFile(path, FileReadAttributes, FileShareRead | FileShareWrite, OpenExistingDisposition);
        if (handle == null) return Presence.Unsafe;
        try
        {
            return IsReplaceableFile(handle, out length) ? Presence.Safe : Presence.Unsafe;
        }
        finally { handle.Dispose(); }
    }

    static bool IsReplaceableFile(SafeFileHandle handle, out long length)
    {
        length = 0;
        if (!GetFileInformationByHandleEx(handle, FileAttributeTagInfoClass, out FileAttributeTagInfo tag, (uint)Marshal.SizeOf<FileAttributeTagInfo>())
            || !GetFileInformationByHandleEx(handle, FileStandardInfoClass, out FileStandardInfo standard, (uint)Marshal.SizeOf<FileStandardInfo>()))
            return false;
        if ((tag.FileAttributes & FileAttributeReparsePoint) != 0 || tag.ReparseTag != 0) return false;
        if ((tag.FileAttributes & FileAttributeOffline) != 0 || (tag.FileAttributes & FileAttributeDirectory) != 0) return false;
        if (standard.Directory != 0 || standard.DeletePending != 0 || standard.NumberOfLinks != 1) return false;
        length = standard.EndOfFile;
        return true;
    }

    static bool RenameWithin(SafeFileHandle source, string destination, bool replace)
    {
        if (destination.IndexOf(':') != 1) return false;
        byte[] nameBytes = Encoding.Unicode.GetBytes(destination);
        byte[] buffer = new byte[20 + nameBytes.Length + 2];
        BitConverter.GetBytes(replace ? 1u : 0u).CopyTo(buffer, 0);
        BitConverter.GetBytes(nameBytes.Length).CopyTo(buffer, 16);
        Buffer.BlockCopy(nameBytes, 0, buffer, 20, nameBytes.Length);
        if (SetFileInformationByHandle(source, FileRenameInfoEx, buffer, (uint)buffer.Length)) return true;
        buffer[0] = replace ? (byte)1 : (byte)0;
        buffer[1] = 0;
        buffer[2] = 0;
        buffer[3] = 0;
        return SetFileInformationByHandle(source, FileRenameInfo, buffer, (uint)buffer.Length);
    }

    static bool WaitLock(SafeFileHandle handle)
    {
        var overlapped = new NativeOverlapped();
        for (int attempt = 0; attempt < 20; attempt++)
        {
            if (LockFileEx(handle, LockExclusive | LockFailImmediately, 0, uint.MaxValue, uint.MaxValue, ref overlapped))
                return true;
            System.Threading.Thread.Sleep(10);
        }
        return false;
    }

    static void Unlock(SafeFileHandle handle)
    {
        var overlapped = new NativeOverlapped();
        UnlockFileEx(handle, 0, uint.MaxValue, uint.MaxValue, ref overlapped);
    }

    static SafeFileHandle? OpenDirectory(string path)
    {
        var handle = CreateFileW(OpenName(path), FileReadAttributes | FileListDirectory, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExistingDisposition, FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) { handle.Dispose(); return null; }
        return handle;
    }

    static SafeFileHandle? OpenFile(string path, uint access, uint share, uint disposition)
    {
        var handle = CreateFileW(OpenName(path), access, share, IntPtr.Zero, disposition, FileAttributeNormal | FileFlagOpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) { handle.Dispose(); return null; }
        return handle;
    }

    static bool IsRealDirectory(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandleEx(handle, FileAttributeTagInfoClass, out FileAttributeTagInfo tag, (uint)Marshal.SizeOf<FileAttributeTagInfo>()))
            return false;
        if ((tag.FileAttributes & FileAttributeReparsePoint) != 0 || tag.ReparseTag != 0) return false;
        if ((tag.FileAttributes & FileAttributeOffline) != 0) return false;
        return (tag.FileAttributes & FileAttributeDirectory) != 0;
    }

    static bool PathExists(string path)
    {
        uint attributes = GetFileAttributesW(OpenName(path));
        return attributes != InvalidAttributes;
    }

    static string OpenName(string path) => path.Length >= 260 ? @"\\?\" + path : path;

    const uint GenericRead = 0x80000000;
    const uint FileReadAttributes = 0x80;
    const uint FileListDirectory = 0x1;
    const uint FileAppendData = 0x4;
    const uint DeleteAccess = 0x00010000;
    const uint FileShareRead = 0x1;
    const uint FileShareWrite = 0x2;
    const uint OpenExistingDisposition = 3;
    const uint OpenAlwaysDisposition = 4;
    const uint FileAttributeNormal = 0x80;
    const uint FileFlagOpenReparsePoint = 0x00200000;
    const uint FileFlagBackupSemantics = 0x02000000;
    const uint FileAttributeDirectory = 0x10;
    const uint FileAttributeReparsePoint = 0x400;
    const uint FileAttributeOffline = 0x1000;
    const uint InvalidAttributes = 0xFFFFFFFF;
    const uint LockExclusive = 0x2;
    const uint LockFailImmediately = 0x1;
    const int FileStandardInfoClass = 1;
    const int FileAttributeTagInfoClass = 9;
    const int FileRenameInfo = 3;
    const int FileRenameInfoEx = 22;
    const int ErrorFileNotFound = 2;
    const int ErrorPathNotFound = 3;
    const int ErrorAlreadyExists = 183;

    [StructLayout(LayoutKind.Sequential)]
    struct FileAttributeTagInfo
    {
        public uint FileAttributes;
        public uint ReparseTag;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct FileStandardInfo
    {
        public long AllocationSize;
        public long EndOfFile;
        public uint NumberOfLinks;
        public byte DeletePending;
        public byte Directory;
        public ushort Reserved;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", EntryPoint = "CreateDirectoryW", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateDirectoryW(string name, IntPtr security);

    [DllImport("kernel32.dll", EntryPoint = "GetFileAttributesW", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern uint GetFileAttributesW(string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int fileInformationClass, out FileAttributeTagInfo info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int fileInformationClass, out FileStandardInfo info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle, int fileInformationClass, byte[] info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(SafeFileHandle handle, byte[] buffer, int count, out int written, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool FlushFileBuffers(SafeFileHandle handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool LockFileEx(SafeFileHandle handle, uint flags, uint reserved, uint lengthLow, uint lengthHigh, ref NativeOverlapped overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool UnlockFileEx(SafeFileHandle handle, uint reserved, uint lengthLow, uint lengthHigh, ref NativeOverlapped overlapped);
}
