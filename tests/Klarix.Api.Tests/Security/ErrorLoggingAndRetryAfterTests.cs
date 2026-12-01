using System.Net;
using Klarix.Api.Data;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Security;

// Operator log levels of deliberate 503 answers and of the expected refresh-flow 401s, and the Retry-After of every 429.
public class ErrorLoggingAndRetryAfterTests
{
    private static async Task<(DefaultHttpContext Http, CapturingLoggerProvider Log)> WriteAsync(
        int status, string code, Exception? exception = null, int? retryAfterSeconds = null, string? presetRetryAfter = null)
    {
        var log = new CapturingLoggerProvider();
        var services = new ServiceCollection().AddLogging(b => b.ClearProviders().AddProvider(log)).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = new MemoryStream();
        if (presetRetryAfter is not null) http.Response.Headers.RetryAfter = presetRetryAfter;
        await ApiError.WriteAsync(http, status, code, Msg.Verbatim("Nachricht."), exception, retryAfterSeconds: retryAfterSeconds);
        return (http, log);
    }

    // ---------- log levels ----------

    [Fact]
    public async Task A_maintenance_answer_is_logged_as_information_not_as_an_error()
    {
        var (_, log) = await WriteAsync(503, ErrorCodes.Maintenance);
        Assert.Equal(LogLevel.Information, Assert.Single(log.Entries).Level);
    }

    [Fact]
    public async Task Another_deliberate_503_without_an_exception_is_a_warning()
    {
        var (_, log) = await WriteAsync(503, ErrorCodes.SetupCodeUnavailable);
        Assert.Equal(LogLevel.Warning, Assert.Single(log.Entries).Level);
    }

    [Fact]
    public async Task A_503_that_carries_an_exception_and_every_other_5xx_stay_errors()
    {
        var (_, withException) = await WriteAsync(503, ErrorCodes.Maintenance, new InvalidOperationException("boom"));
        Assert.Equal(LogLevel.Error, Assert.Single(withException.Entries).Level);

        var (_, internalError) = await WriteAsync(500, ErrorCodes.Internal);
        Assert.Equal(LogLevel.Error, Assert.Single(internalError.Entries).Level);
    }

    [Theory]
    [InlineData(ErrorCodes.TokenExpired)]
    [InlineData(ErrorCodes.RefreshConflict)]
    public async Task The_expected_refresh_flow_answers_are_logged_at_debug_only(string code)
    {
        var log = new CapturingLoggerProvider();
        // The default minimum level of AddLogging is Information, which would hide the Debug line before it reaches the provider.
        var services = new ServiceCollection().AddLogging(b => b.ClearProviders().SetMinimumLevel(LogLevel.Debug).AddProvider(log)).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = new MemoryStream();

        await ApiError.WriteAsync(http, 401, code, Msg.Verbatim("Nachricht."));

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Debug, entry.Level);
        Assert.Equal(401, http.Response.StatusCode);
        http.Response.Body.Position = 0;
        var body = await System.Text.Json.JsonDocument.ParseAsync(http.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal("Nachricht.", body.RootElement.GetProperty("message").GetString());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("errorId").GetString()));
    }

    [Theory]
    [InlineData(401, ErrorCodes.SessionRevoked)]
    [InlineData(401, ErrorCodes.RefreshReused)]
    [InlineData(400, ErrorCodes.BadRequest)]
    public async Task Every_other_4xx_without_an_exception_stays_at_information(int status, string code)
    {
        var (_, log) = await WriteAsync(status, code);
        Assert.Equal(LogLevel.Information, Assert.Single(log.Entries).Level);
    }

    // ---------- Retry-After ----------

    [Fact]
    public async Task An_explicit_Retry_After_is_written_in_whole_seconds_with_at_least_one()
    {
        var (http, _) = await WriteAsync(429, ErrorCodes.AccountLocked, retryAfterSeconds: 900);
        Assert.Equal("900", http.Response.Headers.RetryAfter.ToString());

        var (zero, _) = await WriteAsync(429, ErrorCodes.AccountLocked, retryAfterSeconds: 0);
        Assert.Equal("1", zero.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task A_header_the_caller_already_set_is_kept_and_a_429_without_any_gets_the_default()
    {
        var (preset, _) = await WriteAsync(429, ErrorCodes.RateLimited, presetRetryAfter: "42");
        Assert.Equal("42", preset.Response.Headers.RetryAfter.ToString());

        var (none, _) = await WriteAsync(429, ErrorCodes.RateLimited);
        Assert.Equal(ApiError.DefaultRetryAfterSeconds.ToString(), none.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task Other_statuses_get_no_Retry_After_from_the_writer()
    {
        var (http, _) = await WriteAsync(400, ErrorCodes.BadRequest, retryAfterSeconds: 30);
        Assert.False(http.Response.Headers.ContainsKey("Retry-After"));
    }

    [Fact]
    public async Task The_action_result_for_a_429_passes_the_seconds_on_rounded_up()
    {
        var log = new CapturingLoggerProvider();
        var services = new ServiceCollection().AddLogging(b => b.ClearProviders().AddProvider(log)).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = new MemoryStream();

        await new ApiErrorResult(StatusCodes.Status429TooManyRequests, ErrorCodes.AccountLocked, Msg.Verbatim("Gesperrt."), retryAfterSeconds: (int)Math.Ceiling(TimeSpan.FromSeconds(899.2).TotalSeconds))
            .ExecuteResultAsync(new ActionContext { HttpContext = http });

        Assert.Equal((int)HttpStatusCode.TooManyRequests, http.Response.StatusCode);
        Assert.Equal("900", http.Response.Headers.RetryAfter.ToString());
    }
}
