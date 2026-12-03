using System.Text.Json;
using Klarix.Api.Desktop;
using Microsoft.Win32;

namespace Klarix.Desktop.Hosting;

/// <summary>Where the autostart entry lives; the registry in real use, a file in a test run.</summary>
internal interface IAutostartStore
{
    string? ReadCommand();

    void WriteCommand(string command);

    void RemoveCommand();

    /// <summary>Windows' startup settings (or the task manager) turned the entry off.</summary>
    bool IsDisabledByWindows();
}

/// <summary>
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>, value <c>Klarix</c>. Windows keeps the user's on/off choice in
/// <c>...\Explorer\StartupApproved\Run</c>; the program only reads it and never writes there (the choice belongs to the user).
/// </summary>
internal sealed class RegistryAutostartStore : IAutostartStore
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public const string ValueName = Brand.ProductName;

    public string? ReadCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
    }

    public void WriteCommand(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }

    public void RemoveCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    public bool IsDisabledByWindows()
    {
        using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        return key?.GetValue(ValueName) is byte[] { Length: > 0 } bytes && IsDisabledMarker(bytes);
    }

    /// <summary>The first byte is even (02, 06) while the entry is allowed and odd (03, 07) once the user switched it off.</summary>
    internal static bool IsDisabledMarker(byte[] approvedValue) => approvedValue.Length > 0 && (approvedValue[0] & 1) == 1;
}

/// <summary>A test run writes <c>autostart.test.json</c> in the data folder instead of the registry, so no test touches the real Windows startup.</summary>
internal sealed class FileAutostartStore(string file) : IAutostartStore
{
    private sealed record State(string? Command, bool Blocked);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private State Read()
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<State>(File.ReadAllText(file), Json) ?? new State(null, false) : new State(null, false);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new State(null, false);
        }
    }

    private void Write(State state) => PrivateFile.WriteAtomic(file, JsonSerializer.Serialize(state, Json));

    public string? ReadCommand() => Read().Command;

    public void WriteCommand(string command) => Write(Read() with { Command = command });

    public void RemoveCommand() => Write(Read() with { Command = null });

    public bool IsDisabledByWindows() => Read().Blocked;
}

/// <summary>
/// The logic of "Start with Windows": the entry runs <c>"&lt;this Klarix.exe&gt;" --autostart</c>, default off, switched off again by the
/// uninstall hook. A copy that was not installed by the setup program has no stable place to start from, so it cannot switch the entry on.
/// </summary>
internal sealed class Autostart(IAutostartStore store, Func<string?> installedExecutable)
{
    public const string Argument = "--autostart";

    /// <summary>The entry's command for an executable: quoted path, then the argument.</summary>
    public static string CommandFor(string executable) => $"\"{executable}\" {Argument}";

    /// <summary>True when the copy that runs was installed by the setup program (the switch is usable).</summary>
    public bool CanBeEnabled => installedExecutable() is not null;

    public AutostartState GetState()
    {
        var present = !string.IsNullOrWhiteSpace(store.ReadCommand());
        var blocked = present && store.IsDisabledByWindows();
        return new AutostartState(present && !blocked, blocked);
    }

    public AutostartState Set(bool enabled)
    {
        if (enabled)
        {
            var executable = installedExecutable()
                ?? throw new InvalidOperationException("Diese Kopie wurde nicht mit dem Setup installiert; „Mit Windows starten“ ist nur in der installierten Fassung möglich.");
            store.WriteCommand(CommandFor(executable));
        }
        else
        {
            store.RemoveCommand();
        }
        return GetState();
    }

    /// <summary>
    /// At every start of an installed program: an entry that points somewhere else (the program folder moved) is corrected, so the switch
    /// keeps working; no entry stays no entry.
    /// </summary>
    public void RepairIfStale()
    {
        if (installedExecutable() is not { } executable) return;
        var current = store.ReadCommand();
        if (string.IsNullOrWhiteSpace(current) || string.Equals(current, CommandFor(executable), StringComparison.OrdinalIgnoreCase)) return;
        store.WriteCommand(CommandFor(executable));
        DesktopLog.Info($"Der Autostart-Eintrag zeigte auf einen anderen Ort und wurde auf {executable} berichtigt.");
    }

    /// <summary>The uninstall hook: the entry goes with the program (the data folder stays).</summary>
    public static void RemoveEntry()
    {
        try
        {
            new RegistryAutostartStore().RemoveCommand();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            // Nothing to do about it during an uninstall
        }
    }
}
