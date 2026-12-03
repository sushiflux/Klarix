using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Klarix.Updater.Database;

// The command "db <verb> [args]" of the updater program, run by the helper container that SqliteFileStore starts:
//
//   db inspect                      sizes of klarix.db and -wal, free space in /data and /backups, leftovers
//   db fingerprint                  migration ids and schema hash of klarix.db
//   db backup <file>                SQLite backup of klarix.db to /backups/<file>.tmp
//   db verify <file>                checks <file>.tmp against klarix.db, renames it to <file>, writes <file>.sha256
//   db restore <file> <stamp>       /backups/<file> back as klarix.db, the current state as klarix.db.failed-<stamp>
//   db seal <file>                  checksum for a verified <file> without one, or <file>.unverified
//   db prune-failed                 deletes klarix.db.failed-* and klarix.db.rollback.tmp
//
// The answer is ONE line of JSON on stdout: the result, or {"error": "<reason>", "detail": "<text>"} with exit code 1 (exit
// code 2: wrong arguments). The updater reads only that line; nothing here is a sentence for users.
public static class DataCommand
{
    public const int Failed = 1;
    public const int Usage = 2;

    public static int Run(IReadOnlyList<string> args, SqliteFiles files, TextWriter stdout)
    {
        // SQLitePCLRaw 3 is set up explicitly: no reflection, so the call survives trimming.
        SQLitePCL.Batteries_V2.Init();
        var verb = args.Count > 0 ? args[0] : "";
        try
        {
            switch (verb)
            {
                case "inspect" when args.Count == 1:
                {
                    var i = files.Inspect();
                    Write(stdout, w =>
                    {
                        w.WriteBoolean("databaseExists", i.DatabaseExists);
                        w.WriteNumber("databaseBytes", i.DatabaseBytes);
                        w.WriteNumber("walBytes", i.WalBytes);
                        if (i.DataFreeBytes is { } df) w.WriteNumber("dataFreeBytes", df); else w.WriteString("dataFreeError", i.DataFreeError);
                        if (i.BackupsFreeBytes is { } bf) w.WriteNumber("backupsFreeBytes", bf); else w.WriteString("backupsFreeError", i.BackupsFreeError);
                        Strings(w, "leftovers", i.Leftovers);
                    });
                    return 0;
                }
                case "fingerprint" when args.Count == 1:
                {
                    var f = files.Fingerprint();
                    Write(stdout, w =>
                    {
                        Strings(w, "migrations", f.Migrations);
                        w.WriteString("schemaHash", f.SchemaHash);
                    });
                    return 0;
                }
                case "backup" when args.Count == 2:
                {
                    var bytes = files.Backup(args[1]);
                    Write(stdout, w => w.WriteNumber("bytes", bytes));
                    return 0;
                }
                case "verify" when args.Count == 2:
                {
                    var c = files.Verify(args[1]);
                    Write(stdout, w =>
                    {
                        w.WriteNumber("tables", c.Tables);
                        w.WriteNumber("rows", c.Rows);
                        w.WriteNumber("migrations", c.Migrations);
                        w.WriteString("sha256", c.Sha256);
                    });
                    return 0;
                }
                case "restore" when args.Count == 3:
                {
                    var r = files.Restore(args[1], args[2]);
                    Write(stdout, w =>
                    {
                        w.WriteBoolean("alreadyDone", r.AlreadyDone);
                        if (r.ArchivedAs is { } a) w.WriteString("archivedAs", a);
                    });
                    return 0;
                }
                case "seal" when args.Count == 2:
                {
                    var s = files.Seal(args[1]);
                    Write(stdout, w =>
                    {
                        w.WriteBoolean("sealed", s.Sealed);
                        if (s.Sha256 is { } sha) w.WriteString("sha256", sha);
                    });
                    return 0;
                }
                case "prune-failed" when args.Count == 1:
                {
                    var removed = files.PruneFailed();
                    Write(stdout, w => Strings(w, "removed", removed));
                    return 0;
                }
                default:
                    return Error(stdout, "bad_arguments", "Usage: db inspect | fingerprint | backup <file> | verify <file> | restore <file> <stamp> | seal <file> | prune-failed", Usage);
            }
        }
        catch (DatabaseException ex) { return Error(stdout, ex.Reason, ex.Detail ?? ex.Message); }
        catch (SqliteException ex)
        {
            var reason = ex.SqliteErrorCode switch
            {
                13 => "disk_full",              // SQLITE_FULL
                11 or 26 => "corrupt",          // SQLITE_CORRUPT, SQLITE_NOTADB
                5 or 6 => "busy",               // SQLITE_BUSY, SQLITE_LOCKED
                _ => "sqlite_" + ex.SqliteErrorCode.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
            return Error(stdout, reason, "SQLite: " + ex.Message);
        }
        catch (UnauthorizedAccessException ex) { return Error(stdout, "access_denied", ex.Message); }
        catch (IOException ex) { return Error(stdout, "io_error", ex.GetType().Name + ": " + ex.Message); }
    }

    private static int Error(TextWriter stdout, string reason, string detail, int exitCode = Failed)
    {
        Write(stdout, w =>
        {
            w.WriteString("error", reason);
            w.WriteString("detail", detail);
        });
        return exitCode;
    }

    private static void Strings(Utf8JsonWriter w, string name, IReadOnlyList<string> values)
    {
        w.WriteStartArray(name);
        foreach (var v in values) w.WriteStringValue(v);
        w.WriteEndArray();
    }

    // One object on one line (Utf8JsonWriter: no reflection, nothing for the trimmer to lose).
    private static void Write(TextWriter stdout, Action<Utf8JsonWriter> members)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
        {
            w.WriteStartObject();
            members(w);
            w.WriteEndObject();
        }
        stdout.WriteLine(Encoding.UTF8.GetString(buffer.ToArray()));
        stdout.Flush();
    }
}
