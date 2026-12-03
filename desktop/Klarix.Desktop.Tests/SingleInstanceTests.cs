using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Tests;

public sealed class SingleInstanceTests
{
    [Fact]
    public void The_id_names_product_and_mode()
    {
        Assert.Equal("Klarix.Desktop", SingleInstance.Id(dev: false));
        Assert.Equal("Klarix.Desktop.Dev", SingleInstance.Id(dev: true));
        Assert.Equal("Klarix.Desktop", SingleInstance.Id(dev: false, "  "));
    }

    [Fact]
    public void A_data_folder_gets_its_own_stable_id_without_regard_to_case_or_a_trailing_separator()
    {
        var one = SingleInstance.Id(false, @"C:\Temp\Data One");
        Assert.Equal(one, SingleInstance.Id(false, @"c:\temp\data one\"));
        Assert.Equal(one, SingleInstance.Id(false, @"C:\Temp\x\..\Data One"));
        Assert.NotEqual(one, SingleInstance.Id(false, @"C:\Temp\Data Two"));
        Assert.NotEqual(one, SingleInstance.Id(true, @"C:\Temp\Data One"));
        Assert.StartsWith("Klarix.Desktop.", one);
    }

    [Fact]
    public void A_second_start_of_the_same_folder_gets_nothing_and_a_free_one_is_taken_again_after_dispose()
    {
        using var temp = new TempFolder();
        using var first = SingleInstance.TryAcquire(dev: false, temp.Path);
        Assert.NotNull(first);
        // The mutex is owned per thread: the second attempt comes from another thread, as a second process would
        SingleInstance? second = null;
        var thread = new Thread(() => second = SingleInstance.TryAcquire(dev: false, temp.Path));
        thread.Start();
        thread.Join();
        Assert.Null(second);

        first!.Dispose();
        SingleInstance? third = null;
        var again = new Thread(() => third = SingleInstance.TryAcquire(dev: false, temp.Path));
        again.Start();
        again.Join();
        Assert.NotNull(third);
        third!.Dispose();
    }

    [Fact]
    public void Another_data_folder_does_not_block()
    {
        using var one = new TempFolder();
        using var two = new TempFolder();
        using var a = SingleInstance.TryAcquire(false, one.Path);
        SingleInstance? b = null;
        var thread = new Thread(() => b = SingleInstance.TryAcquire(false, two.Path));
        thread.Start();
        thread.Join();
        Assert.NotNull(a);
        Assert.NotNull(b);
        b!.Dispose();
    }

    [Fact]
    public void The_show_command_reaches_the_running_copy()
    {
        using var temp = new TempFolder();
        using var running = SingleInstance.TryAcquire(false, temp.Path)!;
        using var shown = new ManualResetEventSlim();
        running.Listen(() => { shown.Set(); return true; });
        Assert.True(SingleInstance.SignalRunning(false, temp.Path));
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        // And again: the pipe is created anew after every command
        shown.Reset();
        Assert.True(SingleInstance.SignalRunning(false, temp.Path));
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }
    [Fact]
    public void A_closing_copy_declines_the_request_so_the_second_start_knows_it_was_not_shown()
    {
        using var temp = new TempFolder();
        using var running = SingleInstance.TryAcquire(false, temp.Path)!;
        running.Listen(() => false);
        Assert.False(SingleInstance.SignalRunning(false, temp.Path));
    }

    [Fact]
    public void Mutex_and_pipe_names_are_scoped_to_user_and_session()
    {
        var a = SingleInstance.Scoped("Klarix.Desktop", "S-1-5-21-1-2-3-1001", 1);
        Assert.Equal("Klarix.Desktop.S-1-5-21-1-2-3-1001.S1", a);
        // Another account, or another session of the same account, gets another name
        Assert.NotEqual(a, SingleInstance.Scoped("Klarix.Desktop", "S-1-5-21-1-2-3-1002", 1));
        Assert.NotEqual(a, SingleInstance.Scoped("Klarix.Desktop", "S-1-5-21-1-2-3-1001", 2));
        // The id part (mode, data folder) stays in front
        Assert.StartsWith("Klarix.Desktop.Dev.", SingleInstance.Scoped("Klarix.Desktop.Dev", "S-1-5-18", 0));
        // No SID known: a fixed fallback, and never a character a pipe or mutex name cannot hold
        Assert.Equal("Klarix.Desktop.nouser.S3", SingleInstance.Scoped("Klarix.Desktop", null, 3));
        Assert.DoesNotContain('\\', SingleInstance.Scoped("Klarix.Desktop", @"DOMAIN\user", 1));
    }

    private sealed class Fake;

    [Fact]
    public void A_free_instance_starts_without_asking_anyone()
    {
        var mine = new Fake();
        var (instance, outcome) = SingleInstance.Handover(() => mine, () => throw new InvalidOperationException("no signal"),
            _ => throw new InvalidOperationException("no wait"), TimeSpan.FromSeconds(1));
        Assert.Same(mine, instance);
        Assert.Equal(SingleInstance.HandoverOutcome.Started, outcome);
    }

    [Fact]
    public void A_running_copy_that_takes_the_request_ends_this_start_without_waiting()
    {
        var (instance, outcome) = SingleInstance.Handover<Fake>(() => null, () => true, _ => throw new InvalidOperationException("no wait"), TimeSpan.FromSeconds(1));
        Assert.Null(instance);
        Assert.Equal(SingleInstance.HandoverOutcome.ShownRunning, outcome);
    }

    [Fact]
    public void A_closing_copy_is_waited_for_a_bounded_time_and_the_start_then_runs()
    {
        var mine = new Fake();
        TimeSpan? waited = null;
        var (instance, outcome) = SingleInstance.Handover<Fake>(() => null, () => false, w => { waited = w; return mine; }, TimeSpan.FromSeconds(7));
        Assert.Same(mine, instance);
        Assert.Equal(SingleInstance.HandoverOutcome.Started, outcome);
        Assert.Equal(TimeSpan.FromSeconds(7), waited);
    }

    [Fact]
    public void A_copy_that_never_lets_go_ends_the_start_after_the_wait()
    {
        var (instance, outcome) = SingleInstance.Handover<Fake>(() => null, () => false, _ => null, TimeSpan.FromSeconds(1));
        Assert.Null(instance);
        Assert.Equal(SingleInstance.HandoverOutcome.GaveUp, outcome);
        Assert.InRange(SingleInstance.HandoverWait, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void A_start_waits_on_the_real_mutex_until_the_closing_copy_lets_go()
    {
        using var temp = new TempFolder();
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        // The mutex belongs to the thread that took it, as the old process's main thread owns its own
        var old = new Thread(() =>
        {
            using var running = SingleInstance.TryAcquire(false, temp.Path);
            held.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        });
        old.Start();
        Assert.True(held.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        // Without a wait the second start is refused, with one it gets the instance once the old copy ends
        Assert.Null(SingleInstance.TryAcquire(false, temp.Path));
        var releaser = new Thread(() => { Thread.Sleep(300); release.Set(); });
        releaser.Start();
        using var waiter = SingleInstance.TryAcquire(false, temp.Path, TimeSpan.FromSeconds(5));
        Assert.NotNull(waiter);
        old.Join();
        releaser.Join();
    }
}
