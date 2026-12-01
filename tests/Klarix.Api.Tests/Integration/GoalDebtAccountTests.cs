using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// The optional account of a savings goal and a loan: validation, filtering by account, isolation between users
// and "deleting the account keeps the goal or loan, just without account". PostgreSQL like all full-app tests.
public sealed class GoalDebtAccountTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Person(string Token, int UserId);

    private async Task<Person> NewUserAsync(string name)
    {
        var admin = await app.AdminTokenAsync();
        await ApiHelpers.CreateUserAsync(app, admin, name);
        var signedIn = await ApiHelpers.LoginAsync(app, name);
        return new Person(signedIn.Token, signedIn.UserId);
    }

    private async Task<int> NewAccountAsync(Person person, string name)
    {
        using var client = app.Client(bearer: person.Token);
        var response = await client.PostAsJsonAsync("/api/accounts",
            new { name, type = "Girokonto", color = "#336699", isDefault = false, currentBalance = 0 }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("id").GetInt32();
    }

    private static object GoalBody(string name, int? accountId) => new
    {
        name, targetAmount = 500, currentAmount = 20, deadline = (string?)null, color = "#112233", icon = "savings", notes = "", accountId,
    };

    private static object DebtBody(string name, int? accountId) => new
    {
        name, originalAmount = 1000, remainingAmount = 800, interestRate = 3.5, monthlyPayment = 50,
        startDate = "2025-03-01", notes = "", color = "#445566", lenderId = (int?)null, accountId,
    };

    private async Task<JsonElement> PostAsync(Person person, string url, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var client = app.Client(bearer: person.Token);
        var response = await client.PostAsJsonAsync(url, body, Ct);
        Assert.Equal(expected, response.StatusCode);
        return await response.JsonAsync();
    }

    private async Task<List<string>> NamesAsync(Person person, string url)
    {
        using var client = app.Client(bearer: person.Token);
        var response = await client.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.JsonAsync()).EnumerateArray().Select(e => e.GetProperty("name").GetString()!).Order().ToList();
    }

    // ---------- JSON shape ----------

    [Theory]
    [InlineData("/api/goals")]
    [InlineData("/api/debts")]
    public async Task The_account_id_is_in_the_json_when_set_and_omitted_when_null(string url)
    {
        PgTest.Require();
        var me = await NewUserAsync("shape-" + url[5..]);
        var accountId = await NewAccountAsync(me, "Girokonto");
        object Body(string name, int? id) => url == "/api/goals" ? GoalBody(name, id) : DebtBody(name, id);

        var withAccount = await PostAsync(me, url, Body("mit Konto", accountId));
        var without = await PostAsync(me, url, Body("ohne Konto", null));

        Assert.Equal(accountId, withAccount.GetProperty("accountId").GetInt32());
        Assert.False(without.TryGetProperty("accountId", out _));

        using var client = app.Client(bearer: me.Token);
        var list = await (await client.GetAsync(url, Ct)).JsonAsync();
        Assert.Equal(accountId, list.EnumerateArray().Single(e => e.GetProperty("name").GetString() == "mit Konto").GetProperty("accountId").GetInt32());
        Assert.False(list.EnumerateArray().Single(e => e.GetProperty("name").GetString() == "ohne Konto").TryGetProperty("accountId", out _));
    }

    [Theory]
    [InlineData("/api/goals")]
    [InlineData("/api/debts")]
    public async Task A_request_without_account_id_still_works_and_update_can_set_and_clear_it(string url)
    {
        PgTest.Require();
        var me = await NewUserAsync("setclear-" + url[5..]);
        var accountId = await NewAccountAsync(me, "Tagesgeld");
        object Body(string name, int? id) => url == "/api/goals" ? GoalBody(name, id) : DebtBody(name, id);

        // Old clients do not send the property at all.
        var legacyBody = url == "/api/goals"
            ? (object)new { name = "alt", targetAmount = 100, currentAmount = 0, deadline = (string?)null, color = "#112233", icon = "savings", notes = "" }
            : new { name = "alt", originalAmount = 100, remainingAmount = 100, interestRate = 1, monthlyPayment = 10, startDate = "2025-01-01", notes = "", color = "#445566", lenderId = (int?)null };
        var created = await PostAsync(me, url, legacyBody);
        Assert.False(created.TryGetProperty("accountId", out _));
        var id = created.GetProperty("id").GetInt32();

        using var client = app.Client(bearer: me.Token);
        var set = await client.PutAsJsonAsync($"{url}/{id}", Body("alt", accountId), Ct);
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.Equal(accountId, (await set.JsonAsync()).GetProperty("accountId").GetInt32());

        var cleared = await client.PutAsJsonAsync($"{url}/{id}", Body("alt", null), Ct);
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.False((await cleared.JsonAsync()).TryGetProperty("accountId", out _));
    }

    // ---------- validation ----------

    [Theory]
    [InlineData("/api/goals")]
    [InlineData("/api/debts")]
    public async Task An_account_of_another_user_or_a_missing_one_is_a_field_error_with_a_concrete_message(string url)
    {
        PgTest.Require();
        var me = await NewUserAsync("val-me-" + url[5..]);
        var other = await NewUserAsync("val-other-" + url[5..]);
        var foreign = await NewAccountAsync(other, "Fremdes Konto");
        object Body(string name, int? id) => url == "/api/goals" ? GoalBody(name, id) : DebtBody(name, id);

        foreach (var badId in new[] { foreign, 999_999_999, 0, -4 })
        {
            using var client = app.Client(bearer: me.Token);
            var create = await client.PostAsJsonAsync(url, Body("x", badId), Ct);
            var body = await create.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
            var message = body.GetProperty("fields").GetProperty("accountId").GetString();
            Assert.Contains($"Konto (Id {badId})", message);
            Assert.Contains("nicht gefunden", message);
        }

        // Update path, and the name of the foreign account never appears.
        var ok = await PostAsync(me, url, Body("eigenes", null));
        using var c = app.Client(bearer: me.Token);
        var update = await c.PutAsJsonAsync($"{url}/{ok.GetProperty("id").GetInt32()}", Body("eigenes", foreign), Ct);
        var updateBody = await update.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");
        Assert.DoesNotContain("Fremdes Konto", updateBody.GetRawText());
        Assert.DoesNotContain("x", await NamesAsync(me, url));
    }

    [Fact]
    public async Task The_account_error_comes_together_with_the_other_field_errors()
    {
        PgTest.Require();
        var me = await NewUserAsync("val-together");

        using var client = app.Client(bearer: me.Token);
        var response = await client.PostAsJsonAsync("/api/goals",
            new { name = "", targetAmount = 500, currentAmount = 0, deadline = (string?)null, color = "#112233", icon = "savings", notes = "", accountId = 999_999_998 }, Ct);

        var fields = (await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed")).GetProperty("fields");
        Assert.True(fields.TryGetProperty("name", out _));
        Assert.True(fields.TryGetProperty("accountId", out _));
    }

    // ---------- filtering ----------

    [Theory]
    [InlineData("/api/goals")]
    [InlineData("/api/debts")]
    public async Task The_account_filter_returns_that_accounts_items_plus_the_unassigned_ones(string url)
    {
        PgTest.Require();
        var me = await NewUserAsync("filter-" + url[5..]);
        var a = await NewAccountAsync(me, "A");
        var b = await NewAccountAsync(me, "B");
        object Body(string name, int? id) => url == "/api/goals" ? GoalBody(name, id) : DebtBody(name, id);
        await PostAsync(me, url, Body("auf A", a));
        await PostAsync(me, url, Body("auf B", b));
        await PostAsync(me, url, Body("ohne Konto", null));

        Assert.Equal(["auf A", "auf B", "ohne Konto"], await NamesAsync(me, url));                     // no parameter: everything
        Assert.Equal(["auf A", "ohne Konto"], await NamesAsync(me, $"{url}?accountId={a}"));
        Assert.Equal(["auf B", "ohne Konto"], await NamesAsync(me, $"{url}?accountId={b}"));
    }

    [Theory]
    [InlineData("/api/goals")]
    [InlineData("/api/debts")]
    public async Task Another_users_account_id_leaks_nothing_and_users_never_see_each_others_items(string url)
    {
        PgTest.Require();
        var me = await NewUserAsync("iso-me-" + url[5..]);
        var other = await NewUserAsync("iso-other-" + url[5..]);
        var myAccount = await NewAccountAsync(me, "Mein Konto");
        var otherAccount = await NewAccountAsync(other, "Anderes Konto");
        object Body(string name, int? id) => url == "/api/goals" ? GoalBody(name, id) : DebtBody(name, id);
        await PostAsync(me, url, Body("meins auf Konto", myAccount));
        await PostAsync(me, url, Body("meins frei", null));
        await PostAsync(other, url, Body("fremd auf Konto", otherAccount));
        await PostAsync(other, url, Body("fremd frei", null));

        // Asking with the other user's account id: none of that account's items, only my unassigned ones.
        Assert.Equal(["meins frei"], await NamesAsync(me, $"{url}?accountId={otherAccount}"));
        Assert.Equal(["fremd frei"], await NamesAsync(other, $"{url}?accountId={myAccount}"));
        // Without the parameter everybody sees only their own.
        Assert.Equal(["meins auf Konto", "meins frei"], await NamesAsync(me, url));
        // Another user cannot change or delete my item either.
        var myItem = (await (await app.Client(bearer: me.Token).GetAsync(url, Ct)).JsonAsync()).EnumerateArray().First().GetProperty("id").GetInt32();
        using var otherClient = app.Client(bearer: other.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.DeleteAsync($"{url}/{myItem}", Ct)).StatusCode);
    }

    // ---------- deleting an account / a user ----------

    [Theory]
    [InlineData("/api/goals")]
    [InlineData("/api/debts")]
    public async Task Deleting_the_account_keeps_the_item_without_account(string url)
    {
        PgTest.Require();
        var me = await NewUserAsync("setnull-" + url[5..]);
        var doomed = await NewAccountAsync(me, "Wird gelöscht");
        var kept = await NewAccountAsync(me, "Bleibt");
        object Body(string name, int? id) => url == "/api/goals" ? GoalBody(name, id) : DebtBody(name, id);
        var item = await PostAsync(me, url, Body("überlebt", doomed));
        await PostAsync(me, url, Body("andere", kept));

        using var client = app.Client(bearer: me.Token);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/accounts/{doomed}", Ct)).StatusCode);

        var list = await (await client.GetAsync(url, Ct)).JsonAsync();
        var survivor = list.EnumerateArray().Single(e => e.GetProperty("name").GetString() == "überlebt");
        Assert.Equal(item.GetProperty("id").GetInt32(), survivor.GetProperty("id").GetInt32());
        Assert.False(survivor.TryGetProperty("accountId", out _));
        // The other account's item is untouched, and the survivor now shows for every account like any unassigned item.
        Assert.Equal(kept, list.EnumerateArray().Single(e => e.GetProperty("name").GetString() == "andere").GetProperty("accountId").GetInt32());
        Assert.Equal(["andere", "überlebt"], await NamesAsync(me, $"{url}?accountId={kept}"));
        Assert.Equal(["überlebt"], await NamesAsync(me, $"{url}?accountId={doomed}"));
    }

    [Fact]
    public async Task Deleting_a_user_with_accounts_goals_and_loans_works()
    {
        PgTest.Require();
        var admin = await app.AdminTokenAsync();
        var doomed = await NewUserAsync("user-delete");
        var account = await NewAccountAsync(doomed, "Konto");
        await PostAsync(doomed, "/api/goals", GoalBody("Ziel", account));
        await PostAsync(doomed, "/api/debts", DebtBody("Kredit", account));

        var stepUp = await app.StepUpAsync(admin);
        using var client = app.Client(bearer: admin);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", stepUp);
        var response = await client.DeleteAsync($"/api/users/{doomed.UserId}", Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"Goals\" WHERE \"UserId\" = {doomed.UserId}"));
        Assert.Equal(0L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"Debts\" WHERE \"UserId\" = {doomed.UserId}"));
        Assert.Equal(0L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"Accounts\" WHERE \"UserId\" = {doomed.UserId}"));
    }
}
