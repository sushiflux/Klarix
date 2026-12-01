using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Tests.Fakes;

// Time stands still until someone waits: Delay moves the clock forward instead of sleeping.
public sealed class FakeClock(DateTime start) : IClock
{
    public DateTime UtcNow { get; set; } = DateTime.SpecifyKind(start, DateTimeKind.Utc);
    public int Delays { get; private set; }
    public Action? OnDelay { get; set; }

    public Task Delay(TimeSpan delay, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        UtcNow += delay;
        Delays++;
        OnDelay?.Invoke();
        if (Delays > 100_000) throw new InvalidOperationException("Endless wait in a test.");
        return Task.CompletedTask;
    }
}
