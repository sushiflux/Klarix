using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Database;

namespace Klarix.Updater.Run;

// What an updater that was killed during "backup" or "backup_verify" leaves in the backup folder, cleaned up when
// the interrupted run is recovered. The run's own files are named by its rollback record (the backup file name
// is unique: versions plus the second the run made it), nothing else is looked at:
//
//   <name>.tmp                         the dump while it is written and checked: never complete, removed.
//   .<name>.sha256.<12 hex>.tmp        the hidden temp file of the atomic write of the checksum: removed.
//   <name> without <name>.sha256       the dump was moved to its final name AFTER every check of the verification
//                                      passed (restored copy, row counts, migrations); only the checksum is missing.
//                                      If its table of contents still reads, the checksum is added (the file is then
//                                      what it would have been); if not, it is renamed to <name>.unverified, so it
//                                      never looks like a verified backup (Retention prunes that name like the others).
//   <name> with <name>.sha256          verified: never touched.
public sealed partial class BackupRepair(UpdaterServices s)
{
    public const string UnverifiedSuffix = ".unverified";

    public async Task RunAsync(RollbackState r, CancellationToken ct = default)
    {
        if (r.BackupFile is not { } name || !RollbackStore.IsBackupFileName(name)) return;
        var dir = s.Options.BackupDir;
        var final = Path.Combine(dir, name);
        var checksum = final + ".sha256";
        try
        {
            if (s.Fs.FileExists(final + ".tmp"))
            {
                s.Fs.DeleteFile(final + ".tmp");
                s.Log.Info($"Unvollständige Sicherung {name}.tmp des unterbrochenen Laufs entfernt.");
            }

            var hidden = new Regex(@"\A\." + Regex.Escape(name) + @"\.sha256\.[0-9a-f]{12}\.tmp\z", RegexOptions.CultureInvariant);
            foreach (var file in s.Fs.ListFiles(dir).Where(f => hidden.IsMatch(Path.GetFileName(f))))
            {
                s.Fs.DeleteFile(file);
                s.Log.Info($"Halbfertige Prüfsummen-Datei {Path.GetFileName(file)} des unterbrochenen Laufs entfernt.");
            }

            if (!s.Fs.FileExists(final) || s.Fs.FileExists(checksum)) return;

            if (await IsReadableAsync(final, ct).ConfigureAwait(false))
            {
                var sha = s.Fs.Sha256Hex(final);
                s.Fs.WriteAtomic(checksum, Encoding.UTF8.GetBytes(sha + "  " + name + "\n"));
                s.Log.Info($"Die Sicherung {name} war vor der Unterbrechung geprüft und abgelegt; ihre Prüfsumme fehlte und wurde nachgetragen (SHA-256 {sha}).");
            }
            else
            {
                s.Fs.Move(final, final + UnverifiedSuffix);
                s.Log.Warn($"Die Sicherung {name} ist nicht vollständig lesbar und hat keine Prüfsumme; sie wurde in {name}{UnverifiedSuffix} umbenannt und gilt nicht als geprüft.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            s.Log.Warn($"Aufräumen der Sicherung {name} des unterbrochenen Laufs nicht vollständig: {ex.Message}");
        }
    }

    private async Task<bool> IsReadableAsync(string file, CancellationToken ct)
    {
        try { return await s.Database.ListDumpAsync(file, ct).ConfigureAwait(false) > 0; }
        catch (DatabaseException) { return false; }
    }
}
