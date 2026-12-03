using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Klarix.Api.Data;
using Klarix.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Klarix.Api.Tests.Parity;

// A signed-in ordinary user of a test app, for the parity tests that talk to the real API on SQLite. Invented data only.
internal sealed class ParityPerson
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly KlarixApp _app;

    private ParityPerson(KlarixApp app, string token, int userId)
    {
        _app = app;
        Token = token;
        UserId = userId;
    }

    public string Token { get; }
    public int UserId { get; }

    public static async Task<ParityPerson> CreateAsync(KlarixApp app, string namePrefix)
    {
        var admin = await app.AdminTokenAsync();
        var name = namePrefix + "-" + Guid.NewGuid().ToString("N")[..8];
        await ApiHelpers.CreateUserAsync(app, admin, name);
        var signedIn = await ApiHelpers.LoginAsync(app, name);
        return new ParityPerson(app, signedIn.Token, signedIn.UserId);
    }

    public IDbContextFactory<AppDbContext> Factory => _app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();

    public HttpClient Client() => _app.Client(bearer: Token);

    public async Task<JsonElement> GetJsonAsync(string url)
    {
        using var client = Client();
        var response = await client.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.JsonAsync();
    }

    public async Task<HttpResponseMessage> PostAsync(string url, object body)
    {
        using var client = Client();
        return await client.PostAsJsonAsync(url, body, Ct);
    }

    public async Task<JsonElement> PostOkAsync(string url, object body)
    {
        var response = await PostAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, $"POST {url} failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        return await response.JsonAsync();
    }

    // A request whose JSON is written by hand, so a number such as 0.005 reaches the server digit for digit (no double in between).
    public async Task<HttpResponseMessage> SendRawJsonAsync(HttpMethod method, string url, string json)
    {
        using var client = Client();
        using var request = new HttpRequestMessage(method, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        return await client.SendAsync(request, Ct);
    }

    public static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
}
