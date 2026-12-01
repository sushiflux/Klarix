using Klarix.Api.Data;
using Klarix.Api.Versioning;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public sealed record WhatsNewLineDto(string Category, string Emoji, string Text, bool Maintenance);
public sealed record WhatsNewAreaDto(string Name, bool IsGeneral, IReadOnlyList<WhatsNewLineDto> Lines);
// AdminAreas is null for non-admins: the server never sends them the admin lines.
public sealed record WhatsNewContentDto(IReadOnlyList<WhatsNewAreaDto> Areas, IReadOnlyList<WhatsNewAreaDto>? AdminAreas);
public sealed record WhatsNewEntryDto(
    string Version, string Display, string Channel, string? Platforms,
    IReadOnlyDictionary<string, WhatsNewContentDto> Content);   // keys "en" and "de"
public sealed record WhatsNewDto(
    string CurrentVersion, string Display, string Channel, string? LastSeenVersion,
    bool AutoOpen, IReadOnlyList<WhatsNewEntryDto> Entries);

// "What's new": only the changelog entry of the version that runs now (decision 2026-11-26, rule "What's new" in the
// release skill: like other programs, older entries are not collected; whoever skipped versions finds them through
// "Alle Änderungen anzeigen", GetHistory with limit 0). It is shown when it is newer than the version this user last
// saw. The last shown version is stored per user; a first installation stores its own version at account creation,
// so nothing opens there.
public sealed class WhatsNewService(
    IDbContextFactory<AppDbContext> factory, VersionService version, ChangelogStore changelogs)
{
    public async Task<WhatsNewDto> GetUnseenAsync(int userId, bool isAdmin)
    {
        await using var db = await factory.CreateDbContextAsync();
        var lastSeen = await db.Users.Where(u => u.Id == userId).Select(u => u.WhatsNewSeenVersion).FirstOrDefaultAsync();

        var entries = new List<WhatsNewEntryDto>();
        // A dev build never opens the window by itself (it has no real changelog entry for itself).
        if (!version.IsDev && VersionId.TryParse(version.EntryVersion, out var current))
        {
            // Unseen = the running version is newer than the stored one; accounts from before this feature have none
            // stored and see the running entry once.
            var unseen = !VersionId.TryParse(lastSeen, out var seen) || current.CompareWithinChannel(seen) > 0;
            var running = changelogs.Get(version.Channel).FirstOrDefault(e => e.Id.CompareWithinChannel(current) == 0);
            // An entry without any user line (only general maintenance lines, or admin lines for a normal user) adds nothing.
            if (unseen && running is not null && HasUserLine(running, isAdmin))
                entries.Add(ToDto(running, version.Channel, isAdmin));
        }

        return new WhatsNewDto(version.EntryVersion, version.Display, version.ChannelName, lastSeen, entries.Count > 0, entries);
    }

    // Reachable later from the version display: the latest entries regardless of the seen state.
    // limit 0 = every entry of the channel's changelog ("Alle Änderungen anzeigen"); otherwise 1..100.
    public WhatsNewDto GetHistory(bool isAdmin, int limit)
    {
        // A dev build has no changelog of its own; it shows the release file so the page can be built.
        var channel = version.IsDev ? BuildChannel.Release : version.Channel;
        VersionId.TryParse(version.EntryVersion, out var current);
        var entries = changelogs.Get(channel)
            // Entries newer than the running build do not exist in a shipped file; the filter keeps a
            // hand-edited or newer file from showing versions the user does not have.
            .Where(e => version.IsDev || e.Id.CompareWithinChannel(current) <= 0)
            .Where(e => HasUserLine(e, isAdmin))
            .Take(limit == 0 ? int.MaxValue : Math.Clamp(limit, 1, 100))
            .Select(e => ToDto(e, channel, isAdmin))
            .ToList();
        return new WhatsNewDto(version.EntryVersion, version.Display, version.ChannelName, null, false, entries);
    }

    // Marks everything up to the running version as seen. The server takes the version itself:
    // the client cannot claim a different one. Dev builds never store one.
    public async Task MarkSeenAsync(int userId)
    {
        if (version.IsDev) return;
        await using var db = await factory.CreateDbContextAsync();
        await db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.WhatsNewSeenVersion, version.EntryVersion));
    }

    // An entry whose lines are all general maintenance lines (or that has none) adds nothing.
    private static bool HasUserLine(ChangelogEntry entry, bool isAdmin)
    {
        var content = entry.ByLanguage.GetValueOrDefault("en") ?? entry.ByLanguage.Values.FirstOrDefault();
        if (content is null) return false;
        bool Real(IEnumerable<ChangelogArea> areas) => areas.Any(a => a.Lines.Any(l => !l.Maintenance));
        return Real(content.Areas) || (isAdmin && Real(content.AdminAreas));
    }

    private static WhatsNewEntryDto ToDto(ChangelogEntry e, BuildChannel channel, bool isAdmin) => ToEntryDto(e, channel, isAdmin);

    // The shape of one entry in every answer that carries entries (What's new, its history, the release notes of an update offer).
    public static WhatsNewEntryDto ToEntryDto(ChangelogEntry e, BuildChannel channel, bool isAdmin)
    {
        static WhatsNewAreaDto Area(ChangelogArea a) =>
            new(a.Name, a.IsGeneral, a.Lines.Select(l => new WhatsNewLineDto(l.Category, l.Emoji, l.Text, l.Maintenance)).ToList());

        var content = e.ByLanguage.ToDictionary(
            kv => kv.Key,
            kv => new WhatsNewContentDto(
                kv.Value.Areas.Select(Area).ToList(),
                isAdmin ? kv.Value.AdminAreas.Select(Area).ToList() : null));

        return new WhatsNewEntryDto(e.Version, VersionService.Format(e.Version, channel),
            VersionService.ChannelNameOf(channel), e.Platforms, content);
    }
}
