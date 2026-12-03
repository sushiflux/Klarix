using System.Text.RegularExpressions;
using Klarix.Api.Localization;
using Klarix.Api.Security;

namespace Klarix.Api.Data.Sqlite.Backups;

/// <summary>The last automatic backup that failed (admin page: backups.lastError).</summary>
public sealed record BackupFailure(string Code, Msg Message, DateTime At);

public static partial class BackupErrors
{
    /// <summary>The HTTP status of a backup.* error code (409 for what the user can fix or retry, 500 otherwise).</summary>
    public static int Status(string code) => code switch
    {
        ErrorCodes.BackupBusy or ErrorCodes.BackupDiskSpace => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status500InternalServerError,
    };

    [GeneratedRegex(@"Fehler-ID (?<id>[0-9A-F]{10})", RegexOptions.CultureInvariant)]
    private static partial Regex ErrorIdInCause();

    /// <summary>
    /// The error id that the failure already carries in its message and in the user text ("Fehler-ID ..."), so the API answer
    /// shows the same id as the log line; null when there is none.
    /// </summary>
    public static string? ErrorIdOf(BackupException exception) =>
        ErrorIdInCause().Match(exception.Message) is { Success: true } m ? m.Groups["id"].Value : null;

    /// <summary>Turns anything that went wrong around a backup into a <see cref="BackupException"/> (backup.failed, own error id).</summary>
    public static BackupException Wrap(Exception exception)
    {
        if (exception is BackupException already) return already;
        var errorId = ApiError.NewErrorId();
        return new BackupException(ErrorCodes.BackupFailed, Messages.Backups.Failed.With(errorId),
            $"{exception.Message} (Fehler-ID {errorId})", exception);
    }
}
