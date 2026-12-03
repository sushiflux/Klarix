using System.Net;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Desktop;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;
using Microsoft.AspNetCore.Http;
using static Klarix.Api.Tests.Desktop.DesktopUpdateRig;

namespace Klarix.Api.Tests.Desktop;

// The update state machine of the Windows program, with the cases of the reference procedure: updates in a row, a newer one
// that fails, "install on exit" that carries over, no check while a package downloads, silent automatic failures. The running
// build is a nightly of 2026 (version.txt swapped for the test); the invented releases are far newer.
[Collection(BaseDirectoryCollection.Name)]
public sealed class DesktopUpdateStateMachineTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BaseDirFile _version = new("version.txt", RunningFile);
    private DesktopUpdateRig? _rig;

    private DesktopUpdateRig Rig => _rig ??= new DesktopUpdateRig();

    private DesktopUpdateRig NewRig(string build = "nightly", string installation = "nightly", DesktopUpdateSupport support = DesktopUpdateSupport.Supported)
    {
        _rig?.Dispose();
        return _rig = new DesktopUpdateRig(build, installation, support);
    }

    public void Dispose()
    {
        _rig?.Dispose();
        _version.Dispose();
    }

    // ---------- the way down: found, downloading, verifying, ready ----------

    [Fact]
    public async Task A_found_update_downloads_at_once_shows_progress_and_verification_and_becomes_ready()
    {
        var gate = Rig.Script();
        Rig.Coordinator.OfferFound(Offer(NightlyA, bytes: 4_200_000));

        // Downloading with the percent the program reported and the size of the full package.
        await gate.Started;
        var downloading = Rig.State;
        Assert.Equal("downloading", downloading.State);
        Assert.Equal(42, downloading.Percent);
        Assert.Equal(4_200_000, downloading.BytesTotal);
        Assert.Equal("v2099.1.5.1.1", downloading.Version);
        Assert.Equal("v2099.1.5.1.1 (α)", downloading.Display);
        Assert.Equal("nightly", downloading.Channel);
        Assert.True(Rig.Coordinator.BlocksChecks);

        gate.Release();
        await Rig.Coordinator.DownloadCompletion;
        var ready = Rig.State;
        Assert.Equal("ready", ready.State);
        Assert.Equal("v2099.1.5.1.1", ready.Version);
        Assert.Null(ready.Error);
        Assert.Null(ready.NewerFailed);
        Assert.False(Rig.Coordinator.BlocksChecks);

        // Exactly this release's package, in the package channel and the pack version of the tag.
        var target = Assert.Single(Rig.Host.Prepared);
        Assert.Equal(new DesktopUpdateTarget(NightlyA, "nightly", "2099.1.5-alpha.1.1"), target);
    }

    [Fact]
    public async Task The_verification_phase_is_reported_while_the_checksum_is_checked()
    {
        var verifying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Rig.Host.PrepareScript.Enqueue(async (_, progress, _) =>
        {
            progress.Report(new DesktopDownloadProgress(100, true));
            verifying.SetResult();
            await finish.Task;
        });

        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await verifying.Task;

        var state = Rig.State;
        Assert.Equal("verifying", state.State);
        Assert.Equal(100, state.Percent);
        finish.SetResult();
        await Rig.Coordinator.DownloadCompletion;
        Assert.Equal("ready", Rig.State.State);
    }

    [Fact]
    public async Task Nothing_found_stays_idle_and_a_ready_update_is_never_started_by_itself()
    {
        Rig.Coordinator.OfferFound(null);
        Assert.Equal("idle", Rig.State.State);

        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;

        // Ready is not installed by the check, the schedule or the close without the wish.
        Assert.Equal(0, Rig.Host.CloseAndApplyCalls);
        Rig.Lifetime.StopApplication();
        Assert.Equal(0, Rig.Host.CloseAndApplyCalls);
        Assert.Empty(Rig.Backup.Reasons);
        Assert.Empty(Rig.Host.ApplyOnExitCalls);
    }

    // ---------- updates in a row ----------

    [Fact]
    public async Task A_ready_update_stays_ready_for_the_same_offer_and_a_newer_one_replaces_it_only_once_verified()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Assert.Equal("ready", Rig.State.State);

        // The same version again (every check finds it): nothing is downloaded a second time.
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Assert.Single(Rig.Host.Prepared);
        Assert.Equal("ready", Rig.State.State);

        // An older one in the list is never taken over a ready one.
        Rig.Coordinator.OfferFound(Offer("v2099.1.3.0.9-nightly"));
        await Rig.Coordinator.DownloadCompletion;
        Assert.Single(Rig.Host.Prepared);

        // A newer one: downloads; until it is verified the older package is only the fallback, the state shows the newer.
        var gate = Rig.Script();
        Rig.Coordinator.OfferFound(Offer(NightlyB));
        await gate.Started;
        Assert.Equal("downloading", Rig.State.State);
        Assert.Equal("v2099.1.7.2.2", Rig.State.Version);

        gate.Release();
        await Rig.Coordinator.DownloadCompletion;
        var ready = Rig.State;
        Assert.Equal("ready", ready.State);
        Assert.Equal("v2099.1.7.2.2", ready.Version);
        Assert.Equal(2, Rig.Host.Prepared.Count);
    }

    [Fact]
    public async Task A_failed_newer_download_keeps_the_older_package_ready_with_a_hint_and_a_retry_fixes_it()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;

        var failing = Rig.Script(new IOException("Connection lost."));
        Rig.Coordinator.OfferFound(Offer(NightlyB));
        failing.Release();
        await Rig.Coordinator.DownloadCompletion;

        var state = Rig.State;
        Assert.Equal("ready", state.State);
        Assert.Equal("v2099.1.5.1.1", state.Version);
        Assert.Null(state.Error);
        var newer = Assert.IsType<DesktopNewerFailedDto>(state.NewerFailed);
        Assert.Equal("v2099.1.7.2.2", newer.Version);
        Assert.Equal("v2099.1.7.2.2 (α)", newer.Display);
        Assert.Equal(ErrorCodes.UpdateDesktopDownloadFailed, newer.Error.Code);
        Assert.Matches("^[0-9A-F]{10}$", newer.Error.ErrorId);
        Assert.Contains(newer.Error.ErrorId, newer.Error.Message);
        Assert.Contains("Connection lost.", newer.Error.Details);
        Assert.True(Rig.Coordinator.NeedsDownloadRetry);

        // The older package can still be installed: the restart goes ahead and installs it.
        Assert.True((await Rig.Coordinator.RestartAsync(false, 1, "root", Ct)).Error is null);
        Assert.Equal(1, Rig.Host.CloseAndApplyCalls);
    }

    [Fact]
    public async Task The_retry_of_a_failed_newer_download_loads_it_and_clears_the_hint()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        var failing = Rig.Script(new IOException("Connection lost."));
        Rig.Coordinator.OfferFound(Offer(NightlyB));
        failing.Release();
        await Rig.Coordinator.DownloadCompletion;
        Assert.NotNull(Rig.State.NewerFailed);

        Assert.Null(Rig.Coordinator.Retry().Error);
        await Rig.Coordinator.DownloadCompletion;

        var state = Rig.State;
        Assert.Equal("ready", state.State);
        Assert.Equal("v2099.1.7.2.2", state.Version);
        Assert.Null(state.NewerFailed);
        Assert.False(Rig.Coordinator.NeedsDownloadRetry);
    }

    [Fact]
    public async Task The_hint_goes_when_the_failed_newer_version_is_no_longer_offered()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        var failing = Rig.Script(new IOException("Connection lost."));
        Rig.Coordinator.OfferFound(Offer(NightlyB));
        failing.Release();
        await Rig.Coordinator.DownloadCompletion;
        Assert.NotNull(Rig.State.NewerFailed);

        // The release was withdrawn: the newest offer is the ready one again.
        Rig.Coordinator.OfferFound(Offer(NightlyA));

        Assert.Equal("ready", Rig.State.State);
        Assert.Null(Rig.State.NewerFailed);
    }

    // ---------- install on exit ----------

    [Fact]
    public async Task The_wish_to_install_on_exit_carries_over_to_the_newer_package()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Assert.Null((await Rig.Coordinator.SetApplyOnExitAsync(true, 1, "root")).Error);
        Assert.Equal("scheduled", Rig.State.State);
        Assert.True(Rig.Host.ApplyOnExit);

        var gate = Rig.Script();
        Rig.Coordinator.OfferFound(Offer(NightlyB));
        await gate.Started;
        gate.Release();
        await Rig.Coordinator.DownloadCompletion;

        // The newer one is ready and still scheduled; the program was told again.
        var state = Rig.State;
        Assert.Equal("scheduled", state.State);
        Assert.Equal("v2099.1.7.2.2", state.Version);
        Assert.True(Rig.Host.ApplyOnExit);
        Assert.Equal([true, true], Rig.Host.ApplyOnExitCalls);
    }

    [Fact]
    public async Task A_scheduled_package_stays_scheduled_when_its_newer_successor_fails()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        await Rig.Coordinator.SetApplyOnExitAsync(true, 1, "root");

        var failing = Rig.Script(new DesktopUpdateException(DesktopUpdateFailure.ChecksumFailed, "The package did not match its feed entry."));
        Rig.Coordinator.OfferFound(Offer(NightlyB));
        failing.Release();
        await Rig.Coordinator.DownloadCompletion;

        var state = Rig.State;
        Assert.Equal("scheduled", state.State);
        Assert.Equal("v2099.1.5.1.1", state.Version);
        Assert.Equal(ErrorCodes.UpdateDesktopChecksumFailed, state.NewerFailed!.Error.Code);
        Assert.True(Rig.Host.ApplyOnExit);
    }

    [Fact]
    public async Task Closing_while_a_newer_package_downloads_installs_the_older_scheduled_one_and_cancels_the_download()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        await Rig.Coordinator.SetApplyOnExitAsync(true, 1, "root");
        var gate = Rig.Script();
        Rig.Coordinator.OfferFound(Offer(NightlyB));
        await gate.Started;
        Assert.Equal("downloading", Rig.State.State);

        Rig.Lifetime.StopApplication();
        await Rig.Coordinator.DownloadCompletion;

        // The backup was made for the install, the newer download was cancelled, and the older package is the state again;
        // the program keeps its wish, so it applies the package that is ready.
        Assert.Equal([DesktopUpdateCoordinator.BackupReason], Rig.Backup.Reasons);
        Assert.True(gate.CancelledByHost);
        Assert.Equal("scheduled", Rig.State.State);
        Assert.Equal("v2099.1.5.1.1", Rig.State.Version);
        Assert.Null(Rig.State.NewerFailed);
        Assert.True(Rig.Host.ApplyOnExit);
    }

    [Fact]
    public async Task Closing_with_the_wish_makes_the_backup_first_and_a_failed_backup_withdraws_the_wish()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        await Rig.Coordinator.SetApplyOnExitAsync(true, 1, "root");
        Rig.Backup.Failure = new BackupException(ErrorCodes.BackupDiskSpace, Messages.Backups.Busy, "Not enough space.");

        Rig.Lifetime.StopApplication();

        // Nothing is installed without a backup: the program is told to apply nothing.
        Assert.False(Rig.Host.ApplyOnExit);
        Assert.Equal([true, false], Rig.Host.ApplyOnExitCalls);
        Assert.Equal("ready", Rig.State.State);
    }

    [Fact]
    public async Task The_wish_can_be_taken_back_and_needs_a_ready_package()
    {
        var none = await Rig.Coordinator.SetApplyOnExitAsync(true, 1, "root");
        Assert.Equal(ErrorCodes.UpdateDesktopNoPackage, none.Error!.Code);
        Assert.Equal(StatusCodes.Status409Conflict, none.Error.Status);
        Assert.Empty(Rig.Host.ApplyOnExitCalls);

        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        await Rig.Coordinator.SetApplyOnExitAsync(true, 1, "root");
        Assert.Equal("scheduled", Rig.State.State);

        Assert.Null((await Rig.Coordinator.SetApplyOnExitAsync(false, 1, "root")).Error);
        Assert.Equal("ready", Rig.State.State);
        Assert.False(Rig.Host.ApplyOnExit);

        // Closing without the wish installs nothing and makes no backup.
        Rig.Lifetime.StopApplication();
        Assert.Empty(Rig.Backup.Reasons);
    }

    [Fact]
    public async Task A_program_that_cannot_set_the_wish_leaves_the_state_as_it_was()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Rig.Host.ApplyOnExitFailure = new InvalidOperationException("Simulated failure.");

        var outcome = await Rig.Coordinator.SetApplyOnExitAsync(true, 1, "root");

        Assert.Equal(ErrorCodes.UpdateDesktopApplyFailed, outcome.Error!.Code);
        Assert.Equal(StatusCodes.Status500InternalServerError, outcome.Error.Status);
        Assert.NotNull(outcome.ErrorId);
        Assert.Equal("ready", Rig.State.State);
    }

    // ---------- no check while a package downloads ----------

    [Fact]
    public async Task No_check_runs_while_a_package_downloads_or_installs_and_offers_are_ignored()
    {
        Rig.Feed.Set(ReleaseFeed.Release(NightlyA));
        var gate = Rig.Script();
        await Rig.CheckAsync();                       // finds NightlyA and starts its download at once
        await gate.Started;
        Assert.Equal(1, Rig.Feed.Requests);
        Assert.Equal("downloading", Rig.State.State);

        // Manual and automatic checks do not even ask the source; a newer offer from elsewhere is not taken.
        await Rig.Checks.CheckAsync(force: true);
        await Rig.Checks.AutoCheckAsync(atStart: true);
        Assert.Equal(1, Rig.Feed.Requests);
        Rig.Coordinator.OfferFound(Offer(NightlyB));
        Assert.Single(Rig.Host.Prepared);

        gate.Release();
        await Rig.Coordinator.DownloadCompletion;
        Assert.Single(Rig.Host.Prepared);
        Assert.False(Rig.Coordinator.BlocksChecks);
    }

    [Fact]
    public async Task A_ready_update_does_not_stop_the_check_for_a_newer_one()
    {
        Rig.Feed.Set(ReleaseFeed.Release(NightlyA));
        await Rig.CheckAsync();
        await Rig.Coordinator.DownloadCompletion;
        Assert.Equal("ready", Rig.State.State);

        Rig.Feed.Set(ReleaseFeed.Release(NightlyB), ReleaseFeed.Release(NightlyA));
        var status = await Rig.CheckAsync();

        Assert.Equal(2, Rig.Feed.Requests);
        Assert.Equal("v2099.1.7.2.2", status.Latest!.Version);
        await Rig.Coordinator.DownloadCompletion;
        Assert.Equal("ready", Rig.State.State);
        Assert.Equal("v2099.1.7.2.2", Rig.State.Version);
    }

    // ---------- failures ----------

    [Fact]
    public async Task A_failed_download_with_nothing_ready_is_failed_and_the_next_check_tries_again()
    {
        Rig.Feed.Set(ReleaseFeed.Release(NightlyA));
        var failing = Rig.Script(new IOException("No route to the release page."));
        await Rig.CheckAsync();
        failing.Release();
        await Rig.Coordinator.DownloadCompletion;

        var failed = Rig.State;
        Assert.Equal("failed", failed.State);
        Assert.Equal("v2099.1.5.1.1", failed.Version);
        Assert.Equal(ErrorCodes.UpdateDesktopDownloadFailed, failed.Error!.Code);
        Assert.Contains(failed.Error.ErrorId, failed.Error.Message);
        Assert.True(Rig.Coordinator.NeedsDownloadRetry);
        Assert.False(Rig.Coordinator.BlocksChecks);

        // The next due check finds the same offer and loads it again.
        await Rig.CheckAsync();
        await Rig.Coordinator.DownloadCompletion;
        Assert.Equal("ready", Rig.State.State);
        Assert.Equal(2, Rig.Host.Prepared.Count);
        Assert.Null(Rig.State.Error);
    }

    [Fact]
    public async Task The_retry_button_loads_the_failed_package_again_without_asking_the_source()
    {
        var failing = Rig.Script(new IOException("Disk full."));
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        failing.Release();
        await Rig.Coordinator.DownloadCompletion;
        Assert.Equal("failed", Rig.State.State);

        Assert.Null(Rig.Coordinator.Retry().Error);
        await Rig.Coordinator.DownloadCompletion;

        Assert.Equal("ready", Rig.State.State);
        Assert.Equal(0, Rig.Feed.Requests);
        Assert.Equal(2, Rig.Host.Prepared.Count);
    }

    [Fact]
    public async Task A_failed_download_disappears_when_the_update_is_no_longer_offered()
    {
        var failing = Rig.Script(new IOException("Disk full."));
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        failing.Release();
        await Rig.Coordinator.DownloadCompletion;

        Rig.Coordinator.OfferFound(null);

        Assert.Equal("idle", Rig.State.State);
        Assert.False(Rig.Coordinator.NeedsDownloadRetry);
    }

    [Fact]
    public async Task A_retry_without_a_failure_is_refused()
    {
        var idle = Rig.Coordinator.Retry();
        Assert.Equal(ErrorCodes.UpdateDesktopNoPackage, idle.Error!.Code);

        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Assert.Equal(ErrorCodes.UpdateDesktopNoPackage, Rig.Coordinator.Retry().Error!.Code);
    }

    public static TheoryData<Exception, string> Failures => new()
    {
        { new DesktopUpdateException(DesktopUpdateFailure.ChecksumFailed, "x"), ErrorCodes.UpdateDesktopChecksumFailed },
        { new DesktopUpdateException(DesktopUpdateFailure.NoPackage, "x"), ErrorCodes.UpdateDesktopNoPackage },
        { new DesktopUpdateException(DesktopUpdateFailure.DowngradeRefused, "x"), ErrorCodes.UpdateDesktopDowngradeRefused },
        { new DesktopUpdateException(DesktopUpdateFailure.DownloadFailed, "x"), ErrorCodes.UpdateDesktopDownloadFailed },
        // The installer library's own wording for a package that does not match its feed entry.
        { new InvalidOperationException("The downloaded file's checksum did not match."), ErrorCodes.UpdateDesktopChecksumFailed },
        { new InvalidOperationException("Update package is invalid."), ErrorCodes.UpdateDesktopChecksumFailed },
        { new HttpRequestException("The remote name could not be resolved."), ErrorCodes.UpdateDesktopDownloadFailed },
        { new IOException("Disk full."), ErrorCodes.UpdateDesktopDownloadFailed },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task What_the_program_throws_becomes_a_code_with_a_message_in_both_languages(Exception thrown, string code)
    {
        var failing = Rig.Script(thrown);
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        failing.Release();
        await Rig.Coordinator.DownloadCompletion;

        var de = Rig.Coordinator.Describe(UiLanguage.De).Error!;
        var en = Rig.Coordinator.Describe(UiLanguage.En).Error!;
        Assert.Equal(code, de.Code);
        Assert.Equal(code, en.Code);
        Assert.NotEqual(de.Message, en.Message);
        Assert.Contains(de.ErrorId, de.Message);
        Assert.Contains(en.ErrorId, en.Message);
        Assert.DoesNotContain("Beta", de.Message + en.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(thrown.GetType().Name, de.Details);
    }

    // ---------- never a downgrade ----------

    [Fact]
    public async Task An_offer_that_is_not_newer_than_the_installed_package_is_dropped()
    {
        // Installed: the nightly 2026.11.12-alpha.13.557 (version.txt of this test).
        Rig.Coordinator.OfferFound(Offer("v2026.11.12.13.557-nightly"));      // the same build
        Rig.Coordinator.OfferFound(Offer("v2026.11.12.12.999-nightly"));      // an older nightly of the same commit
        Rig.Coordinator.OfferFound(Offer("v2026.10.40.99.9999-nightly"));     // an older month
        await Rig.Coordinator.DownloadCompletion;
        Assert.Empty(Rig.Host.Prepared);
        Assert.Equal("idle", Rig.State.State);

        // A release of the same commit is above the nightly (the order of the app and of the installer library agree).
        Rig.Coordinator.OfferFound(Offer("v2026.11.12"));
        await Rig.Coordinator.DownloadCompletion;
        Assert.Single(Rig.Host.Prepared);
    }

    [Fact]
    public async Task A_release_build_never_takes_a_nightly_of_its_own_commit()
    {
        NewRig(build: "release", installation: "nightly");

        Rig.Coordinator.OfferFound(Offer("v2026.11.12.13.557-nightly"));
        await Rig.Coordinator.DownloadCompletion;

        Assert.Empty(Rig.Host.Prepared);
    }

    // ---------- restart ----------

    [Fact]
    public async Task The_restart_makes_the_backup_first_and_then_the_program_closes_and_installs()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        var order = new List<string>();
        Rig.Backup.OnCreate = () => order.Add("backup");
        Rig.Host.OnCloseAndApply = () => order.Add("apply");

        var outcome = await Rig.Coordinator.RestartAsync(confirmRunningWork: false, 7, "root", Ct);

        Assert.Null(outcome.Error);
        Assert.Equal(["backup", "apply"], order);
        Assert.Equal(["before-update"], Rig.Backup.Reasons);
        Assert.Equal(1, Rig.Host.CloseAndApplyCalls);
        // Closing now must not make a second backup, and no check or second restart goes on.
        Assert.True(Rig.Coordinator.BlocksChecks);
        Rig.Lifetime.StopApplication();
        Assert.Equal(["before-update"], Rig.Backup.Reasons);
        Assert.Equal(ErrorCodes.UpdateDesktopInProgress, (await Rig.Coordinator.RestartAsync(false, 7, "root", Ct)).Error!.Code);
    }

    [Fact]
    public async Task A_failed_backup_installs_nothing_and_the_restart_can_be_tried_again()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Rig.Backup.Failure = new BackupException(ErrorCodes.BackupFailed, Messages.Backups.Failed.With("ABCDEF0123"), "Disk error (Fehler-ID ABCDEF0123)");

        var outcome = await Rig.Coordinator.RestartAsync(false, 7, "root", Ct);

        Assert.Equal(ErrorCodes.UpdateDesktopBackupFailed, outcome.Error!.Code);
        Assert.Equal(StatusCodes.Status500InternalServerError, outcome.Error.Status);
        Assert.Equal("ABCDEF0123", outcome.ErrorId);
        Assert.Contains("ABCDEF0123", outcome.Error.Message.In(UiLanguage.De));
        Assert.Equal(0, Rig.Host.CloseAndApplyCalls);
        Assert.Equal("ready", Rig.State.State);
        Assert.False(Rig.Coordinator.BlocksChecks);

        Rig.Backup.Failure = null;
        Assert.Null((await Rig.Coordinator.RestartAsync(false, 7, "root", Ct)).Error);
        Assert.Equal(1, Rig.Host.CloseAndApplyCalls);
    }

    [Fact]
    public async Task A_program_that_cannot_close_reports_apply_failed_and_stays_ready()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Rig.Host.CloseAndApplyFailure = new InvalidOperationException("Simulated failure.");

        var outcome = await Rig.Coordinator.RestartAsync(false, 7, "root", Ct);

        Assert.Equal(ErrorCodes.UpdateDesktopApplyFailed, outcome.Error!.Code);
        Assert.Equal("ready", Rig.State.State);
        Assert.False(Rig.Coordinator.BlocksChecks);
    }

    [Fact]
    public async Task Running_bank_work_asks_for_a_confirmation_first()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Rig.Syncs.Create(userId: 1, connectionId: 1);
        Rig.Syncs.Create(userId: 2, connectionId: 2);

        var refused = await Rig.Coordinator.RestartAsync(false, 7, "root", Ct);

        Assert.Equal(ErrorCodes.UpdateDesktopRunningWork, refused.Error!.Code);
        Assert.Equal(StatusCodes.Status409Conflict, refused.Error.Status);
        Assert.Contains("2 Bankabfragen", refused.Error.Message.In(UiLanguage.De));
        Assert.Contains("2 bank syncs", refused.Error.Message.In(UiLanguage.En));
        Assert.Equal(0, Rig.Host.CloseAndApplyCalls);
        Assert.Empty(Rig.Backup.Reasons);

        Assert.Null((await Rig.Coordinator.RestartAsync(confirmRunningWork: true, 7, "root", Ct)).Error);
        Assert.Equal(1, Rig.Host.CloseAndApplyCalls);
    }

    [Fact]
    public async Task The_restart_needs_a_ready_package_and_waits_for_a_running_download()
    {
        var nothing = await Rig.Coordinator.RestartAsync(false, 7, "root", Ct);
        Assert.Equal(ErrorCodes.UpdateDesktopNoPackage, nothing.Error!.Code);

        var gate = Rig.Script();
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await gate.Started;
        var busy = await Rig.Coordinator.RestartAsync(false, 7, "root", Ct);
        Assert.Equal(ErrorCodes.UpdateDesktopInProgress, busy.Error!.Code);
        Assert.Equal(ErrorCodes.UpdateDesktopInProgress, Rig.Coordinator.Retry().Error!.Code);

        gate.Release();
        await Rig.Coordinator.DownloadCompletion;
        Assert.Equal(0, Rig.Host.CloseAndApplyCalls);
        Assert.Empty(Rig.Backup.Reasons);
    }

    // ---------- copies that cannot update ----------

    [Theory]
    [InlineData(DesktopUpdateSupport.NotInstalled, "not-installed")]
    [InlineData(DesktopUpdateSupport.Dev, "dev")]
    public async Task A_copy_that_cannot_update_itself_says_why_and_does_nothing(DesktopUpdateSupport support, string reason)
    {
        NewRig(support: support);

        Rig.Coordinator.OfferFound(Offer(NightlyA));
        var state = Rig.State;

        Assert.Equal("unsupported", state.State);
        Assert.Equal(reason, state.UnsupportedReason);
        Assert.Null(state.Version);
        Assert.Empty(Rig.Host.Prepared);
        Assert.Equal(ErrorCodes.UpdateDesktopNotSupported, Rig.Coordinator.Retry().Error!.Code);
        Assert.Equal(ErrorCodes.UpdateDesktopNotSupported, (await Rig.Coordinator.RestartAsync(false, 7, "root", Ct)).Error!.Code);
        Assert.Equal(ErrorCodes.UpdateDesktopNotSupported, (await Rig.Coordinator.SetApplyOnExitAsync(true, 7, "root")).Error!.Code);

        // No request to the release source, no dot: the status is "disabled" with the reason.
        Rig.Feed.Set(ReleaseFeed.Release(NightlyA));
        var status = await Rig.CheckAsync();
        await Rig.Checks.AutoCheckAsync(atStart: true);
        Assert.Equal(0, Rig.Feed.Requests);
        Assert.Equal("disabled", status.Status);
        Assert.Equal(reason, status.DisabledReason);
        Assert.False(status.UpdateAvailable);
        Assert.Equal("unsupported", status.Desktop!.State);
    }

    [Fact]
    public void A_development_build_is_unsupported_even_when_the_program_says_it_can_update()
    {
        NewRig(build: "dev");

        Assert.Equal("unsupported", Rig.State.State);
        Assert.Equal("dev", Rig.State.UnsupportedReason);
    }

    // ---------- the window ----------

    [Fact]
    public async Task The_check_of_the_schedule_start_runs_once_after_the_window_showed()
    {
        Rig.Feed.Set(ReleaseFeed.Release(NightlyA));
        Assert.False(Rig.Coordinator.WindowWasShown);

        await Rig.Coordinator.WindowShownAsync();
        await Rig.Coordinator.WindowShownAsync();

        Assert.True(Rig.Coordinator.WindowWasShown);
        Assert.Equal(1, Rig.Feed.Requests);
        await Rig.Coordinator.DownloadCompletion;
        Assert.Equal("ready", Rig.State.State);
    }

    [Fact]
    public async Task Manual_frequency_means_no_check_after_the_window_showed()
    {
        Rig.Feed.Set(ReleaseFeed.Release(NightlyA));
        Rig.StoreFrequency("manual");

        await Rig.Coordinator.WindowShownAsync();

        Assert.Equal(0, Rig.Feed.Requests);
        Assert.Equal("idle", Rig.State.State);
    }

    [Fact]
    public async Task A_failed_automatic_check_is_silent_and_leaves_the_update_state_alone()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Rig.Feed.Status = HttpStatusCode.ServiceUnavailable;

        await Rig.Checks.AutoCheckAsync(atStart: true);
        var status = await Rig.Checks.GetStatusAsync();

        // The check failed without a mark of its own: it says "automatic" (the page shows nothing), is not counted as a
        // check (no time of the last check) and does not touch the ready package.
        Assert.Equal("error", status.Status);
        Assert.Equal("automatic", status.ErrorSource);
        Assert.Null(status.CheckedAt);
        Assert.Equal("ready", status.Desktop!.State);
        Assert.Null(status.Desktop.NewerFailed);
        Assert.Null(status.Desktop.Error);
        Assert.Equal("ready", Rig.State.State);
    }
}
