namespace Klarix.Api.Versioning;

// Reads and parses the customer changelog of a channel from the files shipped next to the
// binaries (CHANGELOG.md, CHANGELOG.beta.md, CHANGELOG.nightly.md). Never fetched from the
// network, so "What's new" works offline. Parsed once and kept; Flush() re-reads the files.
public sealed class ChangelogStore(ILogger<ChangelogStore> logger)
{
    private readonly object _lock = new();
    private readonly Dictionary<BuildChannel, IReadOnlyList<ChangelogEntry>> _cache = [];

    public static string FileNameFor(BuildChannel channel) => channel switch
    {
        BuildChannel.Nightly => "CHANGELOG.nightly.md",
        BuildChannel.Beta    => "CHANGELOG.beta.md",
        _                    => "CHANGELOG.md",   // release; dev builds read it for the history view only
    };

    // Entries of the channel's file, newest first. A missing or empty file is a valid state
    // (nightly and beta start empty), it just yields no entries.
    public IReadOnlyList<ChangelogEntry> Get(BuildChannel channel)
    {
        lock (_lock)
        {
            if (_cache.TryGetValue(channel, out var cached)) return cached;

            var path = Path.Combine(AppContext.BaseDirectory, FileNameFor(channel));
            IReadOnlyList<ChangelogEntry> entries = [];
            try
            {
                if (File.Exists(path))
                    entries = ChangelogParser.Parse(File.ReadAllText(path))
                        .OrderByDescending(e => e.Id, Comparer<VersionId>.Create((a, b) => a.CompareWithinChannel(b)))
                        .ToList();
                else
                    logger.LogWarning("Changelog-Datei {File} fehlt neben dem Programm ({Path}); „Was ist neu“ bleibt leer.", FileNameFor(channel), path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Changelog-Datei {Path} konnte nicht gelesen werden.", path);
            }
            _cache[channel] = entries;
            return entries;
        }
    }

    public void Flush()
    {
        lock (_lock) _cache.Clear();
    }
}
