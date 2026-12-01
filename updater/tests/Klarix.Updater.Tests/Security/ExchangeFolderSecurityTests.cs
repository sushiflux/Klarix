using System.Diagnostics;
using System.Text;
using Klarix.Api.Versioning;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;

namespace Klarix.Updater.Tests.Security;

// Pentest 2026-12-01: /update is shared with the app, so a compromised app (code running as the app's user) can put
// anything there. These tests pin what the updater does with two such plants:
//   - a FIFO under the request's name: claiming it must not block the request loop (before the fix the open() of the FIFO
//     hung forever, while the heartbeat kept saying "ready");
//   - a symbolic link at /update/runs: the copies of the run logs and the retention's deletions must not go through it
//     (before the fix the copy of every run log landed in the link's target, e.g. the host's backup folder).
// The Linux tests use the real file system; the others the in-memory fake.
public sealed class ExchangeFolderSecurityTests
{
    private const string OtherRun = "9b8f1c2d-3e4a-4b5c-8d6e-7f8091a2b3c4";

    // ---------- FIFO under the request's name (real file system, Linux only) ----------

    [Fact]
    public async Task A_fifo_planted_as_the_request_is_claimed_without_blocking_and_refused()
    {
        if (!OperatingSystem.IsLinux()) { Assert.Skip("FIFOs need Linux."); return; }
        using var dirs = new TempDirs();
        var options = dirs.Options();
        MakeFifo(options.RequestPath);

        var fs = new LocalFileSystem();
        var reader = new RequestReader(fs, new FakeClock(DateTime.UtcNow), options, new RunLog(fs, new FakeClock(DateTime.UtcNow), options, TextWriter.Null));
        var claim = Task.Run(reader.Claim);
        var finished = await Task.WhenAny(claim, Task.Delay(TimeSpan.FromSeconds(10)));

        if (finished != claim) Unblock(options.UpdateDir);   // let the stuck reader go before failing
        Assert.True(finished == claim, "Claiming a FIFO blocked the request loop.");
        var bytes = await claim;
        Assert.NotNull(bytes);
        Assert.Equal(Codes.RequestInvalid, reader.Check(bytes!).Refusal!.Code);
        // Nothing is left behind in the shared folder.
        Assert.DoesNotContain(Directory.GetFileSystemEntries(options.UpdateDir), e => Path.GetFileName(e) != "runs");
    }

