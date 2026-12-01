using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Klarix.Updater.Infrastructure;

// Everything the updater does with files, behind one interface (an in-memory fake in the tests).
// Rules that hold for every implementation:
//   - nothing follows a symbolic link: Exists/IsSymlink look at the entry itself, readers refuse links;
//   - writes that a reader in another process may see are atomic (temp file in the same folder, flush to
//     disk, rename), so a reader never sees half a file;
//   - CreateNew fails when the entry exists (the lock).
public interface IFileSystem
{
    bool FileExists(string path);                 // a regular file or a link, not followed
    bool DirectoryExists(string path);
    bool IsSymlink(string path);
    byte[] ReadAllBytes(string path, int maxBytes); // refuses links and files larger than maxBytes (FileTooLargeException); an empty entry (also a FIFO) is never opened
    string? ReadAllTextOrNull(string path, int maxBytes);
    void WriteAtomic(string path, byte[] content);
    bool TryCreateNew(string path, byte[] content); // false when the entry already exists
    void AppendText(string path, string text);
    void Move(string source, string destination);   // never overwrites; FileNotFoundException when the source is gone
    void DeleteFile(string path);                   // no error when missing
    void DeleteDirectory(string path);              // recursive, no error when missing
    void CreateDirectory(string path);
    IReadOnlyList<string> ListDirectories(string path);
    IReadOnlyList<string> ListFiles(string path);
    DateTime LastWriteUtc(string path);
    long AvailableBytes(string path);
    string Sha256Hex(string path);
}

public sealed class FileTooLargeException(string path) : IOException($"File is larger than allowed: {Path.GetFileName(path)}");

public sealed class SymlinkRefusedException(string path) : IOException($"Refusing a symbolic link: {Path.GetFileName(path)}");

public sealed class LocalFileSystem : IFileSystem
{
    public bool FileExists(string path)
    {
        var info = new FileInfo(path);
        return info.Exists || info.LinkTarget is not null;
    }

    public bool DirectoryExists(string path)
    {
        var info = new DirectoryInfo(path);
        return info.Exists && info.LinkTarget is null;
    }

    public bool IsSymlink(string path)
    {
        try { return new FileInfo(path).LinkTarget is not null; }
        catch (IOException) { return false; }
    }

    // Test seam (race tests): runs after the first look at the name and before the file is opened, the moment in
    // which a compromised app could swap the entry. Never set in the program.
    internal Action<string>? BeforeOpen { get; init; }

    public byte[] ReadAllBytes(string path, int maxBytes)
    {
        if (IsSymlink(path)) throw new SymlinkRefusedException(path);
        BeforeOpen?.Invoke(path);
        // A FIFO (or a socket) in /update, which the app can write, reports size 0, and opening a FIFO for reading blocks
        // until a writer appears: the request loop would hang for good while the heartbeat still says "ready".
        // On Linux the file is therefore opened non-blocking and judged by what the OPEN handle is (UnixFile), so
        // there is no gap between a check of the name and the open; the first look above is only a quick refusal.
        if (UnixFile.IsSupported) return ReadOpened(path, maxBytes);
        // Elsewhere (a Windows development build) an empty entry has nothing to read anyway, so it is never opened.
        // (Throws FileNotFoundException when it is missing.)
        if (new FileInfo(path).Length == 0) return [];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        // Read at most one byte more than allowed: enough to know the file is too large, never the whole of a huge file.
        var buffer = new byte[maxBytes + 1];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0) total += read;
        if (total > maxBytes) throw new FileTooLargeException(path);
        return buffer.AsSpan(0, total).ToArray();
    }

    // Linux: open(O_NONBLOCK | O_NOFOLLOW), then fstat on the open handle.
    //   - not a regular file (FIFO, socket, device, folder): nothing to read, [] like an empty file;
    //   - owned by another user than the updater: refused (the updater and the app run as the same user, and the
    //     files of the exchange folder are private to it; anything else was not written by them);
    //   - larger than maxBytes: FileTooLargeException before a byte is read.
    // The bytes are then read from that very handle, so the file that was judged is the file that is read.
    private static byte[] ReadOpened(string path, int maxBytes)
    {
        using var handle = UnixFile.OpenNonBlocking(path);
        var facts = UnixFile.Stat(handle);
        if (!facts.IsRegular || facts.Length == 0) return [];
        if (facts.OwnerUid != UnixFile.EffectiveUid)
            throw new IOException("The file belongs to another user than the updater: " + Path.GetFileName(path));
        if (facts.Length > maxBytes) throw new FileTooLargeException(path);

        // Read at most one byte more than allowed: the file may have grown since fstat, and a huge one is never read whole.
        var buffer = new byte[maxBytes + 1];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = RandomAccess.Read(handle, buffer.AsSpan(total), total)) > 0) total += read;
        if (total > maxBytes) throw new FileTooLargeException(path);
        return buffer.AsSpan(0, total).ToArray();
    }

    public string? ReadAllTextOrNull(string path, int maxBytes)
    {
        try { return Encoding.UTF8.GetString(ReadAllBytes(path, maxBytes)); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public void WriteAtomic(string path, byte[] content)
    {
        var dir = Path.GetDirectoryName(path) ?? ".";
        var temp = Path.Combine(dir, "." + Path.GetFileName(path) + "." + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)) + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }
            // Same folder = same file system, so the rename is atomic; it replaces an older file (or a planted link) in one step.
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    public bool TryCreateNew(string path, byte[] content)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(content);
            stream.Flush(flushToDisk: true);
            return true;
        }
        catch (IOException) when (FileExists(path)) { return false; }
    }

    public void AppendText(string path, string text)
    {
        if (IsSymlink(path)) throw new SymlinkRefusedException(path);
        File.AppendAllText(path, text, Encoding.UTF8);
    }

    public void Move(string source, string destination) => File.Move(source, destination, overwrite: false);

    public void DeleteFile(string path) => TryDelete(path);

    public void DeleteDirectory(string path)
    {
        var info = new DirectoryInfo(path);
        if (info.LinkTarget is not null) { info.Delete(); return; }   // a link: remove the link, never the target's content
        if (info.Exists) info.Delete(recursive: true);
    }

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public IReadOnlyList<string> ListDirectories(string path) =>
        Directory.Exists(path) ? Directory.GetDirectories(path).Where(d => new DirectoryInfo(d).LinkTarget is null).ToList() : [];

    public IReadOnlyList<string> ListFiles(string path) =>
        Directory.Exists(path) ? Directory.GetFiles(path).ToList() : [];

    public DateTime LastWriteUtc(string path) =>
        Directory.Exists(path) ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path);

    // On Linux DriveInfo asks statvfs for the given path, which works for any folder, not only a mount point.
    public long AvailableBytes(string path) => new DriveInfo(path).AvailableFreeSpace;

    public string Sha256Hex(string path)
    {
        if (IsSymlink(path)) throw new SymlinkRefusedException(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (DirectoryNotFoundException) { }
    }
}
