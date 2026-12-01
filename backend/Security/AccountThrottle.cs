using System.Collections.Concurrent;

namespace Klarix.Api.Security;

// Per-account limit on failed secret checks (password, TOTP, step-up). The IP limiter in
// Program.cs stops one client hammering the API; this one stops a distributed attack on one
// account. Keys are free-form ("login:<normalized username>", "2fa:<userId>", ...), so a lockout
// also applies to usernames that do not exist and does not reveal which accounts are real.
//
// In memory on purpose: Klarix runs as a single instance, and a restart clearing the counters
// is acceptable for a throttle (it is not the only barrier: BCrypt cost and the IP limiter stay).
public sealed class AccountThrottle(ILogger<AccountThrottle> logger, TimeProvider? time = null)
{
    public const int MaxFailures = 5;
    private static readonly TimeSpan Window       = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan BaseLockout  = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MaxLockout   = TimeSpan.FromHours(4);
    private static readonly TimeSpan ForgetAfter  = TimeSpan.FromHours(24);
    private const int MaxEntries = 20_000;

    private sealed class Entry
    {
        public int Failures;
        public DateTime WindowStart;
        public DateTime? LockedUntil;
        public int LockCount;
        public DateTime LastFailure;
    }

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // Remaining lockout, or null when attempts are allowed.
    public TimeSpan? LockedFor(string key)
    {
        if (!_entries.TryGetValue(key, out var e)) return null;
        lock (e)
        {
            var now = Now;
            return e.LockedUntil is { } until && until > now ? until - now : null;
        }
    }

    // Records a failure; returns the lockout if this failure triggered one.
    public TimeSpan? RegisterFailure(string key)
    {
        Prune();
        var e = _entries.GetOrAdd(key, _ => new Entry { WindowStart = Now });
        lock (e)
        {
            var now = Now;
            if (now - e.LastFailure > ForgetAfter) e.LockCount = 0;
            if (now - e.WindowStart > Window) { e.WindowStart = now; e.Failures = 0; }
            e.LastFailure = now;
            e.Failures++;
            if (e.Failures < MaxFailures) return null;

            e.LockCount++;
            var lockout = TimeSpan.FromTicks(Math.Min(
                BaseLockout.Ticks * (1L << Math.Min(e.LockCount - 1, 10)), MaxLockout.Ticks));
            e.LockedUntil = now + lockout;
            e.Failures = 0;
            e.WindowStart = now;
            logger.LogWarning("Konto-Sperre für {Key}: {Failures} Fehlversuche, gesperrt für {Minutes} Minuten.",
                key, MaxFailures, (int)lockout.TotalMinutes);
            return lockout;
        }
    }

    public void Reset(string key)
    {
        if (!_entries.TryGetValue(key, out var e)) return;
        lock (e)
        {
            e.Failures = 0;
            e.LockedUntil = null;
        }
    }

    private void Prune()
    {
        if (_entries.Count < MaxEntries) return;
        var now = Now;
        foreach (var (k, e) in _entries)
            if (now - e.LastFailure > Window && (e.LockedUntil is null || e.LockedUntil < now))
                _entries.TryRemove(k, out _);
    }

    // Whole minutes (at least 1) a lock-out still lasts; the text for the user is built from it (Messages.Units).
    public static int MinutesCount(TimeSpan t) => Math.Max(1, (int)Math.Ceiling(t.TotalMinutes));

    public static string Minutes(TimeSpan t) => MinutesCount(t).ToString();
}
