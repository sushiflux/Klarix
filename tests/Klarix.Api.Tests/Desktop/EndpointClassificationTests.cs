using Klarix.Api.Desktop;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Klarix.Api.Tests.Desktop;

// Every endpoint is decided for both editions: [ServerOnly], [DesktopOnly], [RequiresPasskeys] or listed below as present in
// both. A new endpoint fails this test until someone has made that decision, so nothing ends up reachable in the Windows
// program (or on the server) by accident.
[Collection(DesktopCollection.Name)]
public sealed class EndpointClassificationTests(EndpointClassificationTests.App app) : IClassFixture<EndpointClassificationTests.App>
{
    public sealed class App : DesktopApp;

    // Present in both editions, exactly as on the server.
    private static readonly HashSet<string> BothEditions = new(StringComparer.Ordinal)
    {
        "DELETE api/accounts/{id:int}",
        "DELETE api/bank-connections/{id:int}",
        "DELETE api/bank-connections/{id:int}/sync/{key}",
        "DELETE api/budgets/{id:int}",
        "DELETE api/categories/{id:int}",
        "DELETE api/debts/{id}",
        "DELETE api/goals/{id}",
        "DELETE api/lenders/{id:int}",
        "DELETE api/payment-methods/{id:int}",
        "DELETE api/profile/webauthn/{id:int}",
        "DELETE api/recurring-transactions/{id:int}",
        "DELETE api/transactions/all",
        "DELETE api/transactions/bulk",
        "DELETE api/transactions/{id:int}",
        "DELETE api/users/{id:int}",
        "GET api/about/licenses",
        "GET api/accounts",
        "GET api/activity-log",
        "GET api/activity-log/actions",
        "GET api/anomalies",
        "GET api/app-settings",
        "GET api/app-settings/public",
        "GET api/auth/me",
        "GET api/auth/rules",
        "GET api/auth/setup-required",
        "GET api/bank-connections",
        "GET api/bank-connections/{id:int}/sync/{key}",
        "GET api/budgets",
        "GET api/categories",
        "GET api/countdown",
        "GET api/dashboard",
        "GET api/dashboard/settings",
        "GET api/debts",
        "GET api/goals",
        "GET api/health",
        "GET api/lenders",
        "GET api/payment-methods",
        "GET api/profile",
        "GET api/profile/2fa/status",
        "GET api/profile/webauthn",
        "GET api/recurring-transactions",
        "GET api/recurring-transactions/suggestions",
        "GET api/system/backups",
        "GET api/system/db-stats",
        "GET api/system/info",
        "GET api/system/server-stats",
        "GET api/thresholds",
        "GET api/transactions",
        "GET api/transactions/by-type",
        "GET api/updates",
        "GET api/users",
        "GET api/users/lookup",
        "GET api/version",
        "GET api/whats-new",
        "GET api/whats-new/history",
        "PATCH api/accounts/{id:int}/balance",
        "PATCH api/recurring-transactions/{id:int}/toggle",
        "PATCH api/transactions/bulk-category",
        "POST api/accounts",
        "POST api/app-settings/flush-cache",
        "POST api/auth/login",
        "POST api/auth/login/verify-2fa",
        "POST api/auth/logout",
        "POST api/auth/refresh",
        "POST api/auth/setup",
        "POST api/auth/step-up",
        "POST api/bank-connections",
        "POST api/bank-connections/{id:int}/sync",
        "POST api/bank-connections/{id:int}/sync/start",
        "POST api/bank-connections/{id:int}/sync/{key}/tan",
        "POST api/categories",
        "POST api/debts",
        "POST api/debts/{id}/pay",
        "POST api/goals",
        "POST api/goals/{id}/deposit",
        "POST api/lenders",
        "POST api/payment-methods",
        "POST api/profile/2fa/confirm",
        "POST api/profile/2fa/disable",
        "POST api/profile/2fa/setup",
        "POST api/recurring-transactions",
        "POST api/recurring-transactions/suggestions/dismiss",
        "POST api/system/backups",
        "POST api/updates/check",
        "POST api/users",
        "POST api/whats-new/seen",
        "PUT api/accounts/{id:int}",
        "PUT api/app-settings",
        "PUT api/bank-connections/{id:int}",
        "PUT api/budgets",
        "PUT api/categories/{id:int}",
        "PUT api/dashboard/settings",
        "PUT api/debts/{id}",
        "PUT api/goals/{id}",
        "PUT api/lenders/{id:int}",
        "PUT api/payment-methods/{id:int}",
        "PUT api/profile",
        "PUT api/profile/password",
        "PUT api/thresholds/{metric}",
        "PUT api/transactions/{id:int}",
        "PUT api/users/{id:int}",
        "PUT api/users/{id:int}/2fa/reset",
        "PUT api/users/{id:int}/password",
    };

