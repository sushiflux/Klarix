using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Parity;

// Races on one SQLite file end as an answer of the documented kind (200, 409 or, when the session of the caller itself ended
// in the race, 401), never as a 500 or "database is locked", and the rules behind them hold afterwards (one name once, at least
// one administrator). Every test starts a fresh instance of its own, because role changes end the sessions of the accounts they hit.
public sealed class RaceApiParityTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DefaultApp _app = new();

    public ValueTask InitializeAsync() => _app.InitializeAsync();
    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private async Task<HttpResponseMessage> SendAsAdminAsync(string admin, string stepUp, HttpMethod method, string url, object? body = null)
    {
        using var client = _app.Client(bearer: admin);
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add(StepUpService.HeaderName, stepUp);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request, Ct);
    }

    private static object NewUser(string name) =>
        new { username = name, password = ApiHelpers.UserPassword, displayName = name, email = "", role = "Benutzer", mustChangePassword = false };

    [Fact]
    public async Task Many_simultaneous_users_with_the_same_name_give_exactly_one_success_and_conflicts_for_the_rest()
    {
        var admin = await _app.AdminTokenAsync();
        var stepUp = await _app.StepUpAsync(admin);
        var name = "race-" + Guid.NewGuid().ToString("N")[..8];

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => SendAsAdminAsync(admin, stepUp, HttpMethod.Post, "/api/users", NewUser(name))));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        foreach (var conflict in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            await conflict.ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.username_taken");
        Assert.Equal(1L, await _app.ScalarAsync($"SELECT COUNT(*) FROM \"Users\" WHERE \"NormalizedUsername\" = '{name.ToUpperInvariant()}'"));
        // The losers left nothing behind: one user, one set of default lists.
        Assert.Equal(1L, await _app.ScalarAsync($"SELECT COUNT(*) FROM \"Users\" WHERE \"Username\" = '{name}' AND \"DefaultListsSeededAt\" IS NOT NULL"));
    }

    [Fact]
    public async Task Simultaneous_users_with_different_names_all_succeed()
    {
        var admin = await _app.AdminTokenAsync();
        var stepUp = await _app.StepUpAsync(admin);
        var suffix = Guid.NewGuid().ToString("N")[..6];

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => SendAsAdminAsync(admin, stepUp, HttpMethod.Post, "/api/users", NewUser($"load-{i}-{suffix}"))));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(8L, await _app.ScalarAsync($"SELECT COUNT(*) FROM \"Users\" WHERE \"Username\" LIKE 'load-%-{suffix}' AND \"DefaultListsSeededAt\" IS NOT NULL"));
    }

    [Fact]
    public async Task Two_administrators_demoting_each_other_at_once_never_leave_the_installation_without_one()
    {
        var root = await _app.AdminTokenAsync();
        var second = await ApiHelpers.CreateUserAsync(_app, root, "second-admin", role: "Administrator");
        var rootId = (int)(long)(await _app.ScalarAsync($"SELECT \"Id\" FROM \"Users\" WHERE \"Username\" = '{KlarixApp.AdminUser}'"))!;
        var stepUp = await _app.StepUpAsync(root);
        object Demote(string name) => new { displayName = name, email = "", role = "Benutzer", mustChangePassword = false, countdownEnabled = false };

        var responses = await Task.WhenAll(
            SendAsAdminAsync(root, stepUp, HttpMethod.Put, $"/api/users/{rootId}", Demote("Root")),
            SendAsAdminAsync(root, stepUp, HttpMethod.Put, $"/api/users/{second}", Demote("Second")));

        // One demotion goes through; the other is refused as "last administrator" (409) or, when the first one already ended the
        // caller's own session, as 401. Never a 5xx.
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.Unauthorized }));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        foreach (var conflict in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            await conflict.ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.last_admin");
        Assert.Equal(1L, await _app.ScalarAsync("SELECT COUNT(*) FROM \"Users\" WHERE \"Role\" = 'Administrator'"));
    }

    [Fact]
    public async Task Deleting_the_same_user_twice_at_once_gives_one_success_and_one_not_found()
    {
        var admin = await _app.AdminTokenAsync();
        var victim = await ApiHelpers.CreateUserAsync(_app, admin, "delete-twice");
        var stepUp = await _app.StepUpAsync(admin);

        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => SendAsAdminAsync(admin, stepUp, HttpMethod.Delete, $"/api/users/{victim}")));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(2, responses.Count(r => r.StatusCode == HttpStatusCode.NotFound));
        Assert.Equal(0L, await _app.ScalarAsync($"SELECT COUNT(*) FROM \"Users\" WHERE \"Id\" = {victim}"));
    }

    [Fact]
    public async Task Writes_of_many_users_at_once_all_succeed_and_none_is_lost()
    {
        var people = new List<ParityPerson>();
        for (var i = 0; i < 4; i++) people.Add(await ParityPerson.CreateAsync(_app, "load"));

        var calls = people.SelectMany(p => Enumerable.Range(0, 8).Select(i => (Func<Task<HttpResponseMessage>>)(() =>
            p.PostAsync("/api/goals", new { name = $"Ziel {i}", targetAmount = 100m, currentAmount = 0m, deadline = (string?)null, color = "#112233", icon = "savings", notes = "" })))).ToList();
        var responses = await Task.WhenAll(calls.Select(c => Task.Run(c, Ct)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        foreach (var person in people)
            Assert.Equal(8, (await person.GetJsonAsync("/api/goals")).GetArrayLength());
    }

    [Fact]
    public async Task Simultaneous_deposits_into_one_goal_all_answer_200_and_the_total_stays_within_bounds()
    {
        var person = await ParityPerson.CreateAsync(_app, "deposit");
        var goalId = (await person.PostOkAsync("/api/goals", new { name = "Fahrrad", targetAmount = 1000m, currentAmount = 0m, deadline = (string?)null, color = "#112233", icon = "savings", notes = "" }))
            .GetProperty("id").GetInt32();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => person.PostAsync($"/api/goals/{goalId}/deposit", new { amount = 1m }), Ct)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var total = (await person.GetJsonAsync("/api/goals")).EnumerateArray().Single().GetProperty("currentAmount").GetDecimal();
        // A deposit reads and then writes the value (no row version), so two simultaneous deposits may overwrite each other, as
        // they could on PostgreSQL; what must hold is that nothing fails and the value is a whole number of deposits.
        Assert.InRange(total, 1m, 20m);
        Assert.Equal(decimal.Truncate(total), total);
    }
}
