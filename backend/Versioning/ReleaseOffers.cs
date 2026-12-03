using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Klarix.Api.Versioning;

// One published build as the update check and the updater see it: the release tag, the version it
// carries (no tag suffix), its channel and the parsed version. Built only by ReleaseOffers.TryParseTag,
// so every instance has a tag of our own naming scheme and a version that parses.
public sealed record ReleaseOffer(string Tag, string Version, BuildChannel Channel, VersionId Id);

// The pure rules about published builds, shared by the app and the updater (the updater compiles this
// file and VersionId.cs as source). No I/O, no DI, no ASP.NET or EF types, nothing but the BCL: the one
// definition of "what is one of our tags", "which channel does it belong to", "which offer is the
// newest one a channel sees" and "is it really newer than what runs" lives here, so the two
// programs cannot disagree about it.
//
// Naming scheme (release/versionierung.md, .github/scripts/release-context.ts):
//   v<year>.<month>.<commit>                    release, three segments
//   v<year>.<month>.<commit>.<prompts>.<lines>-beta | -nightly
//                                               beta / nightly, five segments
// Numbers are written without leading zeros, so the text of a version is its one canonical form and
// can be used as a Docker tag (without the "v") or a file name part without ambiguity.
public static partial class ReleaseOffers
{
    public const string DefaultRepository = "sushiflux/Klarix";

    // One numeric segment: "0" or digits without a leading zero, at most 9 so it always fits an int.
    // Written with [0-9] and \z on purpose: \d also matches non-ASCII digits in .NET, and a trailing
    // newline must not slip through "$".
    private const string Num = "(?:0|[1-9][0-9]{0,8})";
    private const string Month = "(?:[1-9]|1[0-2])";

