using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Security;

// The one error shape of the API: { code, message, errorId, details?, fields? }.
public class ApiErrorTests
{
    private sealed record Written(int Status, string ContentType, string? CacheControl, string RawBody, JsonElement Body, CapturingLoggerProvider Log);

    private static async Task<Written> WriteAsync(
        int status, string code, string message,
        Exception? exception = null, IReadOnlyDictionary<string, string>? fields = null,
        string? errorId = null, bool admin = false)
    {
        var log = new CapturingLoggerProvider();
        var services = new ServiceCollection().AddLogging(b => b.ClearProviders().AddProvider(log)).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Method = "POST";
        http.Request.Path = "/api/things";
        http.Response.Body = new MemoryStream();
        if (admin)
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Administrator")], "test"));

        await ApiError.WriteAsync(http, status, code, Msg.Verbatim(message), exception,
            fields?.ToDictionary(f => f.Key, f => Msg.Verbatim(f.Value)), errorId);

        http.Response.Body.Position = 0;
        var raw = Encoding.UTF8.GetString(((MemoryStream)http.Response.Body).ToArray());
        return new Written(http.Response.StatusCode, http.Response.ContentType ?? "", http.Response.Headers.CacheControl.ToString(),
            raw, JsonDocument.Parse(raw).RootElement.Clone(), log);
    }

    [Fact]
    public async Task The_body_has_code_message_and_a_ten_character_error_id_and_nothing_else()
    {
        var w = await WriteAsync(400, ErrorCodes.BadRequest, "Das ging nicht.");

        Assert.Equal(400, w.Status);
        Assert.Equal("bad_request", w.Body.GetProperty("code").GetString());
        Assert.Equal("Das ging nicht.", w.Body.GetProperty("message").GetString());
        Assert.Matches("^[0-9A-F]{10}$", w.Body.GetProperty("errorId").GetString()!);
        Assert.Equal(["code", "message", "errorId"], w.Body.EnumerateObject().Select(p => p.Name).ToArray());
    }

    [Fact]
    public async Task The_response_is_utf8_json_and_never_cached()
    {
        var w = await WriteAsync(404, ErrorCodes.NotFound, "x");
        Assert.StartsWith("application/json", w.ContentType);
        Assert.Contains("charset=utf-8", w.ContentType);
        Assert.Equal("no-store", w.CacheControl);
    }

    [Fact]
    public async Task Umlauts_stay_readable_in_the_raw_body_so_they_can_be_copied_from_the_network_tab()
    {
        var w = await WriteAsync(400, ErrorCodes.BadRequest, "Größe über Maß: „zu groß“");
        Assert.Contains("Größe über Maß: „zu groß“", w.RawBody);
        Assert.DoesNotContain("\\u00", w.RawBody);
    }

