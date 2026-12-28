using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Tests;

[Collection("Process state")]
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
        running.Listen(temp.File("instance.json"), () => { shown.Set(); return true; });
        Assert.Equal(SingleInstance.SignalResult.Shown, SingleInstance.SignalRunning(temp.File("instance.json")));
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        // And again: the same pipe takes the next request
        shown.Reset();
        Assert.Equal(SingleInstance.SignalResult.Shown, SingleInstance.SignalRunning(temp.File("instance.json")));
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }
    [Fact]
    public void A_closing_copy_declines_the_request_so_the_second_start_knows_it_was_not_shown()
    {
        using var temp = new TempFolder();
        using var running = SingleInstance.TryAcquire(false, temp.Path)!;
        running.Listen(temp.File("instance.json"), () => false);
        Assert.Equal(SingleInstance.SignalResult.Closing, SingleInstance.SignalRunning(temp.File("instance.json")));
    }

    [Fact]
    public void The_mutex_name_is_scoped_to_user_and_session()
    {
        var a = SingleInstance.Scoped("Klarix.Desktop", "S-1-5-21-1-2-3-1001", 1);
        Assert.Equal("Klarix.Desktop.S-1-5-21-1-2-3-1001.S1", a);
        // Another account, or another session of the same account, gets another name
        Assert.NotEqual(a, SingleInstance.Scoped("Klarix.Desktop", "S-1-5-21-1-2-3-1002", 1));
        Assert.NotEqual(a, SingleInstance.Scoped("Klarix.Desktop", "S-1-5-21-1-2-3-1001", 2));
        // The id part (mode, data folder) stays in front
        Assert.StartsWith("Klarix.Desktop.Dev.", SingleInstance.Scoped("Klarix.Desktop.Dev", "S-1-5-18", 0));
        // No SID known: a fixed fallback, and never a character a mutex name cannot hold
        Assert.Equal("Klarix.Desktop.nouser.S3", SingleInstance.Scoped("Klarix.Desktop", null, 3));
        Assert.DoesNotContain('\\', SingleInstance.Scoped("Klarix.Desktop", @"DOMAIN\user", 1));
    }

    private sealed class Fake;

    [Fact]
    public void A_free_instance_starts_without_asking_anyone()
    {
        var mine = new Fake();
        var (instance, outcome) = SingleInstance.Handover(() => mine, () => throw new InvalidOperationException("no signal"),
            _ => throw new InvalidOperationException("no wait"));
        Assert.Same(mine, instance);
        Assert.Equal(SingleInstance.HandoverOutcome.Started, outcome);
    }

    [Fact]
    public void A_running_copy_that_takes_the_request_ends_this_start_without_waiting()
    {
        var (instance, outcome) = SingleInstance.Handover<Fake>(() => null, () => SingleInstance.SignalResult.Shown, _ => throw new InvalidOperationException("no wait"));
        Assert.Null(instance);
        Assert.Equal(SingleInstance.HandoverOutcome.ShownRunning, outcome);
    }

    [Fact]
    public void A_closing_copy_is_waited_for_a_bounded_time_and_the_start_then_runs()
    {
        var mine = new Fake();
        TimeSpan? waited = null;
        var (instance, outcome) = SingleInstance.Handover<Fake>(() => null, () => SingleInstance.SignalResult.Closing, w => { waited = w; return mine; });
        Assert.Same(mine, instance);
        Assert.Equal(SingleInstance.HandoverOutcome.Started, outcome);
        Assert.Equal(SingleInstance.HandoverWait, waited);
    }

    [Fact]
    public void A_copy_that_never_lets_go_ends_the_start_after_the_wait()
    {
        var (instance, outcome) = SingleInstance.Handover<Fake>(() => null, () => SingleInstance.SignalResult.Closing, _ => null);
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

    [Fact]
    public void A_start_that_finds_nobody_waits_only_briefly_and_then_runs_without_the_instance()
    {
        TimeSpan? waited = null;
        var (instance, outcome) = SingleInstance.Handover<Fake>(() => null, () => SingleInstance.SignalResult.NobodyThere, w => { waited = w; return null; });
        Assert.Null(instance);
        Assert.Equal(SingleInstance.HandoverOutcome.StartUnguarded, outcome);
        Assert.InRange(waited!.Value, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void The_pipe_has_a_new_random_name_every_time_and_only_this_user_can_read_it()
    {
        using var temp = new TempFolder();
        var file = temp.File("instance.json");
        var names = new List<string>();
        for (var run = 0; run < 2; run++)
        {
            using var running = SingleInstance.TryAcquire(false, temp.Path)!;
            running.Listen(file, () => true);
            names.Add(WaitForAddress(file).Pipe);
            var security = new FileInfo(file).GetAccessControl();
            Assert.True(security.AreAccessRulesProtected);
            Assert.All(security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>(), rule => Assert.Equal(WindowsIdentity.GetCurrent().User, rule.IdentityReference));
            Assert.False(LowIntegrity.CanRead(file));
            running.Dispose();
            Assert.False(File.Exists(file), "a closed program leaves no address behind");
        }
        Assert.NotEqual(names[0], names[1]);
    }

    [Fact]
    public void The_pipe_cannot_be_taken_over_or_occupied()
    {
        using var temp = new TempFolder();
        using var running = SingleInstance.TryAcquire(false, temp.Path)!;
        running.Listen(temp.File("instance.json"), () => true);
        var name = WaitForAddress(temp.File("instance.json")).Pipe;
        // Between two requests the name stays taken
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(SingleInstance.SignalResult.Shown, SingleInstance.SignalRunning(temp.File("instance.json")));
            Assert.ThrowsAny<Exception>(() => new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances).Dispose());
        }
        // A sandboxed process of the same user does not even get a connection for reading
        Assert.Throws<UnauthorizedAccessException>(() => LowIntegrity.Run(() =>
        {
            using var client = new NamedPipeClientStream(".", name, PipeDirection.In);
            client.Connect(1000);
            return 0;
        }));
        // A client that connects and says nothing only delays the next one
        using var silent = new NamedPipeClientStream(".", name, PipeDirection.InOut);
        silent.Connect(1000);
        Assert.Equal(SingleInstance.SignalResult.Shown, SingleInstance.SignalRunning(temp.File("instance.json")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_squatted_mutex_name_neither_blocks_the_start_nor_the_handover(bool lowIntegrity)
    {
        using var temp = new TempFolder();
        var name = @"Local\" + SingleInstance.Scoped(SingleInstance.Id(false, temp.Path), WindowsIdentity.GetCurrent().User!.Value, Process.GetCurrentProcess().SessionId);
        using var squatter = lowIntegrity ? LowIntegrity.Run(() => new Mutex(true, name)) : new Mutex(true, name);
        var file = temp.File("instance.json");

        (SingleInstance? Instance, SingleInstance.HandoverOutcome Outcome) Start() => SingleInstance.Handover(
            () => SingleInstance.TryAcquire(false, temp.Path), () => SingleInstance.SignalRunning(file, TimeSpan.FromSeconds(1)), wait => SingleInstance.TryAcquire(false, temp.Path, wait));

        var clock = Stopwatch.StartNew();
        Assert.Equal((null, SingleInstance.HandoverOutcome.StartUnguarded), Start());
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"a stranger's mutex is not waited for ({clock.Elapsed})");

        using var running = SingleInstance.Unguarded();
        running.Listen(file, () => true);
        WaitForAddress(file);
        Assert.Equal((null, SingleInstance.HandoverOutcome.ShownRunning), Start());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_running_copy_is_found_again_after_another_copy_took_over_the_address_file(bool crashed)
    {
        using var temp = new TempFolder();
        var file = temp.File("instance.json");
        using var running = SingleInstance.Unguarded();
        running.Listen(file, () => true);
        var mine = WaitForAddress(file);
        if (crashed)
        {
            // What a killed copy leaves behind: the address of a process that is gone
            File.WriteAllText(file, JsonSerializer.Serialize(new SingleInstance.Address(mine.Pipe[..^4] + "0000", int.MaxValue)));
        }
        else
        {
            using var second = SingleInstance.Unguarded();
            second.Listen(file, () => false);
            var clock = Stopwatch.StartNew();
            while (SingleInstance.ReadAddress(file) == mine && clock.Elapsed < TimeSpan.FromSeconds(5)) Thread.Sleep(20);
        }
        // Within the time a second start looks for it
        Assert.Equal(SingleInstance.SignalResult.Shown, SingleInstance.SignalRunning(file));
        Assert.Equal(mine, SingleInstance.ReadAddress(file));
    }

    [Fact]
    public async Task A_pipe_of_another_process_than_the_one_in_the_file_is_told_nothing()
    {
        using var temp = new TempFolder();
        var name = $"Klarix.Desktop.{Guid.NewGuid():N}".ToUpperInvariant().Replace("KLARIX.DESKTOP", "Klarix.Desktop");
        await using var stranger = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var connected = stranger.WaitForConnectionAsync(TestContext.Current.CancellationToken);
        File.WriteAllText(temp.File("instance.json"), JsonSerializer.Serialize(new SingleInstance.Address(name, Environment.ProcessId + 4)));

        Assert.Equal(SingleInstance.SignalResult.NobodyThere, SingleInstance.SignalRunning(temp.File("instance.json"), TimeSpan.FromSeconds(1)));

        await connected;
        Assert.Equal(0, await stranger.ReadAsync(new byte[8], TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Another_program_behind_the_pipe_is_not_taken_for_klarix()
    {
        using var temp = new TempFolder();
        var name = $"Klarix.Desktop.{Convert.ToHexString(Guid.NewGuid().ToByteArray())}";
        var script = $"$p = New-Object IO.Pipes.NamedPipeServerStream('{name}', 'InOut', 1); 'ready'; $p.WaitForConnection(); $p.WriteByte(107); Start-Sleep 30";
        using var stranger = Process.Start(new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", script]) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        try
        {
            Assert.Equal("ready", stranger.StandardOutput.ReadLine());
            File.WriteAllText(temp.File("instance.json"), JsonSerializer.Serialize(new SingleInstance.Address(name, stranger.Id)));
            Assert.Equal(SingleInstance.SignalResult.NobodyThere, SingleInstance.SignalRunning(temp.File("instance.json"), TimeSpan.FromSeconds(1)));
        }
        finally
        {
            stranger.Kill();
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("garbage")]
    [InlineData("""{"Pipe":null,"ProcessId":1}""")]
    [InlineData("""{"Pipe":"some\\other.pipe","ProcessId":1}""")]
    public void A_damaged_address_file_counts_as_nobody(string content)
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.File("instance.json"), content);
        Assert.Null(SingleInstance.ReadAddress(temp.File("instance.json")));
        Assert.Equal(SingleInstance.SignalResult.NobodyThere, SingleInstance.SignalRunning(temp.File("instance.json"), TimeSpan.Zero));
    }

    [Fact]
    public void A_channel_that_cannot_be_opened_is_logged_once_and_does_not_hold_up_the_end()
    {
        using var temp = new TempFolder();
        DesktopLog.Init(temp.File("logs"));
        File.WriteAllText(temp.File("blocked"), "x");
        using (var running = SingleInstance.TryAcquire(false, temp.Path)!)
        {
            running.Listen(Path.Combine(temp.File("blocked"), "instance.json"), () => true);
            // Long enough for several attempts (after 0, 0.5 and 1.5 seconds)
            Thread.Sleep(2500);
        }
        Assert.Single(File.ReadAllLines(DesktopLog.File!), line => line.Contains("Befehlskanal"));
    }

    private static SingleInstance.Address WaitForAddress(string file)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (SingleInstance.ReadAddress(file) is { } address) return address;
            Thread.Sleep(20);
        }
        throw new TimeoutException("the running copy did not name its pipe");
    }
}
