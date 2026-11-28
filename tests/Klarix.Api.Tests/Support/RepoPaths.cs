namespace Klarix.Api.Tests.Support;

public static class RepoPaths
{
    // Repository root = the first parent folder that contains Klarix.slnx.
    public static string Root { get; } = Find();

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Klarix.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Klarix.slnx not found above " + AppContext.BaseDirectory);
    }
}
