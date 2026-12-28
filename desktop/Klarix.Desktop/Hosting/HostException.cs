namespace Klarix.Desktop.Hosting;

/// <summary>The host errors of contract 3.9 (manual error table). The texts live in <see cref="Texts"/>.</summary>
internal enum HostErrorCode
{
    WebViewMissing,
    ServerStartFailed,
    UiNotLoaded,
    DataFolderNotWritable,
    SecretsUnreadable,
    DataFolderNotOwn,
    ServerStopped,
    WebViewProcessFailed,
    UpdateNotStarted,
    UnexpectedUiError,
}

internal static class HostErrors
{
    /// <summary>The stable code shown in the dialog and the manual.</summary>
    public static string Code(HostErrorCode code) => code switch
    {
        HostErrorCode.WebViewMissing => "KLX-DESK-WV-01",
        HostErrorCode.ServerStartFailed => "KLX-DESK-START-01",
        HostErrorCode.UiNotLoaded => "KLX-DESK-START-02",
        HostErrorCode.DataFolderNotWritable => "KLX-DESK-DATA-01",
        HostErrorCode.SecretsUnreadable => "KLX-DESK-DATA-02",
        HostErrorCode.DataFolderNotOwn => "KLX-DESK-DATA-03",
        HostErrorCode.ServerStopped => "KLX-DESK-RUN-01",
        HostErrorCode.WebViewProcessFailed => "KLX-DESK-RUN-02",
        HostErrorCode.UpdateNotStarted => "KLX-DESK-UPD-01",
        HostErrorCode.UnexpectedUiError => "KLX-DESK-UI-01",
        _ => throw new ArgumentOutOfRangeException(nameof(code)),
    };
}

/// <summary>A start or run problem the host knows by name: it ends in the program's own error dialog with that code.</summary>
internal sealed class HostException(HostErrorCode code, string detail, Exception? inner = null) : Exception(detail, inner)
{
    public HostErrorCode ErrorCode { get; } = code;
}
