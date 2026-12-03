using System.Text.Json;
using Klarix.Api.Desktop;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Klarix.Api.Controllers;

// Update check and one-click update for administrators. The check says whether
// a newer build of the installation's channel is published; the install endpoint hands a request to the updater
// container (optional, Compose profile "updater"), which does the work: the app itself has no Docker rights.
// The updater endpoints exist on the server only; their services are not registered in the Windows program, so they are
// taken per action instead of by the constructor.
[ApiController]
[Route("api/updates")]
[Authorize(Policy = Policies.AdminOnly)]
public class UpdatesController(UpdateCheckService updates)
    : ApiControllerBase
{
    private const int MaxBodyBytes = 4 * 1024;

    // State of the last check (kept on the server, so every window shows the same).
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await updates.GetStatusAsync(Language));

    // "Nach Updates suchen": asks the release source now, whatever the frequency is.
    [HttpPost("check")]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    public async Task<IActionResult> Check() => Ok(await updates.CheckAsync(force: true, Language));

    // "Aktualisieren": admin + step-up. The body is read by hand (not bound), so a malformed body is judged after the
    // step-up check, in a fixed order (authorization, step-up, then validation, then the server's checks).
    [HttpPost("install")]
    [ServerOnly]
    [EnableRateLimiting(RateLimitPolicies.Sensitive)]
    [RequireStepUp]
    public async Task<IActionResult> Install([FromServices] UpdateInstallService install, CancellationToken cancellationToken)
    {
        var body = await ReadBodyAsync(cancellationToken);
        if (body.Failure is { } failure) return failure;

        var userId = UserSecurityCache.UserIdOf(User) ?? 0;
        var userName = User.FindFirst("name")?.Value ?? "";
        var result = await install.RequestAsync(body.Input!, userId, userName);
        if (result.Error is { } error)
            return new ApiErrorResult(error.Status, error.Code, error.Message, result.Exception, errorId: result.ErrorId);
        return Accepted(new { runId = result.RunId });
    }

    // The active or the last run; 204 when none is known.
    [HttpGet("run")]
    [ServerOnly]
    public async Task<IActionResult> GetRun([FromServices] UpdateRunLogService runs)
    {
        var run = await runs.GetRunAsync(Language);
        return run is null ? NoContent() : Ok(run);
    }

    // The log of a run as plain text for the "Details" dialog (at most the last 256 KB).
    [HttpGet("run/{runId}/log")]
    [ServerOnly]
    public IActionResult GetRunLog([FromServices] UpdateExchange exchange, string runId)
    {
        var text = exchange.ReadRunLog(runId);
        return text is null
            ? new ApiErrorResult(StatusCodes.Status404NotFound, ErrorCodes.NotFound, Messages.Update.RunLogNotFound)
            : Content(text, "text/plain; charset=utf-8");
    }

    // ── Request body ──────────────────────────────────────────

    private sealed record Body(UpdateInstallInput? Input, IActionResult? Failure);

    private async Task<Body> ReadBodyAsync(CancellationToken cancellationToken)
    {
        // At most 4 KB: the body is one version string and one flag.
        using var buffer = new MemoryStream();
        var chunk = new byte[1024];
        int read;
        while ((read = await Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBodyBytes)
                return new Body(null, new ApiErrorResult(StatusCodes.Status413PayloadTooLarge, ErrorCodes.PayloadTooLarge, Messages.Request.TooLarge.With(MaxBodyBytes / 1024)));
        }

        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 4 });
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return new Body(null, new ApiErrorResult(StatusCodes.Status400BadRequest, ErrorCodes.BadRequest, Messages.Validation.BodyNotJson));
        }
        if (root.ValueKind != JsonValueKind.Object)
            return new Body(null, new ApiErrorResult(StatusCodes.Status400BadRequest, ErrorCodes.BadRequest, Messages.Validation.BodyNotJson));

        var fields = new Dictionary<string, Msg>(StringComparer.Ordinal);
        string? target = null;
        if (!root.TryGetProperty("targetVersion", out var t) || t.ValueKind != JsonValueKind.String || !ReleaseOffers.IsVersionString(target = t.GetString()))
            fields["targetVersion"] = Messages.Update.TargetVersionInvalid;

        var confirm = false;
        if (root.TryGetProperty("confirmRunningWork", out var c) && c.ValueKind != JsonValueKind.Null)
        {
            if (c.ValueKind is JsonValueKind.True or JsonValueKind.False) confirm = c.GetBoolean();
            else fields["confirmRunningWork"] = Messages.Update.ConfirmNotBoolean;
        }

        if (fields.Count > 0)
            return new Body(null, new ApiErrorResult(StatusCodes.Status400BadRequest, ErrorCodes.ValidationFailed, Messages.Validation.Summary, fields: fields));
        return new Body(new UpdateInstallInput(target!, confirm), null);
    }
}
