using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Klarix.Updater.Database;

// How the helper container reaches the data: the updater's own image (the program inside knows the "db" verbs), the user of
// the app (files in the data folder keep their owner), and the two --mount values: the app's data folder at /data and the
// updater's backup folder at /backups. Built in the pre-flight from "docker inspect" (DataMounts) and kept in the rollback
// record, so the recovery reaches the same folders even when the app container is gone.
public sealed record DataStoreTarget(string Project, string Image, string User, string DataMount, string BackupsMount);

// What "db inspect" reports. Free space is null when it could not be measured; the reason is next to it.
public sealed record DataFileInfo(
    bool DatabaseExists,
    long DatabaseBytes,
    long WalBytes,
    long? DataFreeBytes,
    string? DataFreeError,
    long? BackupsFreeBytes,
    string? BackupsFreeError,
    // Leftovers of earlier rollbacks in the data folder: klarix.db.failed-<stamp> groups and klarix.db.rollback.tmp.
    IReadOnlyList<string> Leftovers);

// What a database looks like for "did the update change it": (a) the ordered EF migration ids, (b) the SHA-256 over the
// schema entries of sqlite_schema ("type|name|tbl_name|sql", SQLite's own entries left out, sorted).
public sealed record Fingerprint(IReadOnlyList<string> Migrations, string SchemaHash);

// The result of a verified backup: what the copy holds (equal to the source) and the checksum of the final file.
public sealed record BackupCheck(int Tables, long Rows, int Migrations, string Sha256);

// AlreadyDone: the data folder already held the restored state (a repeated call). ArchivedAs: the name the state before the
// restore was moved to (klarix.db.failed-<stamp>), null when there was nothing to move.
public sealed record RestoreOutcome(bool AlreadyDone, string? ArchivedAs);

// Sealed: the backup was readable and got its checksum. False: it was renamed to <name>.unverified.
public sealed record SealOutcome(bool Sealed, string? Sha256);

// A "db" verb or the helper container failed. Reason is a short token for the error params ("data_file_missing",
// "row_counts", "helper_exit_125"); Detail is technical text for the log and the admins.
public sealed class DatabaseException(string reason, string? detail = null) : Exception($"database: {reason}")
{
    public string Reason { get; } = reason;
    public string? Detail { get; } = detail;
}

// Everything the updater does with the app's SQLite file. The updater does not have the app's data folder mounted (existing
// compose files must keep working), so every call runs in a helper container of its own image (SqliteFileStore); the tests
// use a fake.
public interface IDataStore
{
    // Sizes of klarix.db and its -wal, free space in /data and /backups, leftovers. Read-only, also while the app runs.
    Task<DataFileInfo> InspectAsync(DataStoreTarget target, CancellationToken ct = default);

    // Migrations and schema of klarix.db (the app must be stopped).
    Task<Fingerprint> FingerprintAsync(DataStoreTarget target, CancellationToken ct = default);

    // A copy of klarix.db through SQLite's backup function to /backups/<file>.tmp, flushed to disk (the app must be stopped).
    Task BackupAsync(DataStoreTarget target, string file, CancellationToken ct = default);

    // Checks /backups/<file>.tmp (integrity_check, foreign_key_check, migrations and rows per table equal to klarix.db), then
    // renames it to <file> and writes <file>.sha256.
    Task<BackupCheck> VerifyAsync(DataStoreTarget target, string file, CancellationToken ct = default);

    // Puts /backups/<file> back as klarix.db; the current klarix.db (with -wal, -shm) becomes klarix.db.failed-<stamp>.
    // Safe to repeat at any point: a call after a finished restore changes nothing.
    Task<RestoreOutcome> RestoreAsync(DataStoreTarget target, string file, string stamp, CancellationToken ct = default);

    // A backup that has its final name but no checksum (the updater stopped in between): checksum when it is readable,
    // otherwise renamed to <file>.unverified.
    Task<SealOutcome> SealAsync(DataStoreTarget target, string file, CancellationToken ct = default);

    // Deletes the klarix.db.failed-* groups of earlier rollbacks and a left-over klarix.db.rollback.tmp. Never klarix.db.
    Task<IReadOnlyList<string>> PruneFailedAsync(DataStoreTarget target, CancellationToken ct = default);

    // A helper container that a stopped updater left running finishes first (or is removed after the longest time a verb
    // may take), so the recovery judges a state that nobody changes any more.
    Task SettleLeftoverHelperAsync(string project, CancellationToken ct = default);
}
