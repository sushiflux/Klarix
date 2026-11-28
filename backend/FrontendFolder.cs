namespace Klarix.Api;

// Where the built frontend lives when Frontend:Path is not configured: a sibling of the backend folder.
public static class FrontendFolder
{
    public const string Name = "klarix-frontend";

    // Folder name of installations that were set up before the product rename (Windows installer: the program folder
    // holds <name>-backend and <name>-frontend side by side). Used only when the new folder does not exist, so an
    // update that keeps the old folder names keeps serving its frontend. The installer normally writes
    // Frontend:Path itself; this is the safety net. Never moved or renamed automatically.
    public const string LegacyName = "fluxo-frontend";

    public static string Resolve(string baseDirectory)
    {
        var current = Path.GetFullPath(Path.Combine(baseDirectory, "..", Name));
        if (Directory.Exists(current)) return current;
        var legacy = Path.GetFullPath(Path.Combine(baseDirectory, "..", LegacyName));
        return Directory.Exists(legacy) ? legacy : current;
    }
}
