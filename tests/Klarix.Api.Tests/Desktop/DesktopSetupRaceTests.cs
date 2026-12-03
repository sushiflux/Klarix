using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Desktop;

// Without a setup code, "nobody there yet" is the only thing between a request and the administrator role: several setups
// at the same moment must still produce exactly one account.
[Collection(DesktopCollection.Name)]
public sealed class DesktopSetupRaceTests(DesktopSetupRaceTests.App app) : IClassFixture<DesktopSetupRaceTests.App>
{
    public sealed class App : DesktopApp;

    [Fact]
    public async Task Concurrent_setups_create_exactly_one_administrator()
    {
        var ct = TestContext.Current.CancellationToken;
        var attempts = Enumerable.Range(1, 6).Select(async i =>
        {
            using var client = app.Client();
            return await client.PostAsJsonAsync("/api/auth/setup",
                new { username = $"gleichzeitig{i}", password = TestSecrets.Password(), displayName = $"Gleichzeitig {i}" }, ct);
        }).ToList();
        var responses = await Task.WhenAll(attempts);

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        using var check = app.Client();
        var status = await (await check.GetAsync("/api/auth/setup-required", ct)).JsonAsync();
        Assert.False(status.GetProperty("required").GetBoolean());
    }
}
