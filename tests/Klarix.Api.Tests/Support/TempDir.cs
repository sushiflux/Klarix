namespace Klarix.Api.Tests.Support;

// Throwaway folder per test, removed on dispose. Never touches a real data folder.
public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "klarix-tests-" + Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { /* best effort, temp folder */ }
        catch (UnauthorizedAccessException) { /* best effort, temp folder */ }
    }
}
