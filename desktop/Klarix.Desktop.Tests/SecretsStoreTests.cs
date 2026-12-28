using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Tests;

public sealed class SecretsStoreTests
{
    /// <summary>A protector that only reverses the bytes: enough to prove the file is not the plain text.</summary>
    private sealed class ReversingProtector : ISecretProtector
    {
        public byte[] Protect(byte[] plain) => [.. plain.Reverse()];

        public byte[] Unprotect(byte[] protectedData) => protectedData.Length > 0 && protectedData[0] != (byte)'}'
            ? throw new CryptographicException("damaged")
            : [.. protectedData.Reverse()];
    }

    [Fact]
    public void The_first_start_creates_two_long_random_secrets_and_the_next_start_reads_the_same()
    {
        using var temp = new TempFolder();
        var file = temp.File(@"keys\" + SecretsStore.FileName);
        var first = SecretsStore.LoadOrCreate(file, new ReversingProtector());
        Assert.True(File.Exists(file));
        Assert.NotEqual(first.EncryptionKey, first.JwtSecret);
        foreach (var secret in new[] { first.EncryptionKey, first.JwtSecret })
        {
            Assert.Equal(64, secret.Length);
            Assert.Equal(48, Convert.FromBase64String(secret).Length);
        }
        Assert.Null(first.PreviousEncryptionKey);
        Assert.Equal(first, SecretsStore.LoadOrCreate(file, new ReversingProtector()));
    }

    [Fact]
    public void Two_first_starts_at_once_end_up_with_the_same_secrets_as_the_file()
    {
        using var temp = new TempFolder();
        for (var round = 0; round < 60; round++)
        {
            var file = temp.File($@"{round}\keys\{SecretsStore.FileName}");
            var results = new ProgramSecrets?[2];
            var errors = new System.Collections.Concurrent.ConcurrentBag<Exception>();
            using var together = new Barrier(2);
            var starts = Enumerable.Range(0, 2).Select(n => new Thread(() =>
            {
                together.SignalAndWait();
                // The second one a little later, in steps up to 3 ms: it then meets every stage of the first one's writing
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (clock.Elapsed.TotalMicroseconds < n * round * 50) { }
                // An exception that leaves a thread of its own would hang the test run instead of failing the test
                try { results[n] = SecretsStore.LoadOrCreate(file, new DpapiProtector()); }
                catch (Exception ex) { errors.Add(ex); }
            })).ToList();
            starts.ForEach(start => start.Start());
            starts.ForEach(start => start.Join());
            Assert.Empty(errors);
            var stored = SecretsStore.Load(file, new DpapiProtector());
            Assert.All(results, secrets => Assert.Equal(stored, secrets));
            Assert.Equal(file, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(file)!)));
        }
    }

    [Fact]
    public void The_file_is_readable_while_the_process_that_created_it_still_holds_it_for_the_rename()
    {
        using var temp = new TempFolder();
        var file = temp.File("s.dat");
        var secrets = SecretsStore.LoadOrCreate(file, new DpapiProtector());
        using var rename = new FileInfo(file).Create(FileMode.Open, System.Security.AccessControl.FileSystemRights.Delete, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.None, null);
        Assert.Equal(secrets, SecretsStore.LoadOrCreate(file, new DpapiProtector()));
    }

    [Fact]
    public void Two_installations_get_different_secrets()
    {
        using var temp = new TempFolder();
        var one = SecretsStore.LoadOrCreate(temp.File("one.dat"), new ReversingProtector());
        var two = SecretsStore.LoadOrCreate(temp.File("two.dat"), new ReversingProtector());
        Assert.NotEqual(one.EncryptionKey, two.EncryptionKey);
        Assert.NotEqual(one.JwtSecret, two.JwtSecret);
    }

    [Fact]
    public void The_file_does_not_contain_the_secrets_in_plain_text()
    {
        using var temp = new TempFolder();
        var file = temp.File("s.dat");
        var secrets = SecretsStore.LoadOrCreate(file, new DpapiProtector());
        var raw = File.ReadAllBytes(file);
        Assert.DoesNotContain(secrets.EncryptionKey, System.Text.Encoding.UTF8.GetString(raw));
        Assert.DoesNotContain(secrets.JwtSecret, System.Text.Encoding.UTF8.GetString(raw));
    }

    [Fact]
    public void The_real_dpapi_round_trip_keeps_every_field()
    {
        using var temp = new TempFolder();
        var file = temp.File("s.dat");
        var secrets = new ProgramSecrets(Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)), Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)), Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)));
        SecretsStore.Save(file, secrets, new DpapiProtector());
        Assert.Equal(secrets, SecretsStore.Load(file, new DpapiProtector()));
        Assert.False(File.Exists(file + ".tmp"));
    }

    [Fact]
    public void A_blob_made_with_other_entropy_is_not_readable_by_the_program()
    {
        using var temp = new TempFolder();
        var file = temp.File("s.dat");
        File.WriteAllBytes(file, ProtectedData.Protect("{\"v\":1}"u8.ToArray(), "something else"u8.ToArray(), DataProtectionScope.CurrentUser));
        Assert.Equal(HostErrorCode.SecretsUnreadable, Assert.Throws<HostException>(() => SecretsStore.Load(file, new DpapiProtector())).ErrorCode);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("")]
    [InlineData("""{"v":2,"encryptionKey":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","jwtSecret":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}""")]
    [InlineData("""{"v":1,"encryptionKey":"short","jwtSecret":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}""")]
    [InlineData("""{"v":1,"encryptionKey":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""")]
    [InlineData("""{"v":1,"encryptionKey":" aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","jwtSecret":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}""")]
    public void A_damaged_file_stops_the_program_and_is_never_overwritten(string plain)
    {
        using var temp = new TempFolder();
        var file = temp.File("s.dat");
        var content = new DpapiProtector().Protect(System.Text.Encoding.UTF8.GetBytes(plain));
        File.WriteAllBytes(file, content);

        var ex = Assert.Throws<HostException>(() => SecretsStore.LoadOrCreate(file, new DpapiProtector()));
        Assert.Equal(HostErrorCode.SecretsUnreadable, ex.ErrorCode);
        Assert.Equal(content, File.ReadAllBytes(file));
    }

    [Fact]
    public void A_file_that_is_not_a_dpapi_blob_is_left_alone_too()
    {
        using var temp = new TempFolder();
        var file = temp.File("s.dat");
        File.WriteAllBytes(file, [1, 2, 3, 4, 5]);
        Assert.Equal(HostErrorCode.SecretsUnreadable, Assert.Throws<HostException>(() => SecretsStore.LoadOrCreate(file, new DpapiProtector())).ErrorCode);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, File.ReadAllBytes(file));
    }

    [Fact]
    public void A_secrets_file_that_cannot_be_created_is_the_same_error_code()
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.File("blocked"), "x");
        Assert.Equal(HostErrorCode.SecretsUnreadable, Assert.Throws<HostException>(() => SecretsStore.LoadOrCreate(Path.Combine(temp.File("blocked"), "s.dat"), new DpapiProtector())).ErrorCode);
    }

    [Fact]
    public void Only_the_own_windows_account_has_rights_on_the_file()
    {
        using var temp = new TempFolder();
        var file = temp.File("s.dat");
        SecretsStore.LoadOrCreate(file, new DpapiProtector());
        var security = new FileInfo(file).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected, "inherited rights of the data folder must not apply");
        var me = WindowsIdentity.GetCurrent().User!;
        var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        Assert.NotEmpty(rules);
        Assert.All(rules, rule => Assert.Equal(me, rule.IdentityReference));
    }
}
