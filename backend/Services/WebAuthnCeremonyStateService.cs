using System.Collections.Concurrent;
using System.Security.Cryptography;
using Fido2NetLib;

namespace Klarix.Api.Services;

// Holds the options between Begin (challenge generated) and Complete (challenge verified) of a
// WebAuthn ceremony — like TwoFactorLoginStateService, but generic over both option types.
// UserId is bound where it is known up front (registration, 2FA login) so a ceremony cannot be
// completed in a different context; it is null for the passwordless flow, where the user is only
// known after the CredentialId lookup in Complete.
public class WebAuthnCeremonyStateService
{
    private record State(object Options, int? UserId, DateTime ExpiresAt);

    private readonly ConcurrentDictionary<string, State> _pending = new(StringComparer.Ordinal);
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    // Anonymous callers can start passwordless ceremonies, so the store needs a hard cap.
    private const int MaxEntries = 10_000;

    private string Store(object options, int? userId)
    {
        Prune();
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _pending[key] = new State(options, userId, DateTime.UtcNow.Add(Ttl));
        return key;
    }

    public string StoreRegistration(CredentialCreateOptions options, int userId) => Store(options, userId);
    public string StoreAssertion(AssertionOptions options, int? userId) => Store(options, userId);

    public (CredentialCreateOptions Options, int UserId)? ConsumeRegistration(string key)
    {
        if (!_pending.TryRemove(key, out var state)) return null;
        if (state.ExpiresAt < DateTime.UtcNow || state.Options is not CredentialCreateOptions opts || state.UserId is null) return null;
        return (opts, state.UserId.Value);
    }

    public (AssertionOptions Options, int? UserId)? ConsumeAssertion(string key)
    {
        if (!_pending.TryRemove(key, out var state)) return null;
        if (state.ExpiresAt < DateTime.UtcNow || state.Options is not AssertionOptions opts) return null;
        return (opts, state.UserId);
    }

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