    [Fact]
    public async Task Reading_a_fifo_returns_empty_instead_of_waiting_for_a_writer()
    {
        if (!OperatingSystem.IsLinux()) { Assert.Skip("FIFOs need Linux."); return; }
        using var dirs = new TempDirs();
        var fifo = Path.Combine(dirs.Root, "pipe");
        MakeFifo(fifo);
        var read = Task.Run(() => new LocalFileSystem().ReadAllBytes(fifo, 4096));
        var finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(10)));
        if (finished != read) await File.WriteAllTextAsync(fifo, "x");
        Assert.True(finished == read, "ReadAllBytes blocked on a FIFO.");
        Assert.Empty(await read);
    }

    // ---------- the gap between "look at the name" and "open" (real file system, Linux only) ----------
    // ReadAllBytes looks at the name once and then opens it. The file is opened non-blocking and without following links,
    // and judged by fstat on the open handle, so whatever the app swaps in at that moment (hook BeforeOpen) is harmless.

    [Fact]
    public async Task A_fifo_swapped_in_after_the_first_look_does_not_block_the_read()
    {
        if (!OperatingSystem.IsLinux()) { Assert.Skip("FIFOs need Linux."); return; }
        using var dirs = new TempDirs();
        var path = Path.Combine(dirs.Root, "request.json");
        File.WriteAllText(path, "{}");   // a regular, non-empty file when the name is looked at
        var fs = new LocalFileSystem { BeforeOpen = p => { File.Delete(p); MakeFifo(p); } };

        var read = Task.Run(() => fs.ReadAllBytes(path, 4096));
        var finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(10)));
        if (finished != read) await File.WriteAllTextAsync(path, "x");   // let the stuck reader go before failing
        Assert.True(finished == read, "ReadAllBytes blocked on a FIFO that appeared after the first look.");
        Assert.Empty(await read);
    }

    [Fact]
    public void A_link_swapped_in_after_the_first_look_is_not_followed()
    {
        if (!OperatingSystem.IsLinux()) { Assert.Skip("Symbolic links of this test need Linux."); return; }
        using var dirs = new TempDirs();
        var secret = Path.Combine(dirs.Root, "secret.txt");
        File.WriteAllText(secret, "not for the request loop");
        var path = Path.Combine(dirs.Root, "request.json");
        File.WriteAllText(path, "{}");
        var fs = new LocalFileSystem { BeforeOpen = p => { File.Delete(p); File.CreateSymbolicLink(p, secret); } };

        Assert.Throws<SymlinkRefusedException>(() => fs.ReadAllBytes(path, 4096));
    }

    [Fact]
    public void A_folder_swapped_in_after_the_first_look_reads_as_empty()
    {
        if (!OperatingSystem.IsLinux()) { Assert.Skip("Needs Linux."); return; }
        using var dirs = new TempDirs();
        var path = Path.Combine(dirs.Root, "request.json");
        File.WriteAllText(path, "{}");
        var fs = new LocalFileSystem { BeforeOpen = p => { File.Delete(p); Directory.CreateDirectory(p); } };

        Assert.Empty(fs.ReadAllBytes(path, 4096));
    }

    [Fact]
    public void A_regular_file_is_read_whole_and_the_size_limit_holds_on_the_open_handle()
    {
        if (!OperatingSystem.IsLinux()) { Assert.Skip("Needs Linux."); return; }
        using var dirs = new TempDirs();
        var path = Path.Combine(dirs.Root, "request.json");
        File.WriteAllText(path, "0123456789");
        var fs = new LocalFileSystem();

        Assert.Equal("0123456789"u8.ToArray(), fs.ReadAllBytes(path, 10));
        Assert.Throws<FileTooLargeException>(() => fs.ReadAllBytes(path, 9));
        Assert.Throws<FileNotFoundException>(() => fs.ReadAllBytes(Path.Combine(dirs.Root, "missing.json"), 10));

        // Grown after the first look: the size of the open handle counts, and the file is refused.
        var growing = new LocalFileSystem { BeforeOpen = p => File.AppendAllText(p, new string('x', 100)) };
        Assert.Throws<FileTooLargeException>(() => growing.ReadAllBytes(path, 50));
    }

    [Fact]
    public void A_file_of_another_user_is_refused()
    {
        // Only meaningful as root (chown to a foreign user); the test containers run as root.
        if (!OperatingSystem.IsLinux() || UnixFile.EffectiveUid != 0) { Assert.Skip("Needs Linux and root to give a file to another user."); return; }
        using var dirs = new TempDirs();
        var path = Path.Combine(dirs.Root, "request.json");
        File.WriteAllText(path, "{}");
        using (var p = Process.Start(new ProcessStartInfo("chown", ["12345:12345", path]) { UseShellExecute = false })!)
        {
            p.WaitForExit();
            Assert.Equal(0, p.ExitCode);
        }

        var e = Assert.Throws<IOException>(() => new LocalFileSystem().ReadAllBytes(path, 4096));
        Assert.Contains("another user", e.Message);
    }

    // ---------- symbolic link at /update/runs (real file system, Linux only) ----------

    [Fact]
    public void A_linked_runs_folder_is_replaced_and_no_log_copy_reaches_its_target()
    {
        if (!OperatingSystem.IsLinux()) { Assert.Skip("Symbolic links of this test need Linux."); return; }
        using var dirs = new TempDirs();
        var options = dirs.Options();
        var elsewhere = Directory.CreateDirectory(Path.Combine(dirs.Root, "elsewhere")).FullName;   // stands for /backups
        Directory.Delete(options.PublicRunsDir);
        Directory.CreateSymbolicLink(options.PublicRunsDir, elsewhere);

        var fs = new LocalFileSystem();
        var log = new RunLog(fs, new FakeClock(DateTime.UtcNow), options, TextWriter.Null);
        var runId = UpdateProtocol.NewRequestId();
        Directory.CreateDirectory(Path.Combine(options.RunsDir, runId));   // the run's record folder, as UpdateRun creates it
        log.BeginRun(runId);
        log.Info("Schritt Vorabprüfung ...");

        Assert.Empty(Directory.GetFileSystemEntries(elsewhere));
        Assert.Null(new DirectoryInfo(options.PublicRunsDir).LinkTarget);
        Assert.True(File.Exists(Path.Combine(options.PublicRunsDir, runId + ".log")));

        // A link planted again in the middle of the run: no copy goes through it.
        Directory.Delete(options.PublicRunsDir, recursive: true);
        Directory.CreateSymbolicLink(options.PublicRunsDir, elsewhere);
        log.Info("Schritt Release-Liste ...");
        log.EndRun();
        Assert.Empty(Directory.GetFileSystemEntries(elsewhere));
    }

    // ---------- symbolic link at /update/runs (fake file system, every platform) ----------

    [Fact]
    public void A_run_replaces_a_linked_runs_folder_before_it_writes_the_first_copy()
    {
        var s = new Scenario();
        var throughLink = new List<string>();
        var validate = s.Fs.OnWrite;
        s.Fs.OnWrite = (path, bytes) =>
        {
            validate?.Invoke(path, bytes);
            if (path.StartsWith("/update/runs/", StringComparison.Ordinal) && s.Fs.IsSymlink("/update/runs")) throughLink.Add(path);
        };
        s.Fs.DeleteDirectory("/update/runs");
        s.Fs.PutDirectoryLink("/update/runs");
        var services = s.Services();

        services.Log.BeginRun(UpdateProtocol.NewRequestId());
        services.Log.Info("Schritt Vorabprüfung ...");

        Assert.Empty(throughLink);
        Assert.False(s.Fs.IsSymlink("/update/runs"));
        Assert.Contains("symbolischer Link", s.Stdout.ToString());
    }

    [Fact]
    public void A_link_planted_during_a_run_gets_no_copy_and_no_deletion()
    {
        var s = new Scenario();
        var services = s.Services();
        var runId = UpdateProtocol.NewRequestId();
        services.Log.BeginRun(runId);

        // The link's target already holds a file of the updater's naming scheme (e.g. in /backups).
        s.Fs.Put($"/update/runs/{OtherRun}.log", "fremde Datei");
        s.Fs.PutDirectoryLink("/update/runs");
        var throughLink = new List<string>();
        s.Fs.OnWrite = (path, _) => { if (path.StartsWith("/update/runs/", StringComparison.Ordinal)) throughLink.Add(path); };

        services.Log.Info("Schritt Image laden ...");
        new Retention(services).PruneRuns(runId);

        Assert.Empty(throughLink);
        Assert.Equal("fremde Datei", s.Fs.Text($"/update/runs/{OtherRun}.log"));
    }

    // ---------- helpers ----------

    private static void MakeFifo(string path)
    {
        using var p = Process.Start(new ProcessStartInfo("mkfifo", [path]) { UseShellExecute = false })!;
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    // Opens every FIFO left in the folder for writing, so a reader stuck in open() returns (only when the test failed).
    private static void Unblock(string dir)
    {
        foreach (var f in Directory.GetFiles(dir))
            try { using var w = new FileStream(f, FileMode.Open, FileAccess.Write); } catch (IOException) { }
    }

    private sealed class TempDirs : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("klarix-updater-sec-").FullName;

        public UpdaterOptions Options()
        {
            var o = new UpdaterOptions
            {
                UpdateDir = Path.Combine(Root, "update"),
                StateDir = Path.Combine(Root, "state"),
                BackupDir = Path.Combine(Root, "backups"),
            };
            foreach (var d in new[] { o.UpdateDir, o.StateDir, o.BackupDir, o.RunsDir, o.PublicRunsDir }) Directory.CreateDirectory(d);
            return o;
        }

        public void Dispose()
        {
            try { Directory.Delete(Root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
