namespace Klarix.Desktop.Hosting;

/// <summary>What the window shows while the server comes up (loading-view status line, contract 3.8).</summary>
internal enum StartStage
{
    StartingServer,
    PreparingDatabase,
}

/// <summary>The running server as the window sees it: where to navigate, which secret to hand to the page, how to stop it.</summary>
internal interface IProgramServer : IAsyncDisposable
{
    /// <summary>The server's own address, <c>http://127.0.0.1:&lt;port&gt;/</c>.</summary>
    Uri BaseUri { get; }

    /// <summary>The address the window shows: <see cref="BaseUri"/>, in a development run the Vite dev server.</summary>
    Uri WindowOrigin { get; }

    /// <summary>The per-run secret the server expects in cookie <c>klarix_desktop</c> (64 hex characters).</summary>
    string Token { get; }

    /// <summary>Raised on a background thread when the server stops without <see cref="StopAsync"/> having been called.</summary>
    event Action? StoppedUnexpectedly;

    /// <summary>
    /// The page reported <c>shell.ready</c>: the backend starts the first update check of the schedule. Returns at once; once per run.
    /// </summary>
    void NotifyWindowShown();

    /// <summary>Stops gracefully (hosted services and the database's shutdown work run), at most 60 seconds.</summary>
    Task StopAsync();
}

/// <summary>Starts the server; replaceable so the window can be tested without the real backend.</summary>
internal interface IServerLauncher
{
    /// <summary>Throws <see cref="HostException"/> with the code the dialog shows when the server cannot start.</summary>
    Task<IProgramServer> StartAsync(IProgress<StartStage> progress, CancellationToken ct);
}
