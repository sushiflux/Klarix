using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Security;

// Time-dependent rules of AccountThrottle with a fake clock: counting window (15 min), lockout end,
// escalation memory (24 h).
public class AccountThrottleClockTests
{
    private static readonly TimeSpan Base = TimeSpan.FromMinutes(15);
    private const string Key = "login:ALICE";

    private static (AccountThrottle Throttle, FakeTimeProvider Clock) Create()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 26, 8, 0, 0, TimeSpan.Zero));
        return (new AccountThrottle(new CapturingLogger<AccountThrottle>(), clock), clock);
    }

    private static TimeSpan? Fail(AccountThrottle t, int times, string key = Key)
    {
        TimeSpan? last = null;
        for (var i = 0; i < times; i++) last = t.RegisterFailure(key);
        return last;
    }

    [Fact]
    public void The_remaining_lockout_counts_down_with_the_clock()
    {
        var (t, clock) = Create();
        Fail(t, AccountThrottle.MaxFailures);
        Assert.Equal(Base, t.LockedFor(Key));

        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(TimeSpan.FromMinutes(5), t.LockedFor(Key));
    }

    [Fact]
    public void The_lockout_ends_exactly_when_its_time_is_up()
    {
        var (t, clock) = Create();
        Fail(t, AccountThrottle.MaxFailures);

        clock.Advance(Base - TimeSpan.FromSeconds(1));
        Assert.Equal(TimeSpan.FromSeconds(1), t.LockedFor(Key));

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(t.LockedFor(Key));
    }

    [Fact]
    public void After_the_lockout_ended_a_new_streak_of_five_failures_is_needed()
    {
        var (t, clock) = Create();
        Fail(t, AccountThrottle.MaxFailures);
        clock.Advance(Base);

        Assert.Null(Fail(t, AccountThrottle.MaxFailures - 1));
        Assert.Null(t.LockedFor(Key));
        Assert.NotNull(t.RegisterFailure(Key));
    }

    [Fact]
    public void Failures_older_than_the_window_are_forgotten()
    {
        var (t, clock) = Create();
        Fail(t, AccountThrottle.MaxFailures - 1);

        clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));
        // The four old failures no longer count: four new ones do not lock, the fifth does.
        Assert.Null(Fail(t, AccountThrottle.MaxFailures - 1));
        Assert.NotNull(t.RegisterFailure(Key));
    }

    [Fact]
    public void Failures_exactly_at_the_end_of_the_window_still_count()
    {
        var (t, clock) = Create();
        Fail(t, AccountThrottle.MaxFailures - 1);

        clock.Advance(TimeSpan.FromMinutes(15));
        Assert.NotNull(t.RegisterFailure(Key));
    }

    [Fact]
    public void A_second_lockout_inside_24_hours_is_twice_as_long()
    {
        var (t, clock) = Create();
        Assert.Equal(Base, Fail(t, AccountThrottle.MaxFailures));
        clock.Advance(Base);

        Assert.Equal(TimeSpan.FromMinutes(30), Fail(t, AccountThrottle.MaxFailures));
    }

    [Fact]
    public void The_escalation_is_forgotten_after_24_hours_without_failures()
    {
        var (t, clock) = Create();
        Fail(t, AccountThrottle.MaxFailures);                       // 15 min
        clock.Advance(Base);
        Fail(t, AccountThrottle.MaxFailures);                       // 30 min
        clock.Advance(TimeSpan.FromMinutes(30));

        clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));

        Assert.Equal(Base, Fail(t, AccountThrottle.MaxFailures));
    }

    [Fact]
    public void The_escalation_is_kept_when_the_last_failure_is_not_more_than_24_hours_ago()
    {
        var (t, clock) = Create();
        Fail(t, AccountThrottle.MaxFailures);                       // 15 min
        clock.Advance(TimeSpan.FromHours(24));                      // exactly 24 h after the last failure

        Assert.Equal(TimeSpan.FromMinutes(30), Fail(t, AccountThrottle.MaxFailures));
    }

    [Fact]
    public void Keys_run_on_their_own_timelines()
    {
        var (t, clock) = Create();
        Fail(t, AccountThrottle.MaxFailures, "login:ALICE");
        clock.Advance(TimeSpan.FromMinutes(5));
        Fail(t, AccountThrottle.MaxFailures, "login:BOB");

        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Null(t.LockedFor("login:ALICE"));
        Assert.Equal(TimeSpan.FromMinutes(5), t.LockedFor("login:BOB"));
    }

    [Fact]
    public void Without_a_clock_the_system_time_is_used()
    {
        var t = new AccountThrottle(new CapturingLogger<AccountThrottle>());
        Fail(t, AccountThrottle.MaxFailures);

        Assert.InRange(t.LockedFor(Key)!.Value, Base - TimeSpan.FromSeconds(30), Base);
    }
}