    [GeneratedRegex(@"\Av[0-9]{4}\." + Month + @"\." + Num + @"(?:\." + Num + @"\." + Num + @")?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"\A(v[0-9]{4}\." + Month + @"\." + Num + @"(?:\." + Num + @"\." + Num + @")?)(?:-(nightly|beta))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    // GitHub "owner/name": letters, digits, "_", "." and "-". A segment made only of dots is refused,
    // otherwise "../x" would walk out of the /repos/ path of the API address.
    [GeneratedRegex(@"\A[A-Za-z0-9_.-]{1,100}/[A-Za-z0-9_.-]{1,100}\z", RegexOptions.CultureInvariant)]
    private static partial Regex RepositoryPattern();

    // ── Channel names and tags ────────────────────────────────

    // "release" | "beta" | "nightly" | "dev": the name used in JSON, in the changelog files and in logs.
    public static string ChannelNameOf(BuildChannel channel) => channel switch
    {
        BuildChannel.Nightly => "nightly",
        BuildChannel.Beta    => "beta",
        BuildChannel.Release => "release",
        _                    => "dev",
    };

    // Exact, case-sensitive and without trimming: this reads data a program wrote, not user input.
    // Only the three channels that are published are accepted ("dev" is not one).
    public static bool TryParseChannelName(string? name, out BuildChannel channel)
    {
        switch (name)
        {
            case "release": channel = BuildChannel.Release; return true;
            case "beta":    channel = BuildChannel.Beta;    return true;
            case "nightly": channel = BuildChannel.Nightly; return true;
            default:        channel = default;              return false;
        }
    }

    // The channel whose offers a build looks at: a dev build follows releases, every other build its own channel.
    public static BuildChannel OfferChannelOf(BuildChannel own) => own == BuildChannel.Dev ? BuildChannel.Release : own;

    // The suffix of the release tag of a channel: "" for a release, "-beta", "-nightly".
    public static string TagSuffixOf(BuildChannel channel) => channel switch
    {
        BuildChannel.Nightly => "-nightly",
        BuildChannel.Beta    => "-beta",
        _                    => "",
    };

    // The tag of a version in a channel ("v2026.12.12.0.88" + nightly -> "v2026.12.12.0.88-nightly"), or
    // null when the version is not valid for that channel (a release has three segments, a beta or
    // nightly five) or the channel is not a published one.
    public static string? TagOf(string? version, BuildChannel channel) =>
        channel is BuildChannel.Release or BuildChannel.Beta or BuildChannel.Nightly && IsVersionString(version, channel)
            ? version + TagSuffixOf(channel)
            : null;

    // ── Versions and tags ─────────────────────────────────────

    // True for a version text in canonical form, as the tags carry it without their suffix and as the
    // update protocol writes it: "v2026.12.3" or "v2026.12.12.0.88". Nothing else passes: no spaces, no
    // suffix, no leading zeros, no path or shell characters. With a channel the shape must fit it
    // (release = three segments, beta and nightly = five); without one either shape is fine.
    public static bool IsVersionString(string? version, BuildChannel? channel = null)
    {
        if (version is null || !VersionPattern().IsMatch(version) || !VersionId.TryParse(version, out _)) return false;
        return channel switch
        {
            null                  => true,
            BuildChannel.Release  => !IsFiveSegment(version),
            BuildChannel.Beta or BuildChannel.Nightly => IsFiveSegment(version),
            _                     => false,
        };
    }

    // The parsed form of a version string that IsVersionString accepts.
    public static bool TryParseVersion(string? version, out VersionId id)
    {
        id = default;
        return IsVersionString(version) && VersionId.TryParse(version, out id);
    }

    private static bool IsFiveSegment(string version) => version.Count(c => c == '.') == 4;

    // A release tag of our scheme -> offer; anything else (other tags, drafts' odd names, rc tags,
    // a release tag with five segments, a beta tag with three) is not ours and gives false.
    public static bool TryParseTag(string? tag, out ReleaseOffer offer)
    {
        offer = null!;
        if (tag is null || TagPattern().Match(tag) is not { Success: true } m) return false;

        var channel = m.Groups[2].Success
            ? (m.Groups[2].Value == "nightly" ? BuildChannel.Nightly : BuildChannel.Beta)
            : BuildChannel.Release;
        var version = m.Groups[1].Value;
        // A release tag has three segments, a beta or nightly tag five.
        if (IsFiveSegment(version) != (channel != BuildChannel.Release)) return false;
        if (!VersionId.TryParse(version, out var id)) return false;

        offer = new ReleaseOffer(tag, version, channel, id);
        return true;
    }

    // ── Order ─────────────────────────────────────────────────

    // A release is compared by its three segments only; its prompt and line counters are always zero.
    public static VersionId Normalize(VersionId id, BuildChannel channel) =>
        channel == BuildChannel.Release ? id with { Prompts = 0, Lines = 0 } : id;

    // True when the candidate is strictly newer than what runs, by the channel-aware order of
    // VersionId.CompareForUpdate (same year and commit first, then release above beta above nightly,
    // then the counters). Equal and older builds are never "newer", so no update is ever a downgrade.
    public static bool IsNewer(VersionId candidate, BuildChannel candidateChannel, VersionId running, BuildChannel runningChannel) =>
        VersionId.CompareForUpdate(
            Normalize(candidate, candidateChannel), candidateChannel,
            Normalize(running, runningChannel), runningChannel) > 0;

    public static bool IsNewer(ReleaseOffer candidate, VersionId running, BuildChannel runningChannel) =>
        IsNewer(candidate.Id, candidate.Channel, running, runningChannel);

    // The newest offer a channel sees: a release channel only sees releases, beta also sees releases and
    // betas, nightly sees everything. On equal order the first of the list wins. Null for an empty list.
    // This is only "the newest on offer"; whether it is an update is BestUpdate's question.
    public static ReleaseOffer? Best(IEnumerable<ReleaseOffer> offers, BuildChannel offered)
    {
        var lowest = OfferChannelOf(offered);
        ReleaseOffer? best = null;
        foreach (var o in offers)
        {
            if (o.Channel < lowest) continue;
            if (best is null || VersionId.CompareForUpdate(Normalize(o.Id, o.Channel), o.Channel, Normalize(best.Id, best.Channel), best.Channel) > 0)
                best = o;
        }
        return best;
    }

    // The newest offer of the channel, but only when it is newer than what runs; otherwise null. This is
    // the "never a downgrade" guard in one place: a channel whose newest build is older than the running
    // one (a beta installation after a release of the same commit, say) offers nothing.
    public static ReleaseOffer? BestUpdate(IEnumerable<ReleaseOffer> offers, BuildChannel offered, VersionId running, BuildChannel runningChannel) =>
        Best(offers, offered) is { } best && IsNewer(best, running, runningChannel) ? best : null;

    // ── Assets: which edition a release is built for ──────────

    // A release of the Docker target carries the Compose file; the Windows program has its own feed file per package
    // channel. One tag can be published for one target only, so each edition offers only releases that carry its files.
    public const string ServerMarkerAsset = "klarix-compose.yaml";

    // The channel name Velopack packs a build under: "release" or "nightly". Null for the channels the program never ships.
    public static string? PackageChannelOf(BuildChannel channel) => channel switch
    {
        BuildChannel.Release => "release",
        BuildChannel.Nightly => "nightly",
        _                    => null,
    };

    // "releases.release.json" / "releases.nightly.json": the feed file of a package channel on the release page.
    public static string FeedAssetNameOf(string packageChannel) => $"releases.{packageChannel}.json";

    // The server edition. `assetNames` is null when the release list carried no "assets" property at all (GitHub always
    // sends it, as an empty list at least; a mirror or a minimal feed may not): such an entry is not judged by its assets.
    public static bool CarriesServerAssets(IReadOnlyCollection<string>? assetNames) =>
        assetNames is null || assetNames.Contains(ServerMarkerAsset, StringComparer.Ordinal);

    // The Windows program: strict, the feed file of the build's package channel must be there.
    public static bool CarriesDesktopAssets(IReadOnlyCollection<string>? assetNames, BuildChannel channel) =>
        assetNames is not null && PackageChannelOf(channel) is { } packageChannel &&
        assetNames.Contains(FeedAssetNameOf(packageChannel), StringComparer.Ordinal);

    // ── Images and repository ─────────────────────────────────

    public static bool IsValidRepository(string? repository) =>
        repository is not null && RepositoryPattern().IsMatch(repository) &&
        repository.Split('/').All(part => part.Trim('.').Length > 0);

    // UPDATE_REPOSITORY (owner/name) wins when it has the right shape; anything else falls back to the default.
    public static string ResolveRepository(string? configured) =>
        IsValidRepository(configured) ? configured! : DefaultRepository;

    // ── Release source address (app and updater read it the same way) ─────────

    public const string DefaultApiBase = "https://api.github.com";

    // KLARIX_UPDATE_SOURCE_ALLOW_HTTP: on only for the exact value 1 (surrounding blanks ignored). "true",
    // "yes" and the like do not count, so a test switch cannot be half on (one program on, the other off).
    public static bool IsHttpSourceSwitchOn(string? value) => value?.Trim() == "1";

    // UPDATE_API_BASE: https, or plain http to a loopback address; any other http address only with the
    // test switch. No user info ("https://user:pw@host": a password in a variable that ends up in logs and
    // process lists) and no query string or fragment. Anything else falls back to GitHub. The result has no
    // trailing slash.
    public static string ResolveApiBase(string? configured, bool allowHttp)
    {
        var value = configured?.Trim();
        if (!string.IsNullOrEmpty(value) && Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 &&
            !value.Contains('?', StringComparison.Ordinal) && !value.Contains('#', StringComparison.Ordinal) &&
            (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && (uri.IsLoopback || allowHttp))))
            return value.TrimEnd('/');
        return DefaultApiBase;
    }

    // The container image of a repository ("owner/name" on GitHub): the registry address in lower case,
    // as image names must be. Without a tag. The repository is expected to be a valid one.
    public static string ImageOf(string repository) => "ghcr.io/" + repository.ToLowerInvariant();

    // The tag a channel is published under: releases are ":latest", the pre-release channels carry their
    // own name. (A release run also moves "beta" and "nightly", so every channel tag can receive a release.)
    public static string ImageTagOf(BuildChannel channel) => channel switch
    {
        BuildChannel.Nightly => "nightly",
        BuildChannel.Beta    => "beta",
        _                    => "latest",
    };

    // The channel an installation follows, from the tag of its image. Exact match only: a fixed version
    // tag ("2026.12.12.0.88") or anything else is not a channel and gives false (the updater refuses it).
    public static bool TryChannelOfImageTag(string? tag, out BuildChannel channel)
    {
        switch (tag)
        {
            case "latest":  channel = BuildChannel.Release; return true;
            case "beta":    channel = BuildChannel.Beta;    return true;
            case "nightly": channel = BuildChannel.Nightly; return true;
            default:        channel = default;              return false;
        }
    }

    // The immutable version tag of an image: the version without its leading "v" ("2026.12.12.0.88",
    // "2026.12.3"), exactly what the release workflow pushes next to the channel tag. Null for a string
    // that is not a version.
    public static string? VersionImageTagOf(string? version) => IsVersionString(version) ? version![1..] : null;
}
