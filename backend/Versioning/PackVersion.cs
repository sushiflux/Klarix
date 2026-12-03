using System.Globalization;
using System.Text.RegularExpressions;

namespace Klarix.Api.Versioning;

// The version of a Windows program package as the installer library (Velopack) wants it: three numeric core parts, with
// the prompt and line counters of a nightly in the pre-release label. Pure rules, no I/O.
//
//   tag v2026.12.20                 -> pack 2026.12.20                 channel release
//   tag v2026.12.14.0.123-nightly   -> pack 2026.12.14-alpha.0.123     channel nightly
//
// Any other tag shape (a five-segment release, a suffix other than -nightly, a stray character) has no package and is refused. The example
// table tests/fixtures/desktop-pack-versions.json is read by this class's tests and by the release script's tests, so the
// two implementations cannot drift apart.
public sealed partial record PackVersion(string Tag, BuildChannel Channel, string Version, string PackageChannel)
{
    // The one full package of a release on its page: "Klarix-<pack>-<channel>-full.nupkg".
    public string FullPackageName => $"Klarix-{Version}-{PackageChannel}-full.nupkg";

    // The feed file of the release page that lists the package.
    public string FeedAssetName => ReleaseOffers.FeedAssetNameOf(PackageChannel);

    public static bool TryFromTag(string? tag, out PackVersion pack)
    {
        pack = null!;
        if (!ReleaseOffers.TryParseTag(tag, out var offer)) return false;
        if (ReleaseOffers.PackageChannelOf(offer.Channel) is not { } packageChannel) return false;
        pack = new PackVersion(offer.Tag, offer.Channel, Of(offer.Id, offer.Channel)!, packageChannel);
        return true;
    }

    // The package version of a build. Null for a channel that is never packed.
    public static string? Of(VersionId id, BuildChannel channel) => channel switch
    {
        BuildChannel.Release => string.Create(CultureInfo.InvariantCulture, $"{id.Year}.{id.Month}.{id.Commit}"),
        BuildChannel.Nightly => string.Create(CultureInfo.InvariantCulture, $"{id.Year}.{id.Month}.{id.Commit}-alpha.{id.Prompts}.{id.Lines}"),
        _                    => null,
    };

    [GeneratedRegex(@"\A([0-9]+)\.([0-9]+)\.([0-9]+)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+[0-9A-Za-z.-]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SemVerPattern();

    // SemVer 2 precedence of two package versions: negative, zero or positive; null when either is not a version. Build
    // metadata is ignored. A version without a label ranks above the same core with one (so a release is above a nightly of the
    // same commit, as the update order of the app says).
    public static int? Compare(string? a, string? b)
    {
        if (a is null || b is null) return null;
        var ma = SemVerPattern().Match(a);
        var mb = SemVerPattern().Match(b);
        if (!ma.Success || !mb.Success) return null;

        for (var i = 1; i <= 3; i++)
        {
            var c = CompareIdentifier(ma.Groups[i].Value, mb.Groups[i].Value);
            if (c != 0) return c;
        }
        var preA = ma.Groups[4].Success ? ma.Groups[4].Value : null;
        var preB = mb.Groups[4].Success ? mb.Groups[4].Value : null;
        if (preA is null || preB is null) return preA is null ? (preB is null ? 0 : 1) : -1;

        var partsA = preA.Split('.');
        var partsB = preB.Split('.');
        for (var i = 0; i < Math.Min(partsA.Length, partsB.Length); i++)
        {
            var c = CompareIdentifier(partsA[i], partsB[i]);
            if (c != 0) return c;
        }
        return partsA.Length.CompareTo(partsB.Length);
    }

    // True only when `candidate` is strictly newer than `installed`; an unreadable version never is.
    public static bool IsNewer(string? candidate, string? installed) => Compare(candidate, installed) is > 0;

    private static int CompareIdentifier(string a, string b)
    {
        var numA = a.All(char.IsAsciiDigit);
        var numB = b.All(char.IsAsciiDigit);
        if (numA && numB)
        {
            // Digit strings of any length compare by length (without leading zeros), then by text.
            var ta = a.TrimStart('0');
            var tb = b.TrimStart('0');
            var c = ta.Length.CompareTo(tb.Length);
            return c != 0 ? c : string.CompareOrdinal(ta, tb) switch { < 0 => -1, > 0 => 1, _ => 0 };
        }
        // Numeric identifiers rank below alphanumeric ones, which compare in ASCII order.
        if (numA != numB) return numA ? -1 : 1;
        return string.CompareOrdinal(a, b) switch { < 0 => -1, > 0 => 1, _ => 0 };
    }
}
