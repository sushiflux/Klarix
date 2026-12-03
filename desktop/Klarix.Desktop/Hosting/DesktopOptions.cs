namespace Klarix.Desktop.Hosting;

/// <summary>
/// The command line of the program. <c>--dev</c>: development run (fixed server port, the window shows the Vite dev server, dev tools on,
/// data in the repository's <c>.data</c> folder; honoured only from a source checkout). <c>--smoke</c>: self test without a window (CI).
/// <c>--autostart</c>: started by "Start with Windows" - the window opens minimised and is not activated. Unknown arguments are ignored
/// (the installer's hooks pass their own and are handled by Velopack before this code runs).
/// </summary>
/// <param name="DevRefused"><c>--dev</c> was given but the program does not run from a source checkout, so it was ignored (the caller logs one line).</param>
internal sealed record DesktopOptions(bool Dev, bool Smoke, bool Autostart, bool DevRefused = false)
{
    /// <summary>Ports of the desktop development setup: the in-process server and the Vite dev server that proxies /api to it (the defaults of frontend/vite.config.ts).</summary>
    public const int DevServerPort = 5321;

    public const int DevVitePort = 5320;

    public const string DevRefusedLog =
        "Der Schalter --dev wurde ignoriert: Er gilt nur, wenn das Programm aus dem Quelltext-Ordner läuft (Entwicklung), nicht in der installierten Fassung.";

    /// <summary>
    /// <paramref name="fromSourceTree"/>: the program runs from a source checkout (<see cref="DesktopPaths.FindRepositoryRoot"/>). Only then
    /// does <c>--dev</c> count: an installed program must never accept it, because it turns on the dev tools and loads the UI from a fixed
    /// local port where any other program could be listening, while the per-run cookie is sent to 127.0.0.1 on every port.
    /// </summary>
    public static DesktopOptions Parse(IReadOnlyList<string> args, bool fromSourceTree)
    {
        var dev = false;
        var smoke = false;
        var autostart = false;
        foreach (var arg in args)
        {
            if (string.Equals(arg, "--dev", StringComparison.OrdinalIgnoreCase)) dev = true;
            else if (string.Equals(arg, "--smoke", StringComparison.OrdinalIgnoreCase)) smoke = true;
            else if (string.Equals(arg, "--autostart", StringComparison.OrdinalIgnoreCase)) autostart = true;
        }
        return new DesktopOptions(dev && fromSourceTree, smoke, autostart, DevRefused: dev && !fromSourceTree);
    }
}
