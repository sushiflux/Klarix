using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Klarix.Api.Services;

// Holds the state between "password was correct" and "second factor was correct" — deliberately
// not a JWT: the token grants nothing beyond "this login attempt passed step one". Server-side,
// in memory (singleton), enough for a self-hosted single-instance app.
//
// A typo in the TOTP code must not force re-entering the password, so the token survives a failed
// attempt — but only MaxFailures times; then it is discarded and the login starts over.
public class TwoFactorLoginStateService
{
    public const int MaxFailures = 5;
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private const int MaxEntries = 10_000;

    private sealed class State(int userId, DateTime expiresAt)
    {
        public int UserId { get; } = userId;
        public DateTime ExpiresAt { get; } = expiresAt;
        public int Failures;
    }

    private readonly ConcurrentDictionary<string, State> _pending = new(StringComparer.Ordinal);

    public string Create(int userId)
    {
        Prune();
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _pending[key] = new State(userId, DateTime.UtcNow.Add(Ttl));
        return key;
    }

    public int? Peek(string? key)
    {
        if (string.IsNullOrEmpty(key) || !_pending.TryGetValue(key, out var state)) return null;
        if (state.ExpiresAt < DateTime.UtcNow) { _pending.TryRemove(key, out _); return null; }
        return state.UserId;
    }

    // Returns the attempts left; 0 means the token is gone and the user must log in again.
    public int RegisterFailure(string key)
    {
        if (!_pending.TryGetValue(key, out var state)) return 0;
        var failures = Interlocked.Increment(ref state.Failures);
        if (failures < MaxFailures) return MaxFailures - failures;
        _pending.TryRemove(key, out _);
        return 0;
    }

    public void Consume(string key) => _pending.TryRemove(key, out _);

    // Abandoned logins would otherwise stay in memory forever.
    private void Prune()
    {
        var now = DateTime.UtcNow;
        foreach (var (k, s) in _pending)
            if (s.ExpiresAt < now) _pending.TryRemove(k, out _);
        if (_pending.Count >= MaxEntries)
            foreach (var (k, _) in _pending.OrderBy(p => p.Value.ExpiresAt).Take(_pending.Count - MaxEntries + 1))
                _pending.TryRemove(k, out _);
    }
}
