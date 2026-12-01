using System.Collections.Concurrent;
using System.Security.Cryptography;
using Klarix.Api.Localization;

namespace Klarix.Api.Services;

public class SyncState
{
    public int      UserId       { get; init; }
    public int      ConnectionId { get; init; }
    public DateTime CreatedAt    { get; } = DateTime.UtcNow;

    public string  Status    { get; set; } = "Running";
    public string? TanMedium { get; set; }
    public int     Imported  { get; set; }
    // The failure in every language; the status endpoint writes it in the language of the request.
    public Msg?    Error     { get; set; }
    // Stable bank.* error code belonging to Error (see ErrorCodes), null while there is no error.
    public string? ErrorCode { get; set; }

    // Eine BankConnection bedient praktisch immer genau 1 Konto (siehe BankConnection-Kommentar),
    // AccountIndex/AccountTotal bleiben trotzdem bestehen, falls das Datenmodell doch mal mehrere
    // Konten pro Verbindung führt — zeigen dann "Konto 3 von 6" statt nur "Bestätigung
    // erforderlich" an. Im Regelfall stehen beide auf 1.
    public int? AccountIndex { get; set; }
    public int? AccountTotal { get; set; }

    public TaskCompletionSource<string> TanTcs { get; private set; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Mehrseitige Kontoauszüge (z.B. bei der 90-Tage-Ersteinrichtung) können mehrfach SCA
    // verlangen — vor jeder neuen TAN-Anfrage muss ein frisches TaskCompletionSource her, sonst
    // würde eine zweite Anfrage sofort mit der bereits verbrauchten ersten TAN-Antwort auflösen,
    // statt auf die neue Bestätigung des Nutzers zu warten (siehe BankSyncService's TANDialog).
    public void ResetTan() =>
        TanTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
}

public class SyncStateService
{
    // Finished or abandoned sessions are dropped after this long (the frontend stops polling
    // after 2 minutes anyway).
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);

    private readonly ConcurrentDictionary<string, SyncState> _sessions = new(StringComparer.Ordinal);

    // The key is 128 random bits, and the session is bound to the user and connection that
    // started it: knowing a key is not enough to read someone else's sync status, submit a TAN
    // for their bank or cancel their sync (Get checks both).
    public (string Key, SyncState State) Create(int userId, int connectionId)
    {
        Prune();
        var key   = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var state = new SyncState { UserId = userId, ConnectionId = connectionId };
        _sessions[key] = state;
        return (key, state);
    }

    public SyncState? Get(string key, int userId, int connectionId) =>
        _sessions.TryGetValue(key, out var s) && s.UserId == userId && s.ConnectionId == connectionId ? s : null;

    public void Remove(string key) =>
        _sessions.TryRemove(key, out _);

    // Syncs that are still in progress (running, or waiting for the TAN): an update of the app would cut them off.
    public int CountActive() =>
        _sessions.Values.Count(s => s.Status is "Running" or "TanRequired");

    private void Prune()
    {
        var cutoff = DateTime.UtcNow - MaxAge;
        foreach (var (k, s) in _sessions)
            if (s.CreatedAt < cutoff) _sessions.TryRemove(k, out _);
    }
}
