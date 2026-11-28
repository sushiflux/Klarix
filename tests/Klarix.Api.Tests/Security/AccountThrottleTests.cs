using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Security;

// Per-account lockout after repeated failed secret checks (password, TOTP, step-up).
// Time-dependent behaviour (window, lockout end, 24 h memory) is in AccountThrottleClockTests.
public class AccountThrottleTests
{
    private static readonly TimeSpan Base = TimeSpan.FromMinutes(15);

    private static (AccountThrottle Throttle, CapturingLogger<AccountThrottle> Log) Create()
    {
        var log = new CapturingLogger<AccountThrottle>();
        return (new AccountThrottle(log), log);
    }

    private static TimeSpan? FailTimes(AccountThrottle t, string key, int times)
    {
        TimeSpan? last = null;
        for (var i = 0; i < times; i++) last = t.RegisterFailure(key);
        return last;
    }

    [Fact]
    public void An_unknown_key_is_not_locked()
    {
        Assert.Null(Create().Throttle.LockedFor("login:NOBODY"));
    }

    [Fact]
    public void Four_failures_do_not_lock_the_fifth_does()
    {
        var (t, _) = Create();
        for (var i = 1; i < AccountThrottle.MaxFailures; i++)
        {
            Assert.Null(t.RegisterFailure("login:ALICE"));
            Assert.Null(t.LockedFor("login:ALICE"));
        }

        var lockout = t.RegisterFailure("login:ALICE");

        Assert.Equal(Base, lockout);
        Assert.NotNull(t.LockedFor("login:ALICE"));
        Assert.InRange(t.LockedFor("login:ALICE")!.Value, Base - TimeSpan.FromSeconds(30), Base);
    }

    [Fact]
    public void Keys_are_independent_so_one_account_cannot_lock_another()
    {
        var (t, _) = Create();
        FailTimes(t, "login:ALICE", AccountThrottle.MaxFailures);

        Assert.NotNull(t.LockedFor("login:ALICE"));
        Assert.Null(t.LockedFor("login:BOB"));
        Assert.Null(t.LockedFor("2fa:1"));
    }

    [Fact]
    public void A_name_that_does_not_exist_is_locked_exactly_like_a_real_one()
    {
        // Lockout must not reveal which accounts are real: the throttle has no notion of existing accounts.
        var (t, _) = Create();
        FailTimes(t, "login:NO-SUCH-USER-" + Guid.NewGuid(), 1);
        var key = "login:GHOST";
        Assert.Equal(Base, FailTimes(t, key, AccountThrottle.MaxFailures));
        Assert.NotNull(t.LockedFor(key));
    }

    [Fact]
    public void Reset_after_a_successful_check_clears_failures_and_lock()
    {
        var (t, _) = Create();
        FailTimes(t, "login:ALICE", AccountThrottle.MaxFailures - 1);
        t.Reset("login:ALICE");
        // Four more failures must not lock: the counter started over.
        Assert.Null(FailTimes(t, "login:ALICE", AccountThrottle.MaxFailures - 1));

        FailTimes(t, "login:BOB", AccountThrottle.MaxFailures);
        Assert.NotNull(t.LockedFor("login:BOB"));
        t.Reset("login:BOB");
        Assert.Null(t.LockedFor("login:BOB"));
    }

    [Fact]
    public void Reset_of_an_unknown_key_is_harmless()
    {
        Create().Throttle.Reset("nothing");
    }

    [Fact]
    public void Repeated_lockouts_double_up_to_four_hours()
    {
        var (t, _) = Create();
        var expected = new[] { 15, 30, 60, 120, 240, 240, 240 };
        foreach (var minutes in expected)
        {
            var lockout = FailTimes(t, "login:ALICE", AccountThrottle.MaxFailures);
            Assert.Equal(TimeSpan.FromMinutes(minutes), lockout);
        }
    }

    [Fact]
    public void A_lockout_is_logged_with_its_duration_and_the_key()
    {
        var (t, log) = Create();
        FailTimes(t, "login:ALICE", AccountThrottle.MaxFailures);

        var entry = Assert.Single(log.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("login:ALICE", entry.Message);
        Assert.Contains("15", entry.Message);
    }

    [Fact]
    public async Task Concurrent_failures_trigger_exactly_one_lockout_at_the_threshold()
    {
        var (t, _) = Create();
        var results = await Task.WhenAll(Enumerable.Range(0, AccountThrottle.MaxFailures)
            .Select(_ => Task.Run(() => t.RegisterFailure("login:RACE"), TestContext.Current.CancellationToken)));

        Assert.Single(results, r => r is not null);
        Assert.NotNull(t.LockedFor("login:RACE"));
    }

    [Theory]
    [InlineData(1, "1")]
    [InlineData(59, "1")]
    [InlineData(60, "1")]
    [InlineData(61, "2")]
    [InlineData(14 * 60 + 1, "15")]
    [InlineData(15 * 60, "15")]
    public void Minutes_rounds_up_and_is_never_below_one(int seconds, string expected)
    {
        Assert.Equal(expected, AccountThrottle.Minutes(TimeSpan.FromSeconds(seconds)));
        Assert.Equal("1", AccountThrottle.Minutes(TimeSpan.Zero));
    }
}
