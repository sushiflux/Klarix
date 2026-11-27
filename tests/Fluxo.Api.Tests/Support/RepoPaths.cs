namespace Fluxo.Api.Tests.Support;

public static class RepoPaths
{
    // Repository root = the first parent folder that contains Fluxo.slnx.
    public static string Root { get; } = Find();

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Fluxo.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Fluxo.slnx not found above " + AppContext.BaseDirectory);
    }
}
