using Klarix.Api.Data.Sqlite.Backups;

namespace Klarix.Api.Data.Sqlite;

// The app's own maintenance commands, run instead of the web app ("Klarix.Api import", "Klarix.Api restore <file>"; in the
// image the entrypoint passes the arguments on). They take the same single-instance lock as the app.
public static class DatabaseCommands
{
    public const string Import = "import";
    public const string Restore = "restore";

    /// <summary>
    /// Runs a command when the first argument names one and returns its exit code; null when the arguments are no command
    /// (the normal start of the web app, also with ASP.NET options such as --urls).
    /// </summary>
    public static async Task<int?> TryRunAsync(string[] args, IConfiguration configuration, IHostEnvironment environment)
    {
        if (args.Length == 0) return null;
        var verb = args[0].Trim();
        if (verb != Import && verb != Restore) return null;

        var location = DatabaseLocation.FromConfiguration(DatabaseLocation.ResolveDataRoot(configuration, environment), configuration);
        var rest = args[1..];
        return verb == Import
            ? await PostgresImportRegistration.RunImportCommandAsync(rest, location, configuration)
            : await BackupRegistration.RunRestoreCommandAsync(rest, location, configuration);
    }
}
