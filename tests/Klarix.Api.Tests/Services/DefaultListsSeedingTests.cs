using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Services;

// The default payment methods and lenders are given exactly once per user ("deleted stays deleted"). The marker
// ApplicationUser.DefaultListsSeededAt records it; the start-up seeding only touches users without the marker.
public sealed class DefaultListsSeedingTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const int DefaultPaymentMethodCount = 9;
    private const int DefaultLenderCount = 10;

    private readonly SqliteDb _db = new();
    private readonly CapturingLogger<DefaultListsSeedingTests> _log = new();
    public void Dispose() => _db.Dispose();

    private ApplicationUser AddUser(string name, DateTime? marker)
    {
        var user = _db.AddUser(name);
        using var db = _db.Create();
        db.Users.Find(user.Id)!.DefaultListsSeededAt = marker;
        db.SaveChanges();
        return user;
    }

    private async Task<(int PaymentMethods, int Lenders, DateTime? Marker)> StateAsync(int userId)
    {
        await using var db = _db.Create();
        return (await db.PaymentMethods.CountAsync(p => p.UserId == userId, Ct),
                await db.Lenders.CountAsync(l => l.UserId == userId, Ct),
                (await db.Users.FindAsync([userId], Ct))!.DefaultListsSeededAt);
    }

    private async Task StartupAsync()
    {
        await using var db = _db.Create();
        await DatabaseSeeder.SeedDefaultListsForUnseededUsersAsync(db, _log);
    }

    [Fact]
    public async Task A_marked_user_with_emptied_lists_gets_nothing_back_at_start_up()
    {
        var marked = AddUser("marked", DateTime.UtcNow.AddDays(-3));

        await StartupAsync();
        await StartupAsync();

        Assert.Equal((0, 0), (await StateAsync(marked.Id)).Let(s => (s.PaymentMethods, s.Lenders)));
    }

    [Fact]
    public async Task A_user_without_the_marker_is_seeded_once_and_marked()
    {
        var fresh = AddUser("fresh", null);

        await StartupAsync();

        var state = await StateAsync(fresh.Id);
        Assert.Equal(DefaultPaymentMethodCount, state.PaymentMethods);
        Assert.Equal(DefaultLenderCount, state.Lenders);
        Assert.NotNull(state.Marker);
        Assert.Contains(_log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Information && e.Message.Contains("einmalig"));

        // The user deletes everything on purpose: the next start does not bring any of it back.
        await using (var db = _db.Create())
        {
            await db.PaymentMethods.Where(p => p.UserId == fresh.Id).ExecuteDeleteAsync(Ct);
            await db.Lenders.Where(l => l.UserId == fresh.Id).ExecuteDeleteAsync(Ct);
        }
        _log.Entries.Clear();
        await StartupAsync();

        var after = await StateAsync(fresh.Id);
        Assert.Equal((0, 0), (after.PaymentMethods, after.Lenders));
        Assert.Equal(state.Marker, after.Marker);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task Start_up_seeding_leaves_other_users_alone_and_does_not_duplicate_existing_entries()
    {
        var emptier = AddUser("emptier", DateTime.UtcNow.AddDays(-1));
        var fresh = AddUser("fresh", null);
        var withOwn = AddUser("with-own", null);
        _db.Add(new PaymentMethod { UserId = withOwn.Id, Name = "Eigene Zahlungsart" });

        await StartupAsync();

        Assert.Equal((0, 0), (await StateAsync(emptier.Id)).Let(s => (s.PaymentMethods, s.Lenders)));
        Assert.Equal((DefaultPaymentMethodCount, DefaultLenderCount), (await StateAsync(fresh.Id)).Let(s => (s.PaymentMethods, s.Lenders)));
        // The one own payment method stays the only one; the empty lender list gets its defaults; both are marked.
        var own = await StateAsync(withOwn.Id);
        Assert.Equal((1, DefaultLenderCount), (own.PaymentMethods, own.Lenders));
        Assert.NotNull(own.Marker);
    }

    [Fact]
    public async Task Seeding_a_new_user_gives_the_defaults_and_sets_the_marker_in_one_save()
    {
        var user = AddUser("newcomer", null);

        await using (var db = _db.Create())
        {
            var tracked = await db.Users.FindAsync([user.Id], Ct);
            await DatabaseSeeder.SeedDefaultListsAsync(db, tracked!);
        }

        var state = await StateAsync(user.Id);
        Assert.Equal((DefaultPaymentMethodCount, DefaultLenderCount), (state.PaymentMethods, state.Lenders));
        Assert.NotNull(state.Marker);
    }
}

internal static class SeedingTestExtensions
{
    public static TResult Let<T, TResult>(this T value, Func<T, TResult> map) => map(value);
}
