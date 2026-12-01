using Klarix.Api.Data;
using Klarix.Api.Localization;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Security;

// Maintenance mode (admin setting in the database). Read on every API request, so the value is
// kept for a few seconds and dropped whenever the settings are saved or the cache is flushed.
public sealed class MaintenanceMode(IDbContextFactory<AppDbContext> factory)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(5);
    private (bool On, string Message, DateTime At)? _cached;

    public async Task<(bool On, string Message)> GetAsync()
    {
        if (_cached is { } c && DateTime.UtcNow - c.At < Ttl) return (c.On, c.Message);

        await using var db = await factory.CreateDbContextAsync();
        var values = await db.SystemSettings
            .Where(s => s.Key == AppSettingsService.Keys.MaintenanceEnabled || s.Key == AppSettingsService.Keys.MaintenanceMessage)
            .ToDictionaryAsync(s => s.Key, s => s.Value);
        var on      = values.GetValueOrDefault(AppSettingsService.Keys.MaintenanceEnabled) == "true";
        var message = values.GetValueOrDefault(AppSettingsService.Keys.MaintenanceMessage) ?? "";
        _cached = (on, message, DateTime.UtcNow);
        return (on, message);
    }

    public void Invalidate() => _cached = null;
}

public static class MaintenanceModeMiddleware
{
    // What stays reachable while the instance is in maintenance: signing in (so an administrator
    // can get in and switch it off again), the public notice, the version and the health check.
    private static readonly string[] AllowedPrefixes =
    [
        "/api/auth/",
        "/api/app-settings/public",
        "/api/version",
        "/api/health",
    ];

    // Runs after authentication: administrators keep working, everybody else gets 503.
    public static IApplicationBuilder UseMaintenanceMode(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path.Value ?? "";
            if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) ||
                AllowedPrefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            {
                await next();
                return;
            }

            var maintenance = ctx.RequestServices.GetRequiredService<MaintenanceMode>();
            var (on, message) = await maintenance.GetAsync();
            var isAdmin = ctx.User.Identity?.IsAuthenticated == true &&
                          (ctx.User.IsInRole("Administrator") || ctx.User.FindFirst("role")?.Value == "Administrator");
            if (!on || isAdmin)
            {
                await next();
                return;
            }

            ctx.Response.Headers.RetryAfter = "300";
            await ApiError.WriteAsync(ctx, StatusCodes.Status503ServiceUnavailable, ErrorCodes.Maintenance,
                // The administrator's own notice is shown as written, in every language.
                string.IsNullOrWhiteSpace(message) ? Messages.Settings.MaintenanceDefault : Msg.Verbatim(message));
        });
}

// Module switch (feature.goals / feature.debts / feature.budgets): the settings page hides the
// menu entry, this makes the API honour the switch too, so a disabled module cannot be used by
// calling the endpoints directly.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequireFeatureAttribute(string settingKey) : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var settings = context.HttpContext.RequestServices.GetRequiredService<AppSettingsService>();
        var all = await settings.GetAllAsync();
        var enabled = settingKey switch
        {
            AppSettingsService.Keys.FeatureGoals   => all.FeatureGoals,
            AppSettingsService.Keys.FeatureDebts   => all.FeatureDebts,
            AppSettingsService.Keys.FeatureBudgets => all.FeatureBudgets,
            _                                      => true,
        };
        if (!enabled)
        {
            var moduleName = settingKey switch
            {
                AppSettingsService.Keys.FeatureGoals   => Messages.Modules.Goals,
                AppSettingsService.Keys.FeatureDebts   => Messages.Modules.Debts,
                AppSettingsService.Keys.FeatureBudgets => Messages.Modules.Budgets,
                _                                      => Messages.Modules.Goals,
            };
            context.Result = new ApiErrorResult(StatusCodes.Status403Forbidden, ErrorCodes.FeatureDisabled,
                Messages.Settings.FeatureDisabled.With(moduleName));
            return;
        }
        await next();
    }
}
