using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using Klarix.Api.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Klarix.Api.Security;

// Step-up re-authentication for admin actions that expose or replace other users' data
// (password/2FA reset, role change, deleting accounts, security settings). A stolen 15-minute
// access token alone must not be enough for those: the admin re-enters the password (plus a TOTP
// code when TOTP is enabled) at POST /api/auth/step-up and gets a short-lived token that the
// frontend sends as X-Klarix-StepUp on the protected requests.
public sealed class StepUpService(TimeProvider? time = null)
{
    public const string HeaderName = "X-Klarix-StepUp";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private const int MaxEntries = 10_000;

    private sealed record Grant(int UserId, DateTime ExpiresAt);
    private readonly ConcurrentDictionary<string, Grant> _grants = new(StringComparer.Ordinal);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public string Issue(int userId)
    {
        Prune();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _grants[token] = new Grant(userId, Now.Add(Lifetime));
        return token;
    }

    public bool IsValid(string? token, int userId)
    {
        if (string.IsNullOrEmpty(token) || !_grants.TryGetValue(token, out var g)) return false;
        if (g.ExpiresAt < Now) { _grants.TryRemove(token, out _); return false; }
        return g.UserId == userId;
    }

    public void RevokeAllFor(int userId)
    {
        foreach (var (k, g) in _grants)
            if (g.UserId == userId) _grants.TryRemove(k, out _);
    }

    private void Prune()
    {
        var now = Now;
        if (_grants.Count < 100 && Random.Shared.Next(20) != 0) return;
        foreach (var (k, g) in _grants)
            if (g.ExpiresAt < now) _grants.TryRemove(k, out _);
        if (_grants.Count >= MaxEntries)
            foreach (var k in _grants.Keys.Take(_grants.Count - MaxEntries + 1)) _grants.TryRemove(k, out _);
    }
}

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class RequireStepUpAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var stepUp = http.RequestServices.GetRequiredService<StepUpService>();
        var sub = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(sub, out var userId) || !stepUp.IsValid(http.Request.Headers[StepUpService.HeaderName], userId))
        {
            context.Result = new ApiErrorResult(StatusCodes.Status403Forbidden, ErrorCodes.StepUpRequired,
                Messages.Auth.StepUpRequired);
            return;
        }
        await next();
    }
}
