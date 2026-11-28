using System.Security.Claims;
using Klarix.Api.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Klarix.Api.Tests.Security;

// Step-up token (X-Klarix-StepUp) for admin actions, and the action filter that enforces it.
public class StepUpTests
{
    [Fact]
    public void A_token_is_64_hex_characters_random_and_unique()
    {
        var svc = new StepUpService();
        var tokens = Enumerable.Range(0, 100).Select(_ => svc.Issue(1)).ToList();

        Assert.All(tokens, t => Assert.Matches("^[0-9A-F]{64}$", t));
        Assert.Equal(100, tokens.Distinct().Count());
    }

    [Fact]
    public void A_token_is_valid_for_the_user_it_was_issued_to_and_for_nobody_else()
    {
        var svc = new StepUpService();
        var token = svc.Issue(7);

        Assert.True(svc.IsValid(token, 7));
        Assert.False(svc.IsValid(token, 8));
        Assert.True(svc.IsValid(token, 7), "validation does not consume the token inside its lifetime");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
    public void Missing_or_unknown_tokens_are_invalid(string? token)
    {
        Assert.False(new StepUpService().IsValid(token, 1));
    }

    [Fact]
    public void Tokens_are_case_sensitive()
    {
        var svc = new StepUpService();
        var token = svc.Issue(1);
        Assert.False(svc.IsValid(token.ToLowerInvariant(), 1));
    }

    [Fact]
    public void The_lifetime_is_five_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), StepUpService.Lifetime);
    }

    [Fact]
    public void RevokeAllFor_ends_every_token_of_that_user_only()
    {
        var svc = new StepUpService();
        var a1 = svc.Issue(1);
        var a2 = svc.Issue(1);
        var b = svc.Issue(2);

        svc.RevokeAllFor(1);

        Assert.False(svc.IsValid(a1, 1));
        Assert.False(svc.IsValid(a2, 1));
        Assert.True(svc.IsValid(b, 2));
    }

    // ---------- the [RequireStepUp] filter ----------

    private static async Task<(ActionExecutingContext Context, bool NextCalled)> RunFilterAsync(
        StepUpService svc, string? userId, string? headerToken)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(svc).BuildServiceProvider(),
        };
        if (userId is not null)
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test"));
        if (headerToken is not null)
            http.Request.Headers[StepUpService.HeaderName] = headerToken;

        var actionContext = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var context = new ActionExecutingContext(actionContext, new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());
        var nextCalled = false;
        await new RequireStepUpAttribute().OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(actionContext, new List<IFilterMetadata>(), new object()));
        });
        return (context, nextCalled);
    }

    [Fact]
    public async Task The_filter_lets_a_valid_token_of_the_signed_in_user_through()
    {
        var svc = new StepUpService();
        var (context, nextCalled) = await RunFilterAsync(svc, "5", svc.Issue(5));

        Assert.True(nextCalled);
        Assert.Null(context.Result);
    }

    [Fact]
    public async Task The_filter_answers_403_step_up_required_without_the_header()
    {
        var (context, nextCalled) = await RunFilterAsync(new StepUpService(), "5", headerToken: null);

        Assert.False(nextCalled);
        var result = Assert.IsType<ApiErrorResult>(context.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, result.Status);
        Assert.Equal(ErrorCodes.StepUpRequired, result.Code);
        Assert.Equal("auth.step_up_required", result.Code);
    }

    [Fact]
    public async Task The_filter_refuses_a_token_issued_to_another_user()
    {
        var svc = new StepUpService();
        var (context, nextCalled) = await RunFilterAsync(svc, "5", svc.Issue(6));

        Assert.False(nextCalled);
        Assert.IsType<ApiErrorResult>(context.Result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-number")]
    [InlineData("")]
    public async Task The_filter_refuses_when_the_user_id_claim_is_missing_or_not_numeric(string? userId)
    {
        var svc = new StepUpService();
        var (context, nextCalled) = await RunFilterAsync(svc, userId, svc.Issue(5));

        Assert.False(nextCalled);
        Assert.IsType<ApiErrorResult>(context.Result);
    }

    [Fact]
    public async Task The_filter_refuses_a_revoked_token()
    {
        var svc = new StepUpService();
        var token = svc.Issue(5);
        svc.RevokeAllFor(5);

        var (context, nextCalled) = await RunFilterAsync(svc, "5", token);

        Assert.False(nextCalled);
        Assert.IsType<ApiErrorResult>(context.Result);
    }
}
