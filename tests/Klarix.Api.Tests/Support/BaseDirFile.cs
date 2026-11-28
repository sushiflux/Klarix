namespace Klarix.Api.Tests.Support;

// VersionService and ChangelogStore read version.txt and CHANGELOG*.md next to the binaries
// (AppContext.BaseDirectory). Tests that need other content swap the file for the duration of the
// test and restore it (bytes and timestamp) afterwards. Every test class that touches these files
// belongs to the xunit collection BaseDirectoryCollection, so they never run in parallel.
public sealed class BaseDirFile : IDisposable
{
    private readonly string _path;
    private readonly byte[]? _original;
    private readonly DateTime _originalWriteTime;

    // content == null deletes the file for the duration of the test.
    public BaseDirFile(string name, string? content)
    {
        _path = Path.Combine(AppContext.BaseDirectory, name);
        if (File.Exists(_path))
        {
            _original = File.ReadAllBytes(_path);
            _originalWriteTime = File.GetLastWriteTimeUtc(_path);
        }
        if (content is null) File.Delete(_path);
        else File.WriteAllText(_path, content);
    }

    public void Dispose()
    {
        if (_original is null)
        {
            if (File.Exists(_path)) File.Delete(_path);
            return;
        }
        File.WriteAllBytes(_path, _original);
        File.SetLastWriteTimeUtc(_path, _originalWriteTime);   // keeps the build's "preserve newest" copy rule intact
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class BaseDirectoryCollection
{
    public const string Name = "BaseDirectoryFiles";
}
