using System.Net;
using Klarix.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// Creating a user seeds the default payment methods and lenders for that user only. Earlier the
// seeding looked at every account, so creating one user gave defaults back to everybody who had
// deliberately deleted theirs, and it could fail with a foreign-key error for a user deleted in
// between. Runs on PostgreSQL like all full-app tests.
public class DefaultSeedingTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const int DefaultPaymentMethodCount = 9;
    private const int DefaultLenderCount = 10;

    private async Task<int> CountAsync(string bearer, string url)
    {
        using var client = app.Client(bearer: bearer);
        var response = await client.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.JsonAsync()).GetArrayLength();
    }

    private async Task DeleteAllAsync(string bearer, string url)
    {
        using var client = app.Client(bearer: bearer);
        var list = await (await client.GetAsync(url, Ct)).JsonAsync();
        foreach (var item in list.EnumerateArray())
        {
            var response = await client.DeleteAsync($"{url}/{item.GetProperty("id").GetInt32()}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
    }

    [Fact]
    public async Task Creating_a_user_seeds_only_that_user_and_leaves_deliberately_emptied_lists_alone()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();

        // D keeps the defaults.
        await ApiHelpers.CreateUserAsync(app, admin, "seed-keeper");
        var keeper = await ApiHelpers.LoginAsync(app, "seed-keeper");
        Assert.Equal(DefaultPaymentMethodCount, await CountAsync(keeper.Token, "/api/payment-methods"));
        Assert.Equal(DefaultLenderCount, await CountAsync(keeper.Token, "/api/lenders"));

        // B empties both lists on purpose.
        await ApiHelpers.CreateUserAsync(app, admin, "seed-emptier");
        var emptier = await ApiHelpers.LoginAsync(app, "seed-emptier");
        Assert.Equal(DefaultPaymentMethodCount, await CountAsync(emptier.Token, "/api/payment-methods"));
        Assert.Equal(DefaultLenderCount, await CountAsync(emptier.Token, "/api/lenders"));
        await DeleteAllAsync(emptier.Token, "/api/payment-methods");
        await DeleteAllAsync(emptier.Token, "/api/lenders");

        // Creating C must not touch B or D.
        await ApiHelpers.CreateUserAsync(app, admin, "seed-newcomer");
        var newcomer = await ApiHelpers.LoginAsync(app, "seed-newcomer");

        Assert.Equal(0, await CountAsync(emptier.Token, "/api/payment-methods"));
        Assert.Equal(0, await CountAsync(emptier.Token, "/api/lenders"));
        Assert.Equal(DefaultPaymentMethodCount, await CountAsync(newcomer.Token, "/api/payment-methods"));
        Assert.Equal(DefaultLenderCount, await CountAsync(newcomer.Token, "/api/lenders"));
        Assert.Equal(DefaultPaymentMethodCount, await CountAsync(keeper.Token, "/api/payment-methods"));
        Assert.Equal(DefaultLenderCount, await CountAsync(keeper.Token, "/api/lenders"));
    }

    [Fact]
    public async Task New_users_are_marked_and_emptied_lists_do_not_come_back_when_the_start_up_seeding_runs()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();   // the first administrator went through the setup path

        var id = await ApiHelpers.CreateUserAsync(app, admin, "seed-marked");
        var signedIn = await ApiHelpers.LoginAsync(app, "seed-marked");
        Assert.Equal(0L, await app.ScalarAsync("SELECT COUNT(*) FROM \"Users\" WHERE \"DefaultListsSeededAt\" IS NULL"));
        Assert.Equal(DefaultPaymentMethodCount, await CountAsync(signedIn.Token, "/api/payment-methods"));
        Assert.Equal(DefaultLenderCount, await CountAsync(admin, "/api/lenders"));

        await DeleteAllAsync(signedIn.Token, "/api/payment-methods");
        await DeleteAllAsync(signedIn.Token, "/api/lenders");
        await DeleteAllAsync(admin, "/api/payment-methods");
        await DeleteAllAsync(admin, "/api/lenders");

        // What Program.cs runs at every start (the real database, the real marker column).
        var factory = app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using (var db = await factory.CreateDbContextAsync(Ct))
            await DatabaseSeeder.SeedDefaultListsForUnseededUsersAsync(db, NullLogger.Instance);

        Assert.Equal(0, await CountAsync(signedIn.Token, "/api/payment-methods"));
        Assert.Equal(0, await CountAsync(signedIn.Token, "/api/lenders"));
        Assert.Equal(0, await CountAsync(admin, "/api/payment-methods"));
        Assert.Equal(0, await CountAsync(admin, "/api/lenders"));

        // A row without the marker (e.g. inserted by an older version) is seeded exactly once.
        await app.ExecuteSqlAsync($"UPDATE \"Users\" SET \"DefaultListsSeededAt\" = NULL WHERE \"Id\" = {id}");
        await using (var db = await factory.CreateDbContextAsync(Ct))
            await DatabaseSeeder.SeedDefaultListsForUnseededUsersAsync(db, NullLogger.Instance);
        Assert.Equal(DefaultPaymentMethodCount, await CountAsync(signedIn.Token, "/api/payment-methods"));
        Assert.Equal(DefaultLenderCount, await CountAsync(signedIn.Token, "/api/lenders"));
        Assert.Equal(0L, await app.ScalarAsync("SELECT COUNT(*) FROM \"Users\" WHERE \"DefaultListsSeededAt\" IS NULL"));
    }
}