    [Fact]
    public async Task HTML_sensitive_characters_are_still_escaped()
    {
        var w = await WriteAsync(400, ErrorCodes.BadRequest, "<script>alert(1)</script>");
        Assert.DoesNotContain("<script>", w.RawBody);
        Assert.Equal("<script>alert(1)</script>", w.Body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Field_errors_are_included_under_fields()
    {
        var fields = new Dictionary<string, string> { ["amount"] = "Pflichtfeld fehlt.", ["name"] = "Zu lang." };
        var w = await WriteAsync(400, ErrorCodes.ValidationFailed, "Einige Eingaben sind ungültig.", fields: fields);

        var f = w.Body.GetProperty("fields");
        Assert.Equal("Pflichtfeld fehlt.", f.GetProperty("amount").GetString());
        Assert.Equal("Zu lang.", f.GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_given_error_id_is_used_as_is()
    {
        var w = await WriteAsync(400, ErrorCodes.BadRequest, "x", errorId: "ABCDEF0123");
        Assert.Equal("ABCDEF0123", w.Body.GetProperty("errorId").GetString());
    }

    [Fact]
    public void Error_ids_are_random()
    {
        Assert.Equal(200, Enumerable.Range(0, 200).Select(_ => ApiError.NewErrorId()).Distinct().Count());
    }

    [Fact]
    public async Task The_raw_exception_never_reaches_a_normal_user()
    {
        var leaked = TestSecrets.WrongPassword();
        var ex = new InvalidOperationException($"password={leaked} at C:\\internal\\path.cs:12");
        var w = await WriteAsync(500, ErrorCodes.Internal, "Interner Fehler.", ex);

        Assert.False(w.Body.TryGetProperty("details", out _));
        Assert.DoesNotContain(leaked, w.RawBody);
        Assert.DoesNotContain("InvalidOperationException", w.RawBody);
    }

    [Fact]
    public async Task Administrators_get_the_technical_details()
    {
        var ex = new InvalidOperationException("kaputt");
        var w = await WriteAsync(500, ErrorCodes.Internal, "Interner Fehler.", ex, admin: true);

        Assert.Equal("System.InvalidOperationException: kaputt", w.Body.GetProperty("details").GetString());
    }

    [Fact]
    public async Task Details_need_an_exception_even_for_administrators()
    {
        var w = await WriteAsync(400, ErrorCodes.BadRequest, "x", admin: true);
        Assert.False(w.Body.TryGetProperty("details", out _));
    }

    [Fact]
    public async Task Server_errors_are_logged_with_the_error_id_and_the_exception()
    {
        var ex = new InvalidOperationException("boom");
        var w = await WriteAsync(500, ErrorCodes.Internal, "Interner Fehler.", ex);
        var id = w.Body.GetProperty("errorId").GetString()!;

        var entry = Assert.Single(w.Log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(ApiError.LoggerCategory, entry.Category);
        Assert.Contains(id, entry.Message);
        Assert.Contains("500", entry.Message);
        Assert.Contains("internal_error", entry.Message);
        Assert.Contains("/api/things", entry.Message);
        Assert.Same(ex, entry.Exception);
    }

    [Fact]
    public async Task Client_errors_are_logged_below_error_level()
    {
        var plain = await WriteAsync(400, ErrorCodes.BadRequest, "x");
        Assert.Equal(LogLevel.Information, Assert.Single(plain.Log.Entries).Level);

        var withException = await WriteAsync(400, ErrorCodes.BadRequest, "x", new FormatException("bad"));
        Assert.Equal(LogLevel.Warning, Assert.Single(withException.Log.Entries).Level);
    }

    [Fact]
    public async Task ApiErrorResult_writes_through_the_same_writer()
    {
        var log = new CapturingLoggerProvider();
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging(b => b.ClearProviders().AddProvider(log)).BuildServiceProvider(),
        };
        http.Response.Body = new MemoryStream();
        var result = new ApiErrorResult(StatusCodes.Status403Forbidden, ErrorCodes.AdminRequired, Msg.Verbatim("Nur für Administratoren."));

        await result.ExecuteResultAsync(new ActionContext { HttpContext = http });

        Assert.Equal(403, http.Response.StatusCode);
        http.Response.Body.Position = 0;
        using var doc = JsonDocument.Parse(http.Response.Body);
        Assert.Equal("auth.admin_required", doc.RootElement.GetProperty("code").GetString());
        Assert.Equal(403, result.Status);
    }

    private sealed class Probe : ApiControllerBase
    {
        public static ApiErrorResult BadRequest(string c, string m) => (ApiErrorResult)BadRequestError(c, Msg.Verbatim(m));
        public static ApiErrorResult NotFound(string m) => (ApiErrorResult)NotFoundError(Msg.Verbatim(m));
        public static ApiErrorResult Forbidden(string c, string m) => (ApiErrorResult)ForbiddenError(c, Msg.Verbatim(m));
        public static ApiErrorResult Unauthorized(string c, string m) => (ApiErrorResult)UnauthorizedError(c, Msg.Verbatim(m));
        public static ApiErrorResult FromAppError(AppError e) => (ApiErrorResult)Fail(e);
    }

    [Fact]
    public void Controller_helpers_produce_the_matching_status_and_code()
    {
        Assert.Equal((400, "x.y"), (Probe.BadRequest("x.y", "m").Status, Probe.BadRequest("x.y", "m").Code));
        Assert.Equal((404, "not_found"), (Probe.NotFound("m").Status, Probe.NotFound("m").Code));
        Assert.Equal((403, "forbidden"), (Probe.Forbidden("forbidden", "m").Status, Probe.Forbidden("forbidden", "m").Code));
        Assert.Equal((401, "auth.unauthenticated"), (Probe.Unauthorized("auth.unauthenticated", "m").Status, Probe.Unauthorized("auth.unauthenticated", "m").Code));

        var fromApp = Probe.FromAppError(new AppError(ErrorCodes.Conflict, Msg.Verbatim("m"), StatusCodes.Status409Conflict));
        Assert.Equal((409, "conflict"), (fromApp.Status, fromApp.Code));
        Assert.Equal(400, new AppError("c", Msg.Verbatim("m")).Status);   // default status of an AppError
    }

    // ---------- the code list is a contract with the frontend ----------

    private static IEnumerable<string> AllCodes() =>
        typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!);

    [Fact]
    public void Error_codes_are_unique_and_machine_readable()
    {
        var codes = AllCodes().ToList();
        Assert.NotEmpty(codes);
        Assert.Equal(codes.Count, codes.Distinct().Count());
        // At most two dots: the codes of the Windows program's update are "update.desktop.<reason>".
        Assert.All(codes, c => Assert.Matches(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*){0,2}$", c));
    }

    [Theory]
    // Codes the frontend keys behaviour on (redirects, re-auth dialogs, retry). They must never change meaning.
    [InlineData("host_not_allowed")]
    [InlineData("csrf_header_missing")]
    [InlineData("validation_failed")]
    [InlineData("rate_limited")]
    [InlineData("concurrent_change")]
    [InlineData("auth.unauthenticated")]
    [InlineData("auth.token_expired")]
    [InlineData("auth.session_revoked")]
    [InlineData("auth.account_locked")]
    [InlineData("auth.admin_required")]
    [InlineData("auth.step_up_required")]
    [InlineData("auth.password_change_required")]
    [InlineData("auth.two_factor_setup_required")]
    [InlineData("setup.code_invalid")]
    [InlineData("setup.already_done")]
    [InlineData("reference.not_owned")]
    [InlineData("feature.disabled")]
    [InlineData("maintenance")]
    public void Contract_codes_keep_their_wire_value(string code)
    {
        Assert.Contains(code, AllCodes());
    }
}
