namespace Klarix.Api.Desktop;

// The non-secret part of the program's settings, available to services and controllers in desktop mode (registered only
// there). The access token, the encryption key and the signing key are deliberately not part of it.
public sealed record DesktopRuntime(
    string DataDirectory,
    string InstallationChannel,
    string BuildChannel,
    int Port,
    Uri? TestUpdateSource)
{
    public const string LogFolderName = "logs";

    // Where the program's file logger writes (the program owns the files, the backend only names the folder).
    public string LogDirectory => Path.Combine(DataDirectory, LogFolderName);
}
