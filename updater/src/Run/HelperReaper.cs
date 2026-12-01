using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Docker;

namespace Klarix.Updater.Run;

// Reads what the self-update helper said and removes its container. The helper runs without --rm (a removed
// container takes its output with it, and the reason a failed replacement gives up with was lost that way), so
// the exited container is still there: its last lines go into the updater's log, then it is removed.
//
// Which containers: stopped, labelled by SelfUpdate.HelperLabel AND named like the helpers of THIS Compose
// project (<project>-updater-replace-<8 hex>). Nothing else is touched. A helper that still runs (it waits for
// the old updater's lock) is skipped and picked up on a later round.
//
// Rounds: at the start of the service (after a successful replacement this is the NEW updater, which finds the
// helper that replaced its predecessor) and with every readiness check (a failed replacement leaves the old
// updater running; its helper's reason appears in the log within minutes).
public sealed partial class HelperReaper(UpdaterServices s)
{
    private const int TailLines = 40;
    private const int MaxLinesLogged = 20;

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9_-]*-updater-replace-[0-9a-f]{8}\z", RegexOptions.CultureInvariant)]
    private static partial Regex HelperName();

    public async Task RunAsync(CancellationToken ct = default)
    {
        try
        {
            var self = await s.Docker.InspectContainerAsync(s.Hostname, ct).ConfigureAwait(false);
            if (self is null || !self.Labels.TryGetValue(ComposeResolver.ProjectLabel, out var project)) return;

            var finished = await s.Docker.FindFinishedHelpersAsync(SelfUpdate.HelperLabel + "=self-replace", ct).ConfigureAwait(false);
            foreach (var helper in finished.Where(h => HelperName().IsMatch(h.Name) && h.Name.StartsWith(project + "-updater-replace-", StringComparison.Ordinal)))
                await ReapAsync(helper, ct).ConfigureAwait(false);
        }
        catch (DockerException ex)
        {
            // Docker unreachable or busy: the readiness check reports that; here it is only a later round.
            s.Log.Info($"Hilfscontainer der Selbstaktualisierung konnten nicht geprüft werden ({ex.Reason}).");
        }
    }

    private async Task ReapAsync(FinishedHelper helper, CancellationToken ct)
    {
        string output;
        try { output = await s.Docker.LogsAsync(helper.Id, TailLines, ct).ConfigureAwait(false); }
        catch (DockerException ex)
        {
            // Not read, so not removed: the next round tries again.
            s.Log.Warn($"Die Ausgabe des Hilfscontainers {helper.Name} konnte nicht gelesen werden ({ex.Reason}); er bleibt bis zum nächsten Versuch bestehen.");
            return;
        }

        var lines = output.Replace("\r", "", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.StartsWith(RunLog.Prefix, StringComparison.Ordinal) ? l[RunLog.Prefix.Length..] : l)
            .ToList();
        if (helper.ExitCode == 0)
            s.Log.Info($"Selbstaktualisierung: der Hilfscontainer {helper.Name} ist fertig (Exit-Code 0).");
        else
            s.Log.Warn($"Selbstaktualisierung fehlgeschlagen: der Hilfscontainer {helper.Name} endete mit Exit-Code {helper.ExitCode}. " +
                       $"Der Updater bleibt auf seiner alten Version. Von Hand: {SelfUpdate.ManualHint}");
        if (lines.Count > 0)
        {
            var shown = lines.TakeLast(MaxLinesLogged).ToList();
            s.Log.Block("Ausgabe des Hilfscontainers:", string.Join('\n', shown));
        }

        try { await s.Docker.RemoveContainerAsync(helper.Id, ct).ConfigureAwait(false); }
        catch (DockerException ex) { s.Log.Warn($"Der Hilfscontainer {helper.Name} konnte nicht entfernt werden ({ex.Reason})."); }
    }
}
