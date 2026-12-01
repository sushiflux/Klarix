using System.Security.Cryptography;
using System.Text;
using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Tests.Fakes;

// An in-memory file system with POSIX-style paths ("\" from Path.Combine on Windows becomes "/").
public sealed class FakeFileSystem : IFileSystem
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _dirs = new(StringComparer.Ordinal) { "/" };
    private readonly HashSet<string> _links = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _times = new(StringComparer.Ordinal);

    public long FreeBytes { get; set; } = 100L * 1024 * 1024 * 1024;
    public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;
    // Called after every write with the normalised path and the content (e.g. to validate every status file).
    public Action<string, byte[]>? OnWrite { get; set; }
    // Lets a read or a move fail (path -> exception, or null to go ahead), e.g. a file of another user.
    public Func<string, Exception?>? OnRead { get; set; }
    public Func<string, Exception?>? OnMove { get; set; }

    public static string N(string path)
    {
        var p = path.Replace('\\', '/');
        while (p.Length > 1 && p.EndsWith('/')) p = p[..^1];
        return p;
    }

    private static string Parent(string p) => p.LastIndexOf('/') is var i and > 0 ? p[..i] : "/";

    private void EnsureDirs(string dir)
    {
        while (dir.Length > 0 && _dirs.Add(dir)) dir = Parent(dir);
    }

    // Test helpers.
    public void Put(string path, string text) => Put(path, Encoding.UTF8.GetBytes(text));
    public void Put(string path, byte[] bytes)
    {
        var p = N(path);
        EnsureDirs(Parent(p));
        _files[p] = bytes;
        _times[p] = Now();
        OnWrite?.Invoke(p, bytes);
    }
    public void PutLink(string path)
    {
        var p = N(path);
        EnsureDirs(Parent(p));
        _links.Add(p);
        _files[p] = Encoding.UTF8.GetBytes("{}");
    }
    // A symbolic link to a folder elsewhere (e.g. one planted in /update): the fake writes nothing through it, the tests
    // assert that the updater does not even try.
    public void PutDirectoryLink(string path)
    {
        var p = N(path);
        EnsureDirs(p);
        _links.Add(p);
    }
    public string? Text(string path) => _files.TryGetValue(N(path), out var b) ? Encoding.UTF8.GetString(b) : null;
    public IEnumerable<string> AllFiles => _files.Keys;
    public void SetTime(string path, DateTime t) => _times[N(path)] = t;

    public bool FileExists(string path) => _files.ContainsKey(N(path));
    public bool DirectoryExists(string path) => _dirs.Contains(N(path));
    public bool IsSymlink(string path) => _links.Contains(N(path));

    public byte[] ReadAllBytes(string path, int maxBytes)
    {
        var p = N(path);
        if (OnRead?.Invoke(p) is { } readError) throw readError;
        if (_links.Contains(p)) throw new SymlinkRefusedException(p);
        if (!_files.TryGetValue(p, out var b)) throw new FileNotFoundException(p);
        if (b.Length > maxBytes) throw new FileTooLargeException(p);
        return b.ToArray();
    }

    public string? ReadAllTextOrNull(string path, int maxBytes) =>
        FileExists(path) ? Encoding.UTF8.GetString(ReadAllBytes(path, maxBytes)) : null;

    public void WriteAtomic(string path, byte[] content)
    {
        var p = N(path);
        if (!_dirs.Contains(Parent(p))) throw new DirectoryNotFoundException(Parent(p));
        _links.Remove(p);
        Put(p, content);
    }

    public bool TryCreateNew(string path, byte[] content)
    {
        if (FileExists(path)) return false;
        WriteAtomic(path, content);
        return true;
    }

    public void AppendText(string path, string text)
    {
        var p = N(path);
        if (_links.Contains(p)) throw new SymlinkRefusedException(p);
        if (!_dirs.Contains(Parent(p))) throw new DirectoryNotFoundException(Parent(p));
        var old = _files.TryGetValue(p, out var b) ? b : [];
        Put(p, [.. old, .. Encoding.UTF8.GetBytes(text)]);
    }

    public void Move(string source, string destination)
    {
        var s = N(source);
        var d = N(destination);
        if (OnMove?.Invoke(s) is { } moveError) throw moveError;
        if (!_files.TryGetValue(s, out var b)) throw new FileNotFoundException(s);
        if (_files.ContainsKey(d)) throw new IOException("exists: " + d);
        _files.Remove(s);
        _files[d] = b;
        _times[d] = _times.GetValueOrDefault(s, Now());
        if (_links.Remove(s)) _links.Add(d);
    }

    public void DeleteFile(string path)
    {
        var p = N(path);
        _files.Remove(p);
        _links.Remove(p);
    }

    public void DeleteDirectory(string path)
    {
        var p = N(path);
        // Like LocalFileSystem: a link is removed itself, never the content of its target.
        if (_links.Remove(p)) { _dirs.Remove(p); _files.Remove(p); return; }
        foreach (var f in _files.Keys.Where(k => k.StartsWith(p + "/", StringComparison.Ordinal)).ToList()) _files.Remove(f);
        foreach (var d in _dirs.Where(k => k == p || k.StartsWith(p + "/", StringComparison.Ordinal)).ToList()) _dirs.Remove(d);
    }

    public void CreateDirectory(string path) => EnsureDirs(N(path));

    public IReadOnlyList<string> ListDirectories(string path)
    {
        var p = N(path);
        return _dirs.Where(d => Parent(d) == p && d != p).OrderBy(d => d, StringComparer.Ordinal).ToList();
    }

    public IReadOnlyList<string> ListFiles(string path)
    {
        var p = N(path);
        return _files.Keys.Where(f => Parent(f) == p).OrderBy(f => f, StringComparer.Ordinal).ToList();
    }

    public DateTime LastWriteUtc(string path) => _times.GetValueOrDefault(N(path), Now());
    // Set to make the measurement fail (a path the OS cannot report on).
    public Exception? AvailableBytesFailure { get; set; }
    public long AvailableBytes(string path) => AvailableBytesFailure is { } failure ? throw failure : FreeBytes;
    public string Sha256Hex(string path) => Convert.ToHexStringLower(SHA256.HashData(ReadAllBytes(path, int.MaxValue)));
}
