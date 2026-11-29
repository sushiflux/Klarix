using System.Text.RegularExpressions;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Security;

// First-admin setup code: written to a file in the data folder while no user exists, checked in
// constant time, single use, never written to the log.
public sealed partial class SetupCodeServiceTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly CapturingLogger<SetupCodeService> _log = new();

    public void Dispose() => _dir.Dispose();

    private SetupCodeService Create() => new(new DataPaths(_dir.Path), _log);

    [GeneratedRegex("^[A-Z2-7]{4}(-[A-Z2-7]{4}){7}$")]
    private static partial Regex CodeFormat();

    private static string CodeOf(SetupCodeService svc) => File.ReadAllText(svc.FilePath).Trim();

    [Fact]
    public void While_setup_is_open_a_code_file_with_160_bits_in_grouped_base32_is_written()
    {
        var svc = Create();
        svc.EnsureForSetup(setupRequired: true);

        Assert.True(svc.IsAvailable);
        Assert.Equal(Path.Combine(_dir.Path, "setup-code.txt"), svc.FilePath);
        Assert.Matches(CodeFormat(), CodeOf(svc));   // 32 base32 characters in groups of four = 160 bits
    }

    [Fact]
    public void While_setup_is_open_a_new_file_logs_code_and_path_in_one_warning()
    {
        var svc = Create();
        svc.EnsureForSetup(setupRequired: true);
        var code = CodeOf(svc);

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(
            $"Ersteinrichtung offen: Setup-Code {code}, auch in {svc.FilePath}. Nur damit lässt sich das erste Administratorkonto anlegen; nach der Einrichtung ist er ungültig.",
            entry.Message);
    }

    [Fact]
    public void While_setup_is_open_an_existing_file_logs_code_and_path_on_every_start()
    {
        Create().EnsureForSetup(true);
        var svc = Create();
        var code = CodeOf(svc);
        _log.Entries.Clear();

        svc.EnsureForSetup(true);

        var entry = Assert.Single(_log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains($"Setup-Code {code}, auch in {svc.FilePath}.", entry.Message);
    }

    [Theory]
    [InlineData("AAAA-BBBB\nsecond line")]               // several lines
    [InlineData("AAAA-ÄÖÜ")]                // not ASCII
    [InlineData("AAAA\u001b[31mBBBB")]                    // control character
    public void An_operator_file_that_is_not_one_printable_ASCII_line_only_gets_the_path_line(string content)
    {
        var svc = Create();
        File.WriteAllText(svc.FilePath, content);

        svc.EnsureForSetup(true);

        var entry = Assert.Single(_log.Entries);
        Assert.Contains(svc.FilePath, entry.Message);
        Assert.DoesNotContain("AAAA", entry.Message);
        Assert.DoesNotContain("Setup-Code {", entry.Message);
        Assert.DoesNotContain("auch in", entry.Message);
    }

    [Fact]
    public void An_oversized_operator_file_only_gets_the_path_line()
    {
        var svc = Create();
        var big = new string('A', Klarix.Api.Security.FieldRules.CodeMaxLength + 1);
        File.WriteAllText(svc.FilePath, big);

        svc.EnsureForSetup(true);

        var entry = Assert.Single(_log.Entries);
        Assert.Contains(svc.FilePath, entry.Message);
        Assert.DoesNotContain(big, entry.Message);
    }

    [Fact]
    public void An_empty_operator_file_only_gets_the_path_line()
    {
        var svc = Create();
        File.WriteAllText(svc.FilePath, "\n");

        svc.EnsureForSetup(true);

        var entry = Assert.Single(_log.Entries);
        Assert.DoesNotContain("auch in", entry.Message);
        Assert.Contains(svc.FilePath, entry.Message);
    }

    [Fact]
    public void Once_setup_is_done_nothing_about_the_code_is_logged()
    {
        var svc = Create();
        svc.EnsureForSetup(true);
        var code = CodeOf(svc);
        _log.Entries.Clear();

        svc.EnsureForSetup(setupRequired: false);

        Assert.All(_log.Entries, e => Assert.DoesNotContain(code, e.Message));
        Assert.All(_log.Entries, e => Assert.DoesNotContain(code.Replace("-", ""), e.Message));
        Assert.DoesNotContain(_log.Entries, e => e.Message.Contains("Setup-Code"));
    }

    [Fact]
    public void Verify_checks_the_file_only_so_the_logged_code_plays_no_role()
    {
        var svc = Create();
        svc.EnsureForSetup(true);
        var logged = CodeOf(svc);
        Assert.Contains(logged, Assert.Single(_log.Entries).Message);
        File.WriteAllText(svc.FilePath, "ZZZZ-ZZZZ\n");   // the file changed; the log line still shows the old code

        Assert.False(svc.Verify(logged));
        Assert.True(svc.Verify("ZZZZ-ZZZZ"));
    }

    [Fact]
    public void Different_installations_get_different_codes()
    {
        var codes = new HashSet<string>();
        for (var i = 0; i < 20; i++)
        {
            using var dir = new TempDir();
            var svc = new SetupCodeService(new DataPaths(dir.Path), new CapturingLogger<SetupCodeService>());
            svc.EnsureForSetup(true);
            codes.Add(CodeOf(svc));
        }
        Assert.Equal(20, codes.Count);
    }

    [Fact]
    public void Verify_accepts_the_code_regardless_of_dashes_spaces_and_case()
    {
        var svc = Create();
        svc.EnsureForSetup(true);
        var code = CodeOf(svc);

        Assert.True(svc.Verify(code));
        Assert.True(svc.Verify(code.ToLowerInvariant()));
        Assert.True(svc.Verify(code.Replace("-", "")));
        Assert.True(svc.Verify("  " + code.Replace("-", " ") + "  "));
    }

    [Fact]
    public void Verify_rejects_wrong_empty_partial_and_extended_codes()
    {
        var svc = Create();
        svc.EnsureForSetup(true);
        var code = CodeOf(svc);
        var flipped = (code[0] == 'A' ? 'B' : 'A') + code[1..];

        Assert.False(svc.Verify(flipped));
        Assert.False(svc.Verify(null));
        Assert.False(svc.Verify(""));
        Assert.False(svc.Verify("   "));
        Assert.False(svc.Verify("----"));
        Assert.False(svc.Verify(code[..^1]));           // one character short
        Assert.False(svc.Verify(code + "A"));           // one character too long
        Assert.False(svc.Verify(code[..9]));            // only a prefix
        Assert.False(svc.Verify("ADMIN"));
        Assert.False(svc.Verify("setup-code"));
    }

    [Fact]
    public void Verify_does_not_throw_on_non_ASCII_input_it_just_fails()
    {
        var svc = Create();
        svc.EnsureForSetup(true);
        Assert.False(svc.Verify("ÄÖÜ-日本語-🔐"));
    }

    [Fact]
    public void An_empty_code_file_never_verifies_anything()
    {
        var svc = Create();
        File.WriteAllText(svc.FilePath, "\n");
        Assert.False(svc.Verify("\n"));
        Assert.False(svc.Verify("-"));
    }

    [Fact]
    public void Verify_without_a_code_file_is_always_false()
    {
        var svc = Create();
        Assert.False(svc.IsAvailable);
        Assert.False(svc.Verify("AAAA-AAAA"));
    }

    [Fact]
    public void The_code_is_single_use_Consume_deletes_the_file_and_nothing_verifies_afterwards()
    {
        var svc = Create();
        svc.EnsureForSetup(true);
        var code = CodeOf(svc);
        Assert.True(svc.Verify(code));

        svc.Consume();

        Assert.False(svc.IsAvailable);
        Assert.False(File.Exists(svc.FilePath));
        Assert.False(svc.Verify(code));
        svc.Consume();   // consuming twice is harmless
    }

    [Fact]
    public void A_restart_while_setup_is_still_open_keeps_the_same_code()
    {
        var first = Create();
        first.EnsureForSetup(true);
        var code = CodeOf(first);

        var afterRestart = Create();
        afterRestart.EnsureForSetup(true);

        Assert.Equal(code, CodeOf(afterRestart));
    }

    [Fact]
    public void A_lost_code_file_is_replaced_by_a_new_code_on_the_next_start()
    {
        var svc = Create();
        svc.EnsureForSetup(true);
        var old = CodeOf(svc);
        svc.Consume();

        Create().EnsureForSetup(true);

        Assert.True(svc.IsAvailable);
        Assert.NotEqual(old, CodeOf(svc));
    }

    [Fact]
    public void An_installation_that_already_has_users_removes_a_leftover_code_file()
    {
        var svc = Create();
        svc.EnsureForSetup(true);
        Assert.True(svc.IsAvailable);

        svc.EnsureForSetup(setupRequired: false);

        Assert.False(svc.IsAvailable);
    }

    [Fact]
    public void No_code_file_is_created_when_setup_is_not_required()
    {
        var svc = Create();
        svc.EnsureForSetup(setupRequired: false);
        Assert.False(File.Exists(svc.FilePath));
    }

    [Fact]
    public void The_data_folder_is_created_when_it_does_not_exist_yet()
    {
        var nested = Path.Combine(_dir.Path, "does", "not", "exist");
        var svc = new SetupCodeService(new DataPaths(nested), _log);
        svc.EnsureForSetup(true);
        Assert.True(svc.IsAvailable);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void On_Unix_the_code_file_is_readable_by_its_owner_only()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes do not exist on Windows; the Windows variant is the ACL test.");
        var svc = Create();
        svc.EnsureForSetup(true);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(svc.FilePath));
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void On_Unix_a_pre_existing_world_readable_code_file_is_tightened_to_owner_only()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes do not exist on Windows.");
        var svc = Create();
        File.WriteAllText(svc.FilePath, "AAAA-BBBB\n");
        File.SetUnixFileMode(svc.FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        svc.EnsureForSetup(true);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(svc.FilePath));
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void On_Windows_the_code_file_has_a_protected_ACL_without_inherited_or_broad_entries()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "ACLs are Windows-only; the Unix variant checks the file mode.");
        var svc = Create();
        svc.EnsureForSetup(true);

        var security = new FileInfo(svc.FilePath).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected, "inheritance from the data folder must be switched off");

        var rules = security.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier))
            .Cast<System.Security.AccessControl.FileSystemAccessRule>().ToList();
        Assert.NotEmpty(rules);
        Assert.All(rules, r => Assert.False(r.IsInherited));

        var broad = new[]
        {
            new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.WorldSid, null),
            new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null),
            new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.AuthenticatedUserSid, null),
        };
        Assert.DoesNotContain(rules, r => broad.Contains(r.IdentityReference));
    }
}
