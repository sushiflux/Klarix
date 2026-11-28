using Klarix.Api.Security;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Security;

// Lifetime of a step-up token (5 minutes) with a fake clock.
public class StepUpClockTests
{
    private static (StepUpService Svc, FakeTimeProvider Clock) Create()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 26, 8, 0, 0, TimeSpan.Zero));
        return (new StepUpService(clock), clock);
    }

    [Fact]
    public void The_lifetime_is_five_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), StepUpService.Lifetime);
    }

    [Fact]
    public void A_token_is_valid_until_its_lifetime_is_over()
    {
        var (svc, clock) = Create();
        var token = svc.Issue(1);

        clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));
        Assert.True(svc.IsValid(token, 1));

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(svc.IsValid(token, 1), "still valid at the exact expiry instant");

        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(svc.IsValid(token, 1));
    }

    [Fact]
    public void An_expired_token_stays_invalid_when_asked_again()
    {
        var (svc, clock) = Create();
        var token = svc.Issue(1);
        clock.Advance(TimeSpan.FromMinutes(6));

        Assert.False(svc.IsValid(token, 1));
        Assert.False(svc.IsValid(token, 1));
    }

    [Fact]
    public void Tokens_expire_independently_of_each_other()
    {
        var (svc, clock) = Create();
        var first = svc.Issue(1);
        clock.Advance(TimeSpan.FromMinutes(3));
        var second = svc.Issue(1);

        clock.Advance(TimeSpan.FromMinutes(3));
        Assert.False(svc.IsValid(first, 1));
        Assert.True(svc.IsValid(second, 1));
    }

    [Fact]
    public void Use_does_not_extend_the_lifetime()
    {
        var (svc, clock) = Create();
        var token = svc.Issue(1);

        for (var i = 0; i < 4; i++)
        {
            clock.Advance(TimeSpan.FromMinutes(1));
            Assert.True(svc.IsValid(token, 1));
        }
        clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));

        Assert.False(svc.IsValid(token, 1));
    }

    [Fact]
    public void Issuing_after_expiry_cleans_up_old_tokens_without_touching_new_ones()
    {
        var (svc, clock) = Create();
        var old = Enumerable.Range(0, 150).Select(_ => svc.Issue(1)).ToList();
        clock.Advance(TimeSpan.FromMinutes(6));

        // Prune runs inside Issue once 100 or more entries exist.
        var fresh = svc.Issue(1);

        Assert.True(svc.IsValid(fresh, 1));
        Assert.All(old, t => Assert.False(svc.IsValid(t, 1)));
    }
}
