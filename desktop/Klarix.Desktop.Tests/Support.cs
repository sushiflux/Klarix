using System.Text.Json;

namespace Klarix.Desktop.Tests;

/// <summary>Helpers shared by the tests: temporary folders, files of the repository copied next to the test assembly.</summary>
internal static class Support
{
    public static string RepositoryFile(string name) => Path.Combine(AppContext.BaseDirectory, "Repository", name);

    public static string FixtureFile(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public static JsonElement ReadJson(string file) => JsonDocument.Parse(File.ReadAllText(file)).RootElement.Clone();
}

/// <summary>A temporary folder that is removed afterwards.</summary>
internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "klarix-desktop-tests", Guid.NewGuid().ToString("N"));

    public TempFolder() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a handle that lingers: the temp folder is cleaned by Windows later */ }
    }
}

/// <summary>Tests that change process-wide state (environment variables, the text language) run one after another.</summary>
[CollectionDefinition("Process state", DisableParallelization = true)]
public sealed class ProcessStateCollection;