    private static readonly HashSet<string> ExpectedServerOnly = new(StringComparer.Ordinal)
    {
        "POST api/updates/install",
        "GET api/updates/run",
        "GET api/updates/run/{runId}/log",
        "GET api/system/connection",
    };

    private static readonly HashSet<string> ExpectedDesktopOnly = new(StringComparer.Ordinal)
    {
        "GET api/desktop",
        "PUT api/desktop/autostart",
        "POST api/desktop/open",
        "POST api/updates/desktop/download",
        "POST api/updates/desktop/restart",
        "PUT api/updates/desktop/apply-on-exit",
    };

    private static readonly HashSet<string> ExpectedPasskeys = new(StringComparer.Ordinal)
    {
        "POST api/auth/login/webauthn/begin",
        "POST api/auth/login/webauthn/complete",
        "POST api/auth/login/passkey/begin",
        "POST api/auth/login/passkey/complete",
        "POST api/profile/webauthn/register/begin",
        "POST api/profile/webauthn/register/complete",
    };

    private sealed record Ep(string Name, EndpointMetadataCollection Metadata);

    private List<Ep> Endpoints() =>
        ((IEndpointRouteBuilder)app.App).DataSources
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => e.Order != int.MaxValue)   // the two fallbacks (unknown API address, SPA) are not endpoints of their own
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["ANY"])
                .Select(m => new Ep($"{m} {e.RoutePattern.RawText!.TrimStart('/')}", e.Metadata)))
            .ToList();

    private static bool Has<T>(Ep e) where T : class => e.Metadata.GetMetadata<T>() is not null;

    [Fact]
    public void Every_endpoint_is_classified()
    {
        var all = Endpoints();
        Assert.True(all.Count > 100, $"only {all.Count} endpoints found; did the enumeration break?");

        var unclassified = all
            .Where(e => !Has<ServerOnlyAttribute>(e) && !Has<DesktopOnlyAttribute>(e) && !Has<RequiresPasskeysAttribute>(e) &&
                        !BothEditions.Contains(e.Name))
            .Select(e => e.Name)
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.True(unclassified.Count == 0,
            "Endpoints without an edition decision ([ServerOnly], [DesktopOnly], [RequiresPasskeys] or the BothEditions list):\n" +
            string.Join("\n", unclassified.Select(n => $"        \"{n}\",")));
    }

    [Fact]
    public void The_list_of_shared_endpoints_names_only_existing_unmarked_endpoints()
    {
        var unmarked = Endpoints()
            .Where(e => !Has<ServerOnlyAttribute>(e) && !Has<DesktopOnlyAttribute>(e) && !Has<RequiresPasskeysAttribute>(e))
            .Select(e => e.Name)
            .ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(BothEditions, n => !unmarked.Contains(n));
    }

    [Fact]
    public void The_edition_specific_endpoints_are_exactly_the_decided_ones()
    {
        var all = Endpoints();
        Assert.Equal(ExpectedServerOnly.Order(), all.Where(Has<ServerOnlyAttribute>).Select(e => e.Name).Order());
        Assert.Equal(ExpectedDesktopOnly.Order(), all.Where(Has<DesktopOnlyAttribute>).Select(e => e.Name).Order());
        Assert.Equal(ExpectedPasskeys.Order(), all.Where(Has<RequiresPasskeysAttribute>).Select(e => e.Name).Order());
        Assert.DoesNotContain(all, e => Has<ServerOnlyAttribute>(e) && Has<DesktopOnlyAttribute>(e));
    }

    [Fact]
    public void The_endpoints_that_install_software_are_rate_limited_like_the_other_sensitive_ones()
    {
        var update = Endpoints().Where(e => e.Name.Contains("api/updates/desktop/", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, update.Count);
        foreach (var e in update)
        {
            var limits = e.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>().Select(a => a.PolicyName);
            Assert.Contains(RateLimitPolicies.Sensitive, limits);
        }
    }

    [Fact]
    public void Every_program_endpoint_is_for_administrators_only()
    {
        foreach (var e in Endpoints().Where(Has<DesktopOnlyAttribute>))
        {
            var policies = e.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy);
            Assert.Contains(Policies.AdminOnly, policies);
            Assert.Null(e.Metadata.GetMetadata<IAllowAnonymous>());
        }
    }
}
