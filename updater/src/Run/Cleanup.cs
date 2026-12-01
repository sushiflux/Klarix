using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;

namespace Klarix.Updater.Run;

// Step 9 after a successful update. Every part is best effort: the new version runs and is
// healthy, so a failed cleanup is a warning in the log, never a failed update.
public sealed class Cleanup(UpdaterServices s)
{
    public async Task RunAsync(RollbackState r, CancellationToken ct = default)
    {
        var o = s.Options;
        r = r with { Phase = RollbackPhases.Cleanup };
        RollbackStore.Write(s.Fs, o, r);

        await Try("Image-Prüfung", async () =>
        {
            var ids = await s.Docker.FindContainersAsync(r.Project, r.AppService, ct).ConfigureAwait(false);
            var app = ids.Count == 1 ? await s.Docker.InspectContainerAsync(ids[0], ct).ConfigureAwait(false) : null;
            if (app?.ImageId != r.NewImageId) s.Log.Warn($"Der App-Container läuft mit {app?.ImageId ?? "-"} statt {r.NewImageId}.");
        }).ConfigureAwait(false);

        await Try("Kopie löschen", async () =>
        {
            await s.Database.DropAsync(r.RollbackDatabase, ct).ConfigureAwait(false);
            s.Log.Info($"Rücksicherungskopie {r.RollbackDatabase} gelöscht.");
        }).ConfigureAwait(false);

        // Databases of earlier failed versions are kept for diagnosis until the next successful update.
        await Try("alte Fehlstände löschen", async () =>
        {
            var pattern = new Regex(@"\A" + Regex.Escape(r.Database) + @"_failed_[0-9]{14}\z", RegexOptions.CultureInvariant);
            foreach (var name in (await s.Database.ListDatabasesAsync(ct).ConfigureAwait(false)).Where(n => pattern.IsMatch(n)))
            {
                await s.Database.DropAsync(name, ct).ConfigureAwait(false);
                s.Log.Info($"Datenbank {name} einer früher fehlgeschlagenen Version gelöscht.");
            }
        }).ConfigureAwait(false);

        await Try("altes Image entfernen", async () =>
        {
            // Removing the rollback tag already deletes the image when it was its last tag and no container uses it
            // (docker image rm of a tag), so the removal by ID below then fails with "no such image": what the log says
            // comes from whether the image still exists afterwards, not from that call.
            try { await s.Docker.RemoveImageAsync(r.ImageRepository + ":" + ComposeResolver.RollbackTag, ct).ConfigureAwait(false); }
            catch (DockerException ex) { s.Log.Info($"Tag {r.ImageRepository}:{ComposeResolver.RollbackTag} nicht entfernt ({ex.Reason})."); }
            if (await s.Docker.InspectImageAsync(r.OldImageId, ct).ConfigureAwait(false) is not null)
            {
                // Removing by ID only succeeds when no container uses it and no other tag names it; both are fine to keep.
                try { await s.Docker.RemoveImageAsync(r.OldImageId, ct).ConfigureAwait(false); }
                catch (DockerException) { }
            }
            s.Log.Info(await s.Docker.InspectImageAsync(r.OldImageId, ct).ConfigureAwait(false) is null
                ? $"Altes Image {r.OldImageId} entfernt."
                : $"Altes Image {r.OldImageId} bleibt (noch benutzt oder weiter getaggt).");
        }).ConfigureAwait(false);

        await Try("Sicherungen aufräumen", () => { new Retention(s).PruneDumps(r.RunId); return Task.CompletedTask; }).ConfigureAwait(false);
    }

    private async Task Try(string what, Func<Task> action)
    {
        try { await action().ConfigureAwait(false); }
        catch (Exception ex) when (ex is DockerException or DatabaseException or IOException or UnauthorizedAccessException)
        {
            s.Log.Warn($"Aufräumen ({what}) nicht vollständig: {ex.Message}");
        }
    }
}
