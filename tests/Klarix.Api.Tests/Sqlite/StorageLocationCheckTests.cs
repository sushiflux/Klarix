using Klarix.Api.Data.Sqlite;

namespace Klarix.Api.Tests.Sqlite;

// The warning about a data folder on a network or FUSE file system, fed with an invented /proc/self/mountinfo.
public class StorageLocationCheckTests
{
    private const string MountInfo = """
        22 1 0:21 / / rw,relatime - overlay overlay rw,lowerdir=/x
        30 22 0:45 /appdata/klarix /data rw,noatime - fuse.shfs shfs rw,user_id=0
        31 22 8:3 /appdata/klarix /cache-data rw,noatime shared:1 - xfs /dev/nvme0n1p1 rw
        32 22 0:50 /export /mnt/remote rw - nfs4 192.0.2.20:/export rw
        33 22 0:51 / /mnt/share rw - cifs //192.0.2.21/share rw
        34 22 0:52 / /mnt/with\040space rw - smb3 //192.0.2.22/s rw
        35 22 0:53 / /mnt/vm rw - 9p host0 rw
        36 22 8:4 / /database rw - ext4 /dev/sda1 rw
        """;

    [Theory]
    [InlineData("/data", "fuse.shfs")]
    [InlineData("/data/", "fuse.shfs")]
    [InlineData("/data/sub/folder", "fuse.shfs")]
    [InlineData("/mnt/remote/klarix", "nfs4")]
    [InlineData("/mnt/share", "cifs")]
    [InlineData("/mnt/with space/klarix", "smb3")]
    [InlineData("/mnt/vm/klarix", "9p")]
    public void A_network_or_FUSE_location_is_named(string path, string expected)
    {
        Assert.Equal(expected, StorageLocationCheck.RiskyFileSystemOf(path, MountInfo));
    }

    [Theory]
    [InlineData("/cache-data")]
    [InlineData("/database")]        // not below /data, although the name starts the same
    [InlineData("/app/data")]        // on the overlay root
    public void A_local_location_gives_no_warning(string path)
    {
        Assert.Null(StorageLocationCheck.RiskyFileSystemOf(path, MountInfo));
    }

    [Fact]
    public void The_last_mount_on_the_same_point_wins()
    {
        var mounts = MountInfo + "\n40 22 8:9 / /data rw - ext4 /dev/sdb1 rw\n";
        Assert.Null(StorageLocationCheck.RiskyFileSystemOf("/data", mounts));
    }

    [Fact]
    public void Run_remembers_the_result_for_the_admin_page()
    {
        var check = new StorageLocationCheck();
        Assert.Equal("fuse.shfs", check.Run("/data", MountInfo));
        Assert.Equal("fuse.shfs", check.FileSystemType);
        Assert.Null(check.Run("/cache-data", MountInfo));
        Assert.Null(check.FileSystemType);
    }
}
