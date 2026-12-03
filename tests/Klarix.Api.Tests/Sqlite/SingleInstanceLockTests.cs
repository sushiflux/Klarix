using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Sqlite;

public class SingleInstanceLockTests
{
    [Fact]
    public void Only_one_holder_per_data_folder_until_it_lets_go()
    {
        using var dir = new TempDir();
        var location = new DatabaseLocation(dir.Path);
        using var first = new SingleInstanceLock(location);
        using var second = new SingleInstanceLock(location);

        Assert.True(first.TryAcquire());
        Assert.True(first.TryAcquire());   // idempotent for the holder
        Assert.False(second.TryAcquire());

        first.Dispose();
        Assert.True(second.TryAcquire());
        Assert.True(File.Exists(location.LockPath));   // the file stays; only the open handle counts
    }

    [Fact]
    public void Another_data_folder_has_its_own_lock()
    {
        using var a = new TempDir();
        using var b = new TempDir();
        using var lockA = new SingleInstanceLock(new DatabaseLocation(a.Path));
        using var lockB = new SingleInstanceLock(new DatabaseLocation(b.Path));

        Assert.True(lockA.TryAcquire());
        Assert.True(lockB.TryAcquire());
    }

    [Fact]
    public void A_missing_data_folder_is_created()
    {
        using var dir = new TempDir();
        var nested = Path.Combine(dir.Path, "new", "data");
        using var instance = new SingleInstanceLock(new DatabaseLocation(nested));

        Assert.True(instance.TryAcquire());
        Assert.True(File.Exists(Path.Combine(nested, DatabaseLocation.LockFileName)));
    }
}
