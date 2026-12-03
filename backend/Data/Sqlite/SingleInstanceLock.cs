namespace Klarix.Api.Data.Sqlite;

// One Klarix process per data folder (the app, and the commands restore and import). The lock file stays open without sharing
// for the whole lifetime of the process: on Linux .NET takes an exclusive flock on it, on Windows the sharing mode does the
// same. That also works between two containers that mount the same host folder. The file's content is irrelevant; it is never
// deleted, because deleting it would let a second process take a new lock while the first still holds the old one.
public sealed class SingleInstanceLock(DatabaseLocation location) : IDisposable
{
    private readonly Lock _gate = new();
    private FileStream? _stream;

    public string Path => location.LockPath;

    public bool IsHeld
    {
        get { lock (_gate) return _stream is not null; }
    }

    /// <summary>
    /// Takes the lock; false when another process (or another holder in this process) has it. Other failures (no permission,
    /// missing folder) throw, so they are not mistaken for "Klarix runs twice".
    /// </summary>
    public bool TryAcquire()
    {
        lock (_gate)
        {
            if (_stream is not null) return true;
            Directory.CreateDirectory(location.DataRoot);
            var options = new FileStreamOptions
            {
                Mode = FileMode.OpenOrCreate,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
            };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            try
            {
                _stream = new FileStream(location.LockPath, options);
                return true;
            }
            catch (IOException) when (File.Exists(location.LockPath))
            {
                // Sharing violation (Windows) or a held flock (Linux): somebody else has it.
                return false;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _stream?.Dispose();
            _stream = null;
        }
    }
}
