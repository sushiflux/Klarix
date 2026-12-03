using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Parity;

// Every list of names the API returns is sorted by the app (culture-aware, case ignored, ties by id), never by SQLite's byte order
// ("Zebra" before "apfel", "Äpfel" after "z"). One test per list, on the real API with the real default lists, so the check also
// covers the seeded German names. Invented names only.
public sealed class OrderingApiParityTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Written in an order that is wrong for byte order, creation order and case: the expected order is apfel, Äpfel, Banane, zebra.
    private static readonly string[] Names = ["zebra", "Äpfel", "apfel", "Banane"];
    private static readonly string[] Expected = ["apfel", "Äpfel", "Banane", "zebra"];

    // The names of the list, in the order the API returned them; the whole list must be in app order, and the invented names in the
    // expected relative order.
    private static void AssertInAppOrder(IReadOnlyList<(int Id, string Name)> listed)
    {
        var ours = listed.Select(e => e.Name).Where(n => Expected.Contains(n)).ToArray();
        Assert.Equal(Expected, ours);

        var sorted = listed.OrderBy(e => e.Name, TextOrder.Comparer).ThenBy(e => e.Id).Select(e => e.Id).ToArray();
        Assert.Equal(sorted, listed.Select(e => e.Id).ToArray());
    }

    private static IReadOnlyList<(int Id, string Name)> Read(JsonElement list, string nameProperty) =>
        [.. list.EnumerateArray().Select(e => (e.GetProperty("id").GetInt32(), e.GetProperty(nameProperty).GetString()!))];

    [Fact]
    public async Task Categories_are_listed_in_app_order()
    {
        var person = await ParityPerson.CreateAsync(app, "order-cat");
        foreach (var name in Names) await person.PostOkAsync("/api/categories", new { name, color = "#336699", icon = "receipt" });

        AssertInAppOrder(Read(await person.GetJsonAsync("/api/categories"), "name"));
    }

    [Fact]
    public async Task Lenders_are_listed_in_app_order()
    {
        var person = await ParityPerson.CreateAsync(app, "order-lend");
        foreach (var name in Names) await person.PostOkAsync("/api/lenders", new { name, icon = "account_balance", color = "#0ea5e9" });

        AssertInAppOrder(Read(await person.GetJsonAsync("/api/lenders"), "name"));
    }

    [Fact]
    public async Task Payment_methods_are_listed_in_app_order()
    {
        var person = await ParityPerson.CreateAsync(app, "order-pay");
        foreach (var name in Names) await person.PostOkAsync("/api/payment-methods", new { name, icon = "credit_card", color = "#0ea5e9" });

        AssertInAppOrder(Read(await person.GetJsonAsync("/api/payment-methods"), "name"));
    }

    [Fact]
    public async Task Recurring_transactions_are_listed_in_app_order_by_description()
    {
        var person = await ParityPerson.CreateAsync(app, "order-rec");
        foreach (var name in Names)
            await person.PostOkAsync("/api/recurring-transactions",
                new { description = name, amount = 10m, type = "Expense", categoryId = (int?)null, accountId = (int?)null, dayOfMonth = 3, endDate = (string?)null });

        AssertInAppOrder(Read(await person.GetJsonAsync("/api/recurring-transactions"), "description"));
    }

    [Fact]
    public async Task Bank_connections_are_listed_in_app_order_by_bank_name()
    {
        var person = await ParityPerson.CreateAsync(app, "order-bank");
        await using (var db = await person.Factory.CreateDbContextAsync(Ct))
        {
            foreach (var name in Names)
                db.BankConnections.Add(new BankConnection { UserId = person.UserId, BankName = name, BlzCode = 10000000, FinTsUrl = "https://bank.example/hbci", EncryptedUsername = "x", EncryptedPin = "x" });
            await db.SaveChangesAsync(Ct);
        }

        AssertInAppOrder(Read(await person.GetJsonAsync("/api/bank-connections"), "bankName"));
    }

    // The administrator's lists: users by user name, the lookup (people a goal or loan can be shared with) by display name.
    [Fact]
    public async Task Users_are_listed_in_app_order_by_user_name_and_the_lookup_by_display_name()
    {
        var admin = await app.AdminTokenAsync();
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var userNames = Names.Select(n => n.ToLowerInvariant() + "-" + suffix).ToArray();
        var displayNames = Names;

        for (var i = 0; i < Names.Length; i++)
        {
            var stepUp = await app.StepUpAsync(admin);
            using var client = app.Client(bearer: admin);
            client.DefaultRequestHeaders.Add("X-Klarix-StepUp", stepUp);
            var created = await client.PostAsJsonAsync("/api/users",
                new { username = userNames[i], password = ApiHelpers.UserPassword, displayName = displayNames[i] + "-" + suffix, email = "", role = "Benutzer", mustChangePassword = false }, Ct);
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        }

        using var adminClient = app.Client(bearer: admin);
        var users = await (await adminClient.GetAsync("/api/users", Ct)).JsonAsync();
        var byUserName = Read(users, "username");
        Assert.Equal(byUserName.OrderBy(e => e.Name, TextOrder.Comparer).ThenBy(e => e.Id).Select(e => e.Id), byUserName.Select(e => e.Id));
        Assert.Equal(new[] { "apfel", "äpfel", "banane", "zebra" }.Select(n => n + "-" + suffix),
            byUserName.Select(e => e.Name).Where(n => n.EndsWith("-" + suffix, StringComparison.Ordinal)));

        var lookup = Read(await adminClient.GetFromJsonAsync<JsonElement>("/api/users/lookup", Ct), "displayName");
        Assert.Equal(lookup.OrderBy(e => e.Name, TextOrder.Comparer).ThenBy(e => e.Id).Select(e => e.Id), lookup.Select(e => e.Id));
        Assert.Equal(new[] { "apfel", "Äpfel", "Banane", "zebra" }.Select(n => n + "-" + suffix),
            lookup.Select(e => e.Name).Where(n => n.EndsWith("-" + suffix, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Names_that_differ_only_in_case_keep_their_creation_order()
    {
        var person = await ParityPerson.CreateAsync(app, "order-tie");
        foreach (var name in new[] { "tee", "Tee", "TEE" }) await person.PostOkAsync("/api/lenders", new { name, icon = "account_balance", color = "#0ea5e9" });

        var tied = Read(await person.GetJsonAsync("/api/lenders"), "name").Where(e => e.Name.Equals("tee", StringComparison.OrdinalIgnoreCase)).ToArray();

        Assert.Equal(["tee", "Tee", "TEE"], tied.Select(e => e.Name));
        Assert.Equal(tied.Select(e => e.Id).Order(), tied.Select(e => e.Id));
    }
}
