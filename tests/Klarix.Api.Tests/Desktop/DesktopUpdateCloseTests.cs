using System.Collections.Concurrent;
using Klarix.Api.Desktop;
using Klarix.Api.Tests.Support;
using static Klarix.Api.Tests.Desktop.DesktopUpdateRig;

namespace Klarix.Api.Tests.Desktop;

// The close of the program with a scheduled update ("install on close"): the backup must not block a thread that has a
// synchronization context (the window's UI thread), must also be made when a "Jetzt neu starten" backup was cut off, and the
// host's flag must always end up equal to what the coordinator says is scheduled.
[Collection(BaseDirectoryCollection.Name)]
public sealed class DesktopUpdateCloseTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BaseDirFile _version = new("version.txt", RunningFile);
    private DesktopUpdateRig? _rig;

    private DesktopUpdateRig Rig => _rig ??= new DesktopUpdateRig();

    public void Dispose()
    {
        _rig?.Dispose();
        _version.Dispose();
    }

    private async Task ScheduleAsync()
    {
        Rig.Coordinator.OfferFound(Offer(NightlyA));
        await Rig.Coordinator.DownloadCompletion;
        Assert.Null((await Rig.Coordinator.SetApplyOnExitAsync(true, 1, "root")).Error);
    }

    [Fact]
    public async Task The_exit_backup_does_not_deadlock_on_a_thread_with_a_synchronization_context()
    {
        await ScheduleAsync();
        // The pause makes the backup finish on another thread, so its continuation is posted back to the caller's context,
        // which is what the real backup (file reads, hashing) does on the window's UI thread.
        Rig.Backup.Pause = TimeSpan.FromMilliseconds(30);
        using var ui = new SingleThreadContext();

        var closed = ui.RunAsync(Rig.Lifetime.StopApplication);

        Assert.Same(closed, await Task.WhenAny(closed, Task.Delay(TimeSpan.FromSeconds(10), Ct)));
        await closed;
        Assert.Equal([DesktopUpdateCoordinator.BackupReason], Rig.Backup.Reasons);
        Assert.True(Rig.Host.ApplyOnExit);
    }

    [Fact]
    public async Task A_failed_exit_backup_withdraws_the_wish_also_on_a_thread_with_a_synchronization_context()
    {
        await ScheduleAsync();
        Rig.Backup.Pause = TimeSpan.FromMilliseconds(30);
        Rig.Backup.Failure = new InvalidOperationException("Simulated backup failure.");
        using var ui = new SingleThreadContext();

        var closed = ui.RunAsync(Rig.Lifetime.StopApplication);

        Assert.Same(closed, await Task.WhenAny(closed, Task.Delay(TimeSpan.FromSeconds(10), Ct)));
        await closed;
        Assert.False(Rig.Host.ApplyOnExit);
        Assert.Equal([true, false], Rig.Host.ApplyOnExitCalls);
    }

    [Fact]
    public async Task Closing_while_the_restart_backup_still_runs_makes_its_own_backup_so_the_scheduled_install_has_one()
    {
        await ScheduleAsync();
        Rig.Backup.HoldFirstCall = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var restart = Rig.Coordinator.RestartAsync(false, 7, "root", request.Token);
        await UntilAsync(() => Rig.Backup.Calls == 1);

        // The window is closed while the restart's backup is still copying.
        Rig.Lifetime.StopApplication();

        // The close made a backup of its own: the host may install on close and a backup exists.
        Assert.Equal([DesktopUpdateCoordinator.BackupReason], Rig.Backup.Reasons);
        Assert.True(Rig.Host.ApplyOnExit);

        // The server stop aborts the request; the restart reports its failure and nothing was applied by it.
        await request.CancelAsync();
        Assert.NotNull((await restart).Error);
        Assert.Equal(0, Rig.Host.CloseAndApplyCalls);
    }

    [Fact]
    public async Task Two_requests_for_the_wish_that_overlap_leave_the_host_where_the_coordinator_is()
    {
        await ScheduleAsync();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var calls = 0;
        // The first call to the host is held back until a second request has been made.
        Rig.Host.OnApplyOnExit = _ =>
        {
            if (Interlocked.Increment(ref calls) != 1) return;
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        };

        var takeBack = Task.Run(() => Rig.Coordinator.SetApplyOnExitAsync(false, 1, "root"), Ct);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10), Ct));
        var scheduleAgain = Task.Run(() => Rig.Coordinator.SetApplyOnExitAsync(true, 1, "root"), Ct);
        await Task.WhenAny(scheduleAgain, Task.Delay(300, Ct));
        release.Set();
        Assert.Null((await takeBack).Error);
        Assert.Null((await scheduleAgain).Error);

        // The later request is also the later one for the host: both say "scheduled".
        Assert.Equal("scheduled", Rig.State.State);
        Assert.True(Rig.Host.ApplyOnExit);
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("The condition did not become true.");
            await Task.Delay(10, Ct);
        }
    }

    // A thread with its own synchronization context that runs posted work one item at a time, like the UI thread of a window.
    // A background thread: a test that blocks it (the bug) must not keep the test process alive.
    private sealed class SingleThreadContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];

        public SingleThreadContext() =>
            new Thread(Loop) { IsBackground = true, Name = "test-ui-thread" }.Start();

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public Task RunAsync(Action action)
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _queue.Add((_ =>
            {
                try { action(); done.SetResult(); }
                catch (Exception ex) { done.SetException(ex); }
            }, null));
            return done.Task;
        }

        private void Loop()
        {
            SetSynchronizationContext(this);
            foreach (var (callback, state) in _queue.GetConsumingEnumerable()) callback(state);
        }

        public void Dispose() => _queue.CompleteAdding();
    }
}
