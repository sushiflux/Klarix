using System;
using System.Threading;
using System.Threading.Tasks;

namespace Klarix.Updater.Infrastructure;

// Time and waiting behind one interface, so the whole state machine (timeouts, stability window,
// request expiry) runs in unit tests without real waiting.
public interface IClock
{
    DateTime UtcNow { get; }
    Task Delay(TimeSpan delay, CancellationToken cancellationToken = default);
}

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
    public Task Delay(TimeSpan delay, CancellationToken cancellationToken = default) => Task.Delay(delay, cancellationToken);
}
