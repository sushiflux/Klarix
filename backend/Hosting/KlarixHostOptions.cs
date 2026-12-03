using Klarix.Api.Desktop;

namespace Klarix.Api.Hosting;

public enum KlarixEdition
{
    // Docker, Unraid and development: configuration from appsettings, environment and command line.
    Server,
    // The Windows program: the same app, hosted in-process behind the window guard. Switched on only in code by the host,
    // never by configuration, an environment variable or a command-line switch.
    Desktop,
}

public sealed class KlarixHostOptions
{
    public KlarixEdition Edition { get; init; } = KlarixEdition.Server;

    // Required when Edition is Desktop, otherwise null.
    public DesktopHostSettings? Desktop { get; init; }
}

// What the Windows program tells the in-process server. In desktop mode these values (plus the shipped appsettings.json)
// are the whole app configuration: no environment variable and no command-line argument reaches it.
public sealed class DesktopHostSettings
{
    public required string DataDirectory { get; init; }          // %LOCALAPPDATA%\SushiFlux\Klarix (or the test override)
    public required string FrontendPath { get; init; }           // <program folder>\wwwroot
    public required int Port { get; init; }                      // bound on 127.0.0.1 only
    public required string AccessToken { get; init; }            // per-run secret, 64 lower-case hex characters (32 random bytes)
    public required string BuildChannel { get; init; }           // dev | nightly | release (version display)
    public required string InstallationChannel { get; init; }    // nightly | release (what the update check offers)
    public required string EncryptionKey { get; init; }          // per installation, from the program's protected store
    public string? PreviousEncryptionKey { get; init; }
    public required string JwtSecret { get; init; }              // per installation, from the program's protected store
    public int? DevFrontendPort { get; init; }                   // development only: the Vite host is accepted too
    public Uri? TestUpdateSource { get; init; }                  // loopback http or an absolute local folder only
    public required IDesktopHost Host { get; init; }             // implemented by the Windows program
    public Action<ILoggingBuilder>? ConfigureLogging { get; init; } // the program's file logger; no console in a window app
}
