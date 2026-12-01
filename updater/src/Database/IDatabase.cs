using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Klarix.Updater.Database;

public sealed record DatabaseInfo(int ServerMajor, int ClientMajor, bool CanCreateDatabases, string Role, long SizeBytes);

// What a database looks like for "did the update change it": (a) the ordered EF migration ids, (b) the
// SHA-256 of its schema-only dump (without pg_dump's random \restrict lines).
public sealed record Fingerprint(IReadOnlyList<string> Migrations, string SchemaHash);

// A database tool failed. Reason is a short token for the error params; Detail is the tool's stderr.
public sealed class DatabaseException(string reason, string? detail = null) : Exception($"database: {reason}")
{
    public string Reason { get; } = reason;
    public string? Detail { get; } = detail;
}

public interface IDatabase
{
    Task<DatabaseInfo> InspectAsync(string database, CancellationToken ct = default);
    Task<Fingerprint> FingerprintAsync(string database, CancellationToken ct = default);
    Task DumpAsync(string database, string file, CancellationToken ct = default);
    // pg_restore --list: the number of entries in the dump's table of contents.
    Task<int> ListDumpAsync(string file, CancellationToken ct = default);
    Task<bool> ExistsAsync(string database, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken ct = default);
    Task DropAsync(string database, CancellationToken ct = default);
    // Creates an empty database with the encoding and locale of another one (from template0).
    Task CreateLikeAsync(string database, string like, CancellationToken ct = default);
    Task RestoreAsync(string file, string database, CancellationToken ct = default);
    // Exact row count per table ("schema.table" -> rows).
    Task<IReadOnlyDictionary<string, long>> RowCountsAsync(string database, CancellationToken ct = default);
    // Ends every session on both databases, renames `database` to `archiveAs`, then `replacement` to `database`.
    Task SwapAsync(string database, string replacement, string archiveAs, CancellationToken ct = default);
}
