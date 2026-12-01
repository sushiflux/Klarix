using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// Creating a user and handing out the default lists (payment methods, lenders) is one unit: when the
// seeding fails, no half-created account may remain, and the same request must work once the fault is
// gone. The fault is a trigger that makes every insert into "PaymentMethods" raise, the same technique
// the penetration test used live. Both creation paths are covered: the first administrator through
// the setup form (serializable transaction) and every later user through POST /api/users. Runs on
// PostgreSQL like all full-app tests; every test starts a fresh instance of its own.
public sealed class UserCreationRollbackTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const int DefaultPaymentMethodCount = 9;
    private const int DefaultLenderCount = 10;

    private readonly DefaultApp _app = new();

    public ValueTask InitializeAsync() => _app.InitializeAsync();
    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private string CodeFile => Path.Combine(_app.DataPath, SetupCodeService.FileName);

    private Task InstallFaultAsync() => _app.ExecuteSqlAsync("""
        CREATE FUNCTION test_fail_default_lists() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'forced failure while seeding the default lists' USING ERRCODE = 'P0001';
        END
        $$;
        CREATE TRIGGER test_fail_default_lists BEFORE INSERT ON "PaymentMethods"
            FOR EACH ROW EXECUTE FUNCTION test_fail_default_lists();
        """);

    private Task RemoveFaultAsync() => _app.ExecuteSqlAsync("""
        DROP TRIGGER test_fail_default_lists ON "PaymentMethods";
        DROP FUNCTION test_fail_default_lists();
        """);

    private async Task<long> CountAsync(string table, string? where = null) =>
        (long)(await _app.ScalarAsync($"SELECT COUNT(*) FROM \"{table}\"" + (where is null ? "" : " WHERE " + where)))!;

    private sealed record Counts(long Users, long Categories, long PaymentMethods, long Lenders, long Unmarked);

    private async Task<Counts> SnapshotAsync() => new(
        await CountAsync("Users"), await CountAsync("Categories"), await CountAsync("PaymentMethods"), await CountAsync("Lenders"),
        await CountAsync("Users", "\"DefaultListsSeededAt\" IS NULL"));

    // The error every failed request must leave as: the unified 500 with an error id, and no raw
    // database text in the message.
    private static async Task AssertDocumentedFailureAsync(HttpResponseMessage response)
    {
        var body = await response.ShouldBeErrorAsync(HttpStatusCode.InternalServerError, ErrorCodes.Internal);
        Assert.DoesNotContain("forced failure", body.GetProperty("message").GetString());
        Assert.DoesNotContain("P0001", body.GetRawText().Replace("details", ""));
    }

    [Fact]
    public async Task A_failing_default_seeding_rolls_the_first_administrator_back_completely_and_the_setup_can_be_repeated()
    {
        PgTest.Require();
        var code = (await File.ReadAllTextAsync(CodeFile, Ct)).Trim();
        await InstallFaultAsync();

        using (var client = _app.Client())
        {
            var failed = await client.PostAsJsonAsync("/api/auth/setup",
                new { username = "first-admin", password = KlarixApp.AdminPassword, displayName = "First", setupCode = code }, Ct);
            await AssertDocumentedFailureAsync(failed);
        }

        // Nothing is left: no user, no default categories (they were written before the lists), no lists, no marker.
        Assert.Equal(new Counts(0, 0, 0, 0, 0), await SnapshotAsync());
        // The instance is still unclaimed: the setup code was not used up and the form is still offered.
        Assert.True(File.Exists(CodeFile));
        using (var client = _app.Client())
        {
            var status = await (await client.GetAsync("/api/auth/setup-required", Ct)).JsonAsync();
            Assert.True(status.GetProperty("required").GetBoolean());
        }

        await RemoveFaultAsync();

        // The same request now works.
        using (var client = _app.Client())
        {
            var retry = await client.PostAsJsonAsync("/api/auth/setup",
                new { username = "first-admin", password = KlarixApp.AdminPassword, displayName = "First", setupCode = code }, Ct);
            Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        }
        Assert.Equal(1, await CountAsync("Users", "\"Username\" = 'first-admin' AND \"DefaultListsSeededAt\" IS NOT NULL"));
        Assert.Equal(DefaultPaymentMethodCount, await CountAsync("PaymentMethods"));
        Assert.Equal(DefaultLenderCount, await CountAsync("Lenders"));
        Assert.False(File.Exists(CodeFile), "the code file is deleted once the setup went through");
    }

    [Fact]
    public async Task A_failing_default_seeding_rolls_a_new_user_back_completely_and_creating_it_again_works()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        var before = await SnapshotAsync();
        Assert.Equal(new Counts(1, before.Categories, DefaultPaymentMethodCount, DefaultLenderCount, 0), before);

        await InstallFaultAsync();
        var stepUp = await _app.StepUpAsync(admin);
        using (var client = _app.Client(bearer: admin))
        {
            client.DefaultRequestHeaders.Add("X-Klarix-StepUp", stepUp);
            var failed = await client.PostAsJsonAsync("/api/users",
                new { username = "rollback-user", password = ApiHelpers.UserPassword, displayName = "Rollback", email = "", role = "Benutzer" }, Ct);
            await AssertDocumentedFailureAsync(failed);
        }

        // Exactly the state before the request: no user row, no fallback category, no lists, no marker.
        Assert.Equal(before, await SnapshotAsync());
        Assert.Equal(0, await CountAsync("Users", "\"NormalizedUsername\" = 'ROLLBACK-USER'"));

        await RemoveFaultAsync();

        // Retry with the same data (and the same step-up token, which is not used up by a failure).
        using (var client = _app.Client(bearer: admin))
        {
            client.DefaultRequestHeaders.Add("X-Klarix-StepUp", stepUp);
            var retry = await client.PostAsJsonAsync("/api/users",
                new { username = "rollback-user", password = ApiHelpers.UserPassword, displayName = "Rollback", email = "", role = "Benutzer" }, Ct);
            Assert.True(retry.IsSuccessStatusCode, await retry.Content.ReadAsStringAsync(Ct));
        }
        var created = await SnapshotAsync();
        Assert.Equal(before.Users + 1, created.Users);
        Assert.Equal(before.PaymentMethods + DefaultPaymentMethodCount, created.PaymentMethods);
        Assert.Equal(before.Lenders + DefaultLenderCount, created.Lenders);
        Assert.Equal(0, created.Unmarked);
        Assert.Equal(1, await CountAsync("Users", "\"NormalizedUsername\" = 'ROLLBACK-USER' AND \"DefaultListsSeededAt\" IS NOT NULL"));
    }
}
