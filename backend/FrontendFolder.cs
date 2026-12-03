namespace Klarix.Api;

// Where the built frontend lives when Frontend:Path is not configured: a sibling of the backend folder.
public static class FrontendFolder
{
    public const string Name = "klarix-frontend";

    public static string Resolve(string baseDirectory) => Path.GetFullPath(Path.Combine(baseDirectory, "..", Name));
}
