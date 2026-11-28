using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// Contract details of single error answers that the frontend depends on: Retry-After on every 429
// and the status of user.self_delete (409, like user.last_admin: a well-formed request that the
// current state forbids, not a malformed one).
public class ErrorContractTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static int _names;
    private static string NewName(string prefix) => $"{prefix}{Interlocked.Increment(ref _names)}";

    [Fact]
    public async Task The_account_lockout_of_the_login_answers_429_with_Retry_After_of_the_lockout_time()
    {
        PgTest.Require();
        var ghost = NewName("retryghost");
        var ip = KlarixApp.RandomIp();
        using var client = app.Client(remoteIp: ip);

        HttpResponseMessage? last = null;
        for (var i = 0; i < 5; i++)
            last = await client.PostAsJsonAsync("/api/auth/login", new { username = ghost, password = TestSecrets.WrongPassword() }, Ct);

        await last!.ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "auth.account_locked");
        // First lockout is 15 minutes; the value counts down, so it may already be a few seconds less.
        var seconds = last!.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0;
        Assert.InRange(seconds, 890, 900);

        // The following refused attempts carry the header as well.
        var again = await client.PostAsJsonAsync("/api/auth/login", new { username = ghost, password = TestSecrets.WrongPassword() }, Ct);
        await again.ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "auth.account_locked");
        Assert.InRange(again.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0, 1, 900);
    }

    [Fact]
    public async Task The_lockout_of_the_own_password_change_answers_429_with_Retry_After()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var name = NewName("pwlock");
        await ApiHelpers.CreateUserAsync(app, admin, name);
        var user = (await ApiHelpers.LoginAsync(app, name)).Token;
        using var client = app.Client(bearer: user);

        HttpResponseMessage? last = null;
        for (var i = 0; i < 5; i++)
            last = await client.PutAsJsonAsync("/api/profile/password",
                new { currentPassword = TestSecrets.WrongPassword(), newPassword = TestSecrets.Password() }, Ct);

        await last!.ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "auth.account_locked");
        Assert.InRange(last!.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0, 890, 900);
    }

    [Fact]
    public async Task An_administrator_deleting_the_own_account_gets_409_user_self_delete()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var self = await ApiHelpers.LoginAsync(app, KlarixApp.AdminUser, KlarixApp.AdminPassword);
        using var client = app.Client(bearer: admin);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", await app.StepUpAsync(admin));

        var response = await client.DeleteAsync($"/api/users/{self.UserId}", Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.self_delete");
    }
}
