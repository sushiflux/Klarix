using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Klarix.Api.Tests.Support;

// Small helpers for the full-app tests: create users as the administrator, sign in, read settings.
public static class ApiHelpers
{
    public static readonly string UserPassword = TestSecrets.Password();   // generated per test run

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public sealed record SignedIn(string Token, int UserId, HttpResponseMessage Response);

    // Creates a user through POST /api/users (administrator + step-up) and returns its id.
    public static async Task<int> CreateUserAsync(
        KlarixApp app, string adminToken, string username, string role = "Benutzer", bool mustChangePassword = false)
    {
        var stepUp = await app.StepUpAsync(adminToken);
        using var client = app.Client(bearer: adminToken);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", stepUp);
        var response = await client.PostAsJsonAsync("/api/users",
            new { username, password = UserPassword, displayName = username, email = "", role, mustChangePassword }, Ct);
        Assert.True(response.IsSuccessStatusCode, $"creating {username} failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.JsonAsync()).GetProperty("id").GetInt32();
    }

    public static async Task<SignedIn> LoginAsync(KlarixApp app, string username, string? password = null, string? remoteIp = null)
    {
        using var client = app.Client(remoteIp);
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password = password ?? UserPassword }, Ct);
        response.EnsureSuccessStatusCode();
        var body = await response.JsonAsync();
        return new SignedIn(body.GetProperty("token").GetString()!, body.GetProperty("userId").GetInt32(), response);
    }

    // GET /api/app-settings as administrator, modified, sent back with the step-up token.
    public static async Task<HttpResponseMessage> SaveSettingsAsync(
        KlarixApp app, string adminToken, string? stepUp, Action<JsonObject>? change = null)
    {
        using var client = app.Client(bearer: adminToken);
        var current = JsonNode.Parse(await client.GetStringAsync("/api/app-settings", Ct))!.AsObject();
        change?.Invoke(current);
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/app-settings") { Content = JsonContent.Create(current) };
        if (stepUp is not null) request.Headers.Add("X-Klarix-StepUp", stepUp);
        return await client.SendAsync(request, Ct);
    }

    public static string? CookieValue(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal))
            : null;
}
