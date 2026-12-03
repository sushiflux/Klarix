using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Database;

namespace Klarix.Updater.Run;

// What an updater that was killed during "backup" or "backup_verify" leaves in the backup folder, cleaned up when
// the interrupted run is recovered. The run's own files are named by its rollback record (the backup file name
// is unique: versions plus the second the run made it), nothing else is looked at:
//
//   <name>.tmp                         the copy while it is written and checked: never complete, removed.
//   .<name>.sha256.<12 hex>.tmp        the hidden temp file of the atomic write of the checksum: removed.
//   <name> without <name>.sha256       the copy was moved to its final name AFTER every check of the verification
//                                      passed (integrity, foreign keys, migrations, rows per table); only the checksum
//                                      is missing. The helper container seals it ("db seal"): still intact, the checksum
//                                      is added (the file is then what it would have been); if not, it is renamed to
//                                      <name>.unverified, so it never looks like a verified backup (Retention prunes
//                                      that name like the others).
//   <name> with <name>.sha256          verified: never touched.
public sealed class BackupRepair(UpdaterServices s)
{
    public const string UnverifiedSuffix = SqliteFiles.UnverifiedSuffix;

    public async Task RunAsync(RollbackState r, CancellationToken ct = default)
    {
        if (r.BackupFile is not { } name || !BackupNames.IsCurrent(name)) return;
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
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            s.Log.Warn($"Aufräumen der Sicherung {name} des unterbrochenen Laufs nicht vollständig: {ex.Message}");
            return;
        }

        try
        {
            var sealedOutcome = await s.Data.SealAsync(r.DataTarget(), name, ct).ConfigureAwait(false);
            if (sealedOutcome.Sealed)
                s.Log.Info($"Die Sicherung {name} war vor der Unterbrechung geprüft und abgelegt; ihre Prüfsumme fehlte und wurde nachgetragen (SHA-256 {sealedOutcome.Sha256}).");
            else
                s.Log.Warn($"Die Sicherung {name} ist nicht vollständig lesbar und hat keine Prüfsumme; sie wurde in {name}{UnverifiedSuffix} umbenannt und gilt nicht als geprüft.");
        }
        catch (DatabaseException ex)
        {
            // Left as it is: without a checksum it is never restored (the restore requires one), and the retention removes it.
            s.Log.Warn($"Die Sicherung {name} hat keine Prüfsumme und konnte nicht nachgeprüft werden ({ex.Reason}); sie gilt nicht als geprüft.");
        }
    }
}
