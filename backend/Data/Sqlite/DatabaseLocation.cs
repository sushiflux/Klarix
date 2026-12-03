namespace Klarix.Api.Data.Sqlite;

// Where the database and everything around it lives. One fixed file name in the data folder (no path switch of its own): the
// data folder is the one thing an operator backs up, and the database belongs together with the keys next to it.
public sealed class DatabaseLocation
{
    public const string FileName = "klarix.db";
    public const string MarkerFileName = "klarix-database.json";
    public const string LockFileName = "klarix.lock";
    public const string BackupPathVariable = "BACKUP_PATH";
    public const string BackupFolderName = "backups";

    public DatabaseLocation(string dataRoot, string? backupRoot = null)
    {
        DataRoot = Path.GetFullPath(dataRoot);
        FilePath = Path.Combine(DataRoot, FileName);
        MarkerPath = Path.Combine(DataRoot, MarkerFileName);
        LockPath = Path.Combine(DataRoot, LockFileName);
        BackupRoot = Path.GetFullPath(string.IsNullOrWhiteSpace(backupRoot) ? Path.Combine(DataRoot, BackupFolderName) : backupRoot.Trim());
    }

    public string DataRoot { get; }
    public string FilePath { get; }
    public string MarkerPath { get; }
    public string LockPath { get; }
    public string BackupRoot { get; }

    // SQLite's companion files of the database in WAL mode. They belong to the file: moved, deleted or restored only together.
    public string WalPath => FilePath + "-wal";
    public string ShmPath => FilePath + "-shm";

    // The move from PostgreSQL writes into ImportTempPath and renames to ImportReadyPath once everything is verified; the next
    // step renames that to FilePath (see DatabaseStartup, rows R1 and R2).
    public string ImportTempPath => FilePath + ".import.tmp";
    public string ImportReadyPath => FilePath + ".import.ready";

    // The data folder as the app has always resolved it: DATA_PATH, else ".data" next to the content root in Development and
    // "/data" (the image's volume) everywhere else.
    public static string ResolveDataRoot(IConfiguration configuration, IHostEnvironment environment) =>
        configuration["DATA_PATH"] is { Length: > 0 } configured
            ? configured
            : environment.IsDevelopment()
                ? Path.Combine(environment.ContentRootPath, ".data")
                : "/data";

    public static DatabaseLocation FromConfiguration(string dataRoot, IConfiguration configuration) =>
        new(dataRoot, configuration[BackupPathVariable]);
}
