using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Database;

// IDatabase over the PostgreSQL client tools (psql, pg_dump, pg_restore) of the image. The connection
// comes only from the PG* environment of the child (PGHOST, PGUSER, PGPASSWORD ...): the password is never
// an argument, so it never shows in a process list, a log line or an error detail. Database names are
// validated identifiers (UpdaterOptions.DatabaseNamePattern) and are quoted anyway.
public sealed partial class PgTools(IProcessRunner runner, IReadOnlyDictionary<string, string> environment, string maintenanceDatabase,
    string toolDirectory = "/usr/local/bin") : IDatabase
{
    private const string Separator = "\u001f";
    private static readonly TimeSpan Query = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Long = TimeSpan.FromHours(2);
    private const int MaxSchemaChars = 64 * 1024 * 1024;

    private string Tool(string name) => toolDirectory.TrimEnd('/') + "/" + name;

    private async Task<ProcessResult> RunTool(string tool, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct, int maxOutput = 4 * 1024 * 1024)
    {
        var r = await runner.RunAsync(new ProcessSpec(Tool(tool), args, environment, timeout, maxOutput), ct).ConfigureAwait(false);
        if (!r.Ok)
            throw new DatabaseException(r.TimedOut ? tool + "_timeout" : tool + "_exit_" + r.ExitCode.ToString(CultureInfo.InvariantCulture), r.Stderr);
        return r;
    }

    // psql with no startup file, no password prompt, unaligned tuples only, stop at the first error.
    private Task<ProcessResult> Psql(string database, IEnumerable<string> commands, CancellationToken ct, TimeSpan? timeout = null)
    {
        var args = new List<string> { "-X", "--no-password", "--quiet", "--no-align", "--tuples-only", "--field-separator", Separator,
            "--set", "ON_ERROR_STOP=1", "--dbname", database };
        foreach (var c in commands) { args.Add("--command"); args.Add(c); }
        return RunTool("psql", args, timeout ?? Query, ct);
    }

    private static List<string> Lines(string output) =>
        output.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();

    public static string Ident(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    public static string Literal(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    [GeneratedRegex(@"\)\s+([0-9]+)", RegexOptions.CultureInvariant)]
    private static partial Regex ToolVersion();

    public async Task<DatabaseInfo> InspectAsync(string database, CancellationToken ct = default)
    {
        var r = await Psql(database, [
            "SELECT current_setting('server_version_num'), " +
            "COALESCE((SELECT rolcreatedb OR rolsuper FROM pg_roles WHERE rolname = current_user), false), " +
            "current_user, pg_database_size(current_database())"], ct).ConfigureAwait(false);
        var fields = Lines(r.Stdout).FirstOrDefault()?.Split(Separator) ?? [];
        if (fields.Length != 4 || !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var num) ||
            !long.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var size))
            throw new DatabaseException("unexpected_answer");

        var v = await RunTool("pg_dump", ["--version"], Query, ct).ConfigureAwait(false);
        if (ToolVersion().Match(v.Stdout) is not { Success: true } m || !int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var client))
            throw new DatabaseException("pg_dump_version_unknown", v.Stdout);

        return new DatabaseInfo(num / 10000, client, fields[1] == "t", fields[2], size);
    }

    public async Task<Fingerprint> FingerprintAsync(string database, CancellationToken ct = default)
    {
        var exists = await Psql(database, ["SELECT to_regclass('public.\"__EFMigrationsHistory\"') IS NOT NULL"], ct).ConfigureAwait(false);
        IReadOnlyList<string> migrations = [];
        if (Lines(exists.Stdout).FirstOrDefault() == "t")
        {
            var list = await Psql(database, ["SELECT \"MigrationId\" FROM public.\"__EFMigrationsHistory\" ORDER BY \"MigrationId\""], ct).ConfigureAwait(false);
            migrations = Lines(list.Stdout);
        }

        var schema = await RunTool("pg_dump", ["--schema-only", "--no-owner", "--no-privileges", "--dbname", database], Long, ct, MaxSchemaChars)
            .ConfigureAwait(false);
        if (schema.Stdout.Length >= MaxSchemaChars) throw new DatabaseException("schema_too_large");
        return new Fingerprint(migrations, SchemaHash(schema.Stdout));
    }

    // SHA-256 of a schema-only dump without the \restrict / \unrestrict lines, whose key pg_dump picks at
    // random for every run (scripts/backup/postgres-backup.sh documents them).
    public static string SchemaHash(string schemaDump)
    {
        var kept = schemaDump.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Where(l => !l.StartsWith("\\restrict", StringComparison.Ordinal) && !l.StartsWith("\\unrestrict", StringComparison.Ordinal));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', kept))));
    }

    public Task DumpAsync(string database, string file, CancellationToken ct = default) =>
        RunTool("pg_dump", ["--format=custom", "--no-owner", "--file", file, "--dbname", database], Long, ct);

    public async Task<int> ListDumpAsync(string file, CancellationToken ct = default)
    {
        var r = await RunTool("pg_restore", ["--list", "--", file], Long, ct, 64 * 1024 * 1024).ConfigureAwait(false);
        return Lines(r.Stdout).Count(l => !l.StartsWith(';'));
    }

    public async Task<bool> ExistsAsync(string database, CancellationToken ct = default) =>
        (await ListDatabasesAsync(ct).ConfigureAwait(false)).Contains(database, StringComparer.Ordinal);

    public async Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken ct = default)
    {
        var r = await Psql(maintenanceDatabase, ["SELECT datname FROM pg_database ORDER BY datname"], ct).ConfigureAwait(false);
        return Lines(r.Stdout);
    }

    public Task DropAsync(string database, CancellationToken ct = default) =>
        Psql(maintenanceDatabase, [$"DROP DATABASE IF EXISTS {Ident(database)} WITH (FORCE)"], ct);

    public async Task CreateLikeAsync(string database, string like, CancellationToken ct = default)
    {
        var r = await Psql(maintenanceDatabase, [
            "SELECT pg_encoding_to_char(encoding), datlocprovider, datcollate, datctype, COALESCE(datlocale, '') " +
            $"FROM pg_database WHERE datname = {Literal(like)}"], ct).ConfigureAwait(false);
        var f = Lines(r.Stdout).FirstOrDefault()?.Split(Separator);
        if (f is not { Length: 5 }) throw new DatabaseException("source_database_missing");

        var sql = new StringBuilder($"CREATE DATABASE {Ident(database)} WITH TEMPLATE template0 ENCODING {Literal(f[0])} ");
        sql.Append(f[1] switch
        {
            "i" => $"LOCALE_PROVIDER icu ICU_LOCALE {Literal(f[4])} ",
            "b" => $"LOCALE_PROVIDER builtin BUILTIN_LOCALE {Literal(f[4])} ",
            _ => "LOCALE_PROVIDER libc ",
        });
        sql.Append($"LC_COLLATE {Literal(f[2])} LC_CTYPE {Literal(f[3])}");
        await Psql(maintenanceDatabase, [sql.ToString()], ct).ConfigureAwait(false);
    }

    public Task RestoreAsync(string file, string database, CancellationToken ct = default) =>
        RunTool("pg_restore", ["--single-transaction", "--exit-on-error", "--no-owner", "--dbname", database, "--", file], Long, ct);

    // One query for all tables: query_to_xml runs a count(*) per table inside the server.
    public async Task<IReadOnlyDictionary<string, long>> RowCountsAsync(string database, CancellationToken ct = default)
    {
        const string sql =
            "SELECT format('%s.%s', table_schema, table_name), " +
            "(xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I.%I', table_schema, table_name), false, true, '')))[1]::text " +
            "FROM information_schema.tables WHERE table_type = 'BASE TABLE' " +
            "AND table_schema NOT IN ('pg_catalog', 'information_schema') ORDER BY 1";
        var r = await Psql(database, [sql], ct, TimeSpan.FromMinutes(30)).ConfigureAwait(false);
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var line in Lines(r.Stdout))
        {
            var f = line.Split(Separator);
            if (f.Length != 2 || !long.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                throw new DatabaseException("unexpected_answer");
            counts[f[0]] = n;
        }
        return counts;
    }

    // Idempotent, so a retry (or the recovery after a crash in the middle) completes a half-done swap.
    public async Task SwapAsync(string database, string replacement, string archiveAs, CancellationToken ct = default)
    {
        var names = await ListDatabasesAsync(ct).ConfigureAwait(false);
        var hasDb = names.Contains(database, StringComparer.Ordinal);
        var hasReplacement = names.Contains(replacement, StringComparer.Ordinal);
        var hasArchive = names.Contains(archiveAs, StringComparer.Ordinal);
        if (hasDb && !hasReplacement && hasArchive) return;   // already swapped
        if (!hasReplacement) throw new DatabaseException("replacement_missing");

        var commands = new List<string>
        {
            "SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity " +
            $"WHERE datname IN ({Literal(database)}, {Literal(replacement)}) AND pid <> pg_backend_pid()",
        };
        if (hasDb)
        {
            if (hasArchive) throw new DatabaseException("archive_exists");
            commands.Add($"ALTER DATABASE {Ident(database)} RENAME TO {Ident(archiveAs)}");
        }
        commands.Add($"ALTER DATABASE {Ident(replacement)} RENAME TO {Ident(database)}");
        await Psql(maintenanceDatabase, commands, ct).ConfigureAwait(false);
    }
}
