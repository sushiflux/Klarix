using System.Collections.Generic;
using System.Linq;
using Klarix.Api.Versioning;
using Klarix.Updater.Run;

namespace Klarix.Updater.Release;

// The only way to a target version: the requested version must be in the list the updater
// fetched itself, belong to a channel the installation follows, be strictly newer than what runs (never a
// downgrade), and be the newest one that channel offers (whoever skipped versions gets the newest in one step).
public static class TargetSelection
{
    // The channel check alone (also part of the pre-flight, before anything is fetched): an installation
    // on "latest" takes releases only, "beta" betas and releases, "nightly" everything.
    public static void CheckChannel(BuildChannel targetChannel, BuildChannel installChannel)
    {
        if (targetChannel < ReleaseOffers.OfferChannelOf(installChannel))
            throw new StepFailure(Codes.ChannelMismatch, ReleaseOffers.ChannelNameOf(targetChannel), ReleaseOffers.ChannelNameOf(installChannel));
    }

    public static ReleaseOffer Select(
        IReadOnlyList<ReleaseOffer> offers,
        string targetVersion,
        BuildChannel targetChannel,
        BuildChannel installChannel,
        VersionId running,
        BuildChannel runningChannel,
        string runningVersion)
    {
        CheckChannel(targetChannel, installChannel);

        var target = offers.FirstOrDefault(o => o.Version == targetVersion && o.Channel == targetChannel);
        if (target is null) throw new StepFailure(Codes.TargetNotOffered, targetVersion);

        if (!ReleaseOffers.IsNewer(target, running, runningChannel))
            throw new StepFailure(Codes.Downgrade, targetVersion, runningVersion);

        var newest = ReleaseOffers.Best(offers, installChannel);
        if (newest is not null && !ReferenceEquals(newest, target) && newest.Version != target.Version)
            throw new StepFailure(Codes.TargetOutdated, targetVersion, newest.Version);
        return target;
    }
}
