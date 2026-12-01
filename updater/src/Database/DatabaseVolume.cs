using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Klarix.Updater.Docker;

namespace Klarix.Updater.Database;

// Free space where PostgreSQL keeps its data. The verified copy "<db>_rollback" is restored into the same
// data directory as the live database, so a full volume there would stop the live database too; the
// updater measures it inside the database container with "df -Pk" (POSIX output format, 1024-byte blocks).
public static partial class DatabaseVolume
{
    // The data directory of the official images before PostgreSQL 18; newer images set PGDATA themselves
    // (a version-specific sub-folder of /var/lib/postgresql), which is read from the container first.
    public const string LegacyDataDirectory = "/var/lib/postgresql/data";
    private const string PostgresRoot = "/var/lib/postgresql";

    // The command run in the database container. The path is one argument after "--": no shell, and a
    // path starting with "-" cannot become an option of df.
    public static IReadOnlyList<string> DfCommand(string path) => ["df", "-Pk", "--", path];

    // Where to measure: PGDATA of the container (image default or compose setting), else the deepest mount
    // under /var/lib/postgresql, else the legacy default.
    public static string DataDirectory(ContainerInfo container)
    {
        if (container.Environment.GetValueOrDefault("PGDATA") is { Length: > 1 and <= 4096 } pgData &&
            pgData[0] == '/' && !pgData.Any(char.IsControl))
            return pgData;
        var mount = container.Mounts
            .Where(m => m.Destination == PostgresRoot || m.Destination.StartsWith(PostgresRoot + "/", StringComparison.Ordinal))
            .OrderByDescending(m => m.Destination.Length)
            .FirstOrDefault();
        return mount?.Destination ?? LegacyDataDirectory;
    }

    // POSIX "df -P": a header line, then one line per file system:
    //   <file system> <total> <used> <available> <capacity>% <mount point>
    // The file system name and the mount point may contain spaces, so the numbers are found as the run of
    // four columns in front of the mount point. Returns the available bytes, or null when the output does
    // not have exactly that shape (then the caller must not guess).
    public static long? ParseAvailableBytes(string? dfOutput)
    {
        if (dfOutput is null) return null;
        var lines = dfOutput.Replace("\r", "", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length != 2 || !lines[0].StartsWith("Filesystem", StringComparison.Ordinal)) return null;
        var m = DataLine().Match(lines[1]);
        if (!m.Success) return null;
        if (!long.TryParse(m.Groups["avail"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var kib)) return null;
        if (kib > long.MaxValue / 1024) return null;
        return kib * 1024;
    }

    [GeneratedRegex(@"\A\S.*?\s+(?<total>[0-9]{1,19})\s+(?<used>[0-9]{1,19})\s+(?<avail>[0-9]{1,19})\s+(?:[0-9]{1,3}%|-)\s+/.*\z",
        RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex DataLine();
}
