using Klarix.Api.Data.Models;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Klarix.Api.Tests.Sqlite;

// An earlier measurement saw the write-ahead log grow to 1 GB under steady load. With journal_size_limit and the
// checkpoint service it stays small: 30 s of the measured load (one writer with blocks of 2,000 bookings like a bank sync,
// four readers, two small writers), checkpoints as the service runs them, then the next checkpoint leaves at most 64 MiB.
[Trait("Category", "Slow")]
public class WalGrowthTests
{
    [Fact]
    public async Task The_write_ahead_log_stays_small_under_sustained_load()
    {
        var ct = TestContext.Current.CancellationToken;
        using var dir = new TempDir();
        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync());
        var checkpoint = harness.Services.GetRequiredService<WalCheckpointService>();

        int userId;
        await using (var db = harness.Context())
        {
            var user = new ApplicationUser { Username = "load", NormalizedUsername = "LOAD", DisplayName = "Load", Role = "Benutzer", PasswordHash = "x" };
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            userId = user.Id;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(TimeSpan.FromSeconds(30));
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        long maxWal = 0;

        async Task Loop(Func<Task> step)
        {
            while (!stop.IsCancellationRequested)
            {
                try { await step(); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                catch (Exception ex) { errors.Enqueue(ex); }
            }
        }

        var bulk = Loop(async () =>
        {
            await using var db = harness.Context();
            var date = DateTime.UtcNow.Date;
            for (var i = 0; i < 2000; i++)
                db.Transactions.Add(new Transaction { UserId = userId, Amount = -(i % 97 + 0.99m), Description = "Lastbuchung " + i, Date = date.AddDays(-(i % 400)) });
            await db.SaveChangesAsync(CancellationToken.None);
        });
        var readers = Enumerable.Range(0, 4).Select(_ => Loop(async () =>
        {
            await using var db = harness.Context();
            await db.Transactions.Where(t => t.UserId == userId).SumAsync(t => t.Amount, CancellationToken.None);
            await db.Transactions.Where(t => t.UserId == userId).OrderByDescending(t => t.Date).Take(50).ToListAsync(CancellationToken.None);
        })).ToList();
        var small = Enumerable.Range(0, 2).Select(n => Loop(async () =>
        {
            await using var db = harness.Context();
            db.ActivityLogs.Add(new ActivityLog { Username = "load", Action = "LoadTest", Category = "Data", Detail = "Schreiber " + n });
            await db.SaveChangesAsync(CancellationToken.None);
            await Task.Delay(20, CancellationToken.None);
        })).ToList();
        var checkpoints = Loop(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(3), stop.Token);
            await checkpoint.CheckpointAsync(CancellationToken.None);
            var wal = new FileInfo(harness.Location.WalPath);
            if (wal.Exists) maxWal = Math.Max(maxWal, wal.Length);
        });

        await Task.WhenAll([bulk, checkpoints, .. readers, .. small]);
        await checkpoint.CheckpointAsync(ct);

        Assert.Empty(errors);
        var size = new FileInfo(harness.Location.WalPath) is { Exists: true } f ? f.Length : 0;
        Assert.True(size <= SqliteConnections.JournalSizeLimitBytes, $"klarix.db-wal is {size / 1024 / 1024} MB after the checkpoint (largest seen during the load: {maxWal / 1024 / 1024} MB)");
        Assert.NotNull(checkpoint.LastCheckpointAt);
    }
}
