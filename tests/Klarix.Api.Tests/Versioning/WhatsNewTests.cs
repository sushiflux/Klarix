using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Versioning;

// ChangelogStore (reads the channel's file next to the binaries, cached) and WhatsNewService (which
// entries a user has not seen yet). The running build is a nightly v2026.11.12.13.557 in these tests.
[Collection(BaseDirectoryCollection.Name)]
public sealed class WhatsNewTests : IDisposable
{
    private const string NightlyChangelog = """
        # Changelog – Nightly (α)

        <a id="english"></a>
        ## English

        ## v2026.11.12.14.600

        ### Dashboard
        - ✨ **New:** From the future.

        ## v2026.11.12.13.557

        ### Dashboard
        - ✨ **New:** Current feature.

        ### 🛠️ For admins

        **Users**
        - 🔒 **Security:** Admin-only detail.

        ## v2026.11.11.10.400

        ### General
        - 🔧 Only maintenance.

        ## v2026.11.10.9.300

        ### Accounts
        - 🔧 **Fix:** Older fix.

        ## v2026.11.9.8.200

        ### 🛠️ For admins

        **Server**
        - ✨ **New:** Only admins care.

        <a id="deutsch"></a>
        ## Deutsch

        ## v2026.11.12.13.557

        ### Dashboard
        - ✨ **Neu:** Aktuelle Funktion.
        """;

    private readonly SqliteDb _db = new();
    private readonly BaseDirFile _version = new("version.txt", "v2026.11.12\nv2026.11.12.13.557\n");
    private readonly BaseDirFile _changelog = new(ChangelogStore.FileNameFor(BuildChannel.Nightly), NightlyChangelog);

    public void Dispose()
    {
        _changelog.Dispose();
        _version.Dispose();
        _db.Dispose();
    }

    private static VersionService Version(string? channel) =>
        new(new StubHostEnvironment(),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["KLARIX_CHANNEL"] = channel }).Build(),
            new CapturingLogger<VersionService>());

    private WhatsNewService Service(string? channel = "nightly") =>
        new(_db.Factory, Version(channel), new ChangelogStore(new CapturingLogger<ChangelogStore>()));

    private int NewUser(string? seen)
    {
        var user = _db.AddUser("u" + Guid.NewGuid().ToString("N")[..8]);
        if (seen is not null)
        {
            using var db = _db.Create();
            db.Users.Where(u => u.Id == user.Id).ExecuteUpdate(s => s.SetProperty(u => u.WhatsNewSeenVersion, seen));
        }
        return user.Id;
    }

    private string? StoredSeen(int userId)
    {
        using var db = _db.Create();
        return db.Users.Where(u => u.Id == userId).Select(u => u.WhatsNewSeenVersion).Single();
    }

    // ---------- ChangelogStore ----------

    [Theory]
    [InlineData(BuildChannel.Release, "CHANGELOG.md")]
    [InlineData(BuildChannel.Beta, "CHANGELOG.beta.md")]
    [InlineData(BuildChannel.Nightly, "CHANGELOG.nightly.md")]
    [InlineData(BuildChannel.Dev, "CHANGELOG.md")]       // a dev build reads the release file for the history view
    public void Every_channel_has_its_own_file(BuildChannel channel, string file)
    {
        Assert.Equal(file, ChangelogStore.FileNameFor(channel));
    }

    [Fact]
    public void Entries_come_newest_first_regardless_of_their_order_in_the_file()
    {
        var versions = new ChangelogStore(new CapturingLogger<ChangelogStore>()).Get(BuildChannel.Nightly).Select(e => e.Version).ToArray();
        Assert.Equal(["v2026.11.12.14.600", "v2026.11.12.13.557", "v2026.11.11.10.400", "v2026.11.10.9.300", "v2026.11.9.8.200"], versions);
    }

    [Fact]
    public void A_missing_file_is_a_valid_empty_state_with_a_warning()
    {
        using var _ = new BaseDirFile(ChangelogStore.FileNameFor(BuildChannel.Beta), null);
        var log = new CapturingLogger<ChangelogStore>();

        Assert.Empty(new ChangelogStore(log).Get(BuildChannel.Beta));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("CHANGELOG.beta.md"));
    }

    [Fact]
    public void The_parsed_file_is_cached_until_Flush()
    {
        var store = new ChangelogStore(new CapturingLogger<ChangelogStore>());
        Assert.NotEmpty(store.Get(BuildChannel.Nightly));

        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "CHANGELOG.nightly.md"), "# empty\n");
        Assert.NotEmpty(store.Get(BuildChannel.Nightly));      // still the cached result

        store.Flush();
        Assert.Empty(store.Get(BuildChannel.Nightly));
    }

    // ---------- WhatsNewService: which entries are unseen ----------

    [Fact]
    public async Task A_user_without_a_stored_version_gets_only_the_newest_entry_up_to_the_running_build()
    {
        var dto = await Service().GetUnseenAsync(NewUser(null), isAdmin: false);

        var entry = Assert.Single(dto.Entries);
        Assert.Equal("v2026.11.12.13.557", entry.Version);
        Assert.True(dto.AutoOpen);
        Assert.Null(dto.LastSeenVersion);
    }

    [Fact]
    public async Task Entries_newer_than_the_running_build_are_never_shown()
    {
        var dto = await Service().GetUnseenAsync(NewUser("v2026.11.1.1.1"), isAdmin: true);
        Assert.DoesNotContain(dto.Entries, e => e.Version == "v2026.11.12.14.600");
    }

    [Fact]
    public async Task Everything_between_the_last_seen_version_and_the_running_build_is_shown_newest_first()
    {
        var dto = await Service().GetUnseenAsync(NewUser("v2026.11.9.8.200"), isAdmin: false);

        // 11.11.10.400 is maintenance only and 11.9 is admin-only: neither counts for a regular user.
        Assert.Equal(["v2026.11.12.13.557", "v2026.11.10.9.300"], dto.Entries.Select(e => e.Version).ToArray());
    }

    [Fact]
    public async Task Nothing_opens_once_the_running_version_has_been_seen()
    {
        var dto = await Service().GetUnseenAsync(NewUser("v2026.11.12.13.557"), isAdmin: true);
        Assert.Empty(dto.Entries);
        Assert.False(dto.AutoOpen);
        Assert.Equal("v2026.11.12.13.557", dto.LastSeenVersion);
    }

    [Fact]
    public async Task An_entry_with_only_maintenance_lines_never_opens_the_window()
    {
        var dto = await Service().GetUnseenAsync(NewUser("v2026.11.10.9.300"), isAdmin: true);
        Assert.DoesNotContain(dto.Entries, e => e.Version == "v2026.11.11.10.400");
    }

    [Fact]
    public async Task The_admin_lines_are_sent_to_administrators_only()
    {
        var service = Service();
        var forUser = (await service.GetUnseenAsync(NewUser("v2026.11.1.1.1"), isAdmin: false)).Entries[0];
        var forAdmin = (await service.GetUnseenAsync(NewUser("v2026.11.1.1.1"), isAdmin: true)).Entries[0];

        Assert.All(forUser.Content.Values, c => Assert.Null(c.AdminAreas));
        Assert.DoesNotContain("Admin-only detail", System.Text.Json.JsonSerializer.Serialize(forUser));
        Assert.All(forAdmin.Content.Values, c => Assert.NotNull(c.AdminAreas));
        Assert.NotEmpty(forAdmin.Content["en"].AdminAreas!);
        Assert.Contains("Admin-only detail", System.Text.Json.JsonSerializer.Serialize(forAdmin));
    }

    [Fact]
    public async Task An_entry_that_only_has_admin_lines_is_shown_to_administrators_only()
    {
        var user = await Service().GetUnseenAsync(NewUser("v2026.11.8.1.1"), isAdmin: false);
        var admin = await Service().GetUnseenAsync(NewUser("v2026.11.8.1.1"), isAdmin: true);

        Assert.DoesNotContain(user.Entries, e => e.Version == "v2026.11.9.8.200");
        Assert.Contains(admin.Entries, e => e.Version == "v2026.11.9.8.200");
    }

    [Fact]
    public async Task Entries_carry_both_languages_the_display_form_and_the_channel()
    {
        var dto = await Service().GetUnseenAsync(NewUser(null), isAdmin: false);
        var entry = dto.Entries.Single();

        Assert.Equal(["de", "en"], entry.Content.Keys.Order().ToArray());
        Assert.Equal("Aktuelle Funktion.", entry.Content["de"].Areas[0].Lines[0].Text);
        Assert.Equal("Current feature.", entry.Content["en"].Areas[0].Lines[0].Text);
        Assert.Equal("v2026.11.12.13.557 (α)", entry.Display);
        Assert.Equal("nightly", entry.Channel);
        Assert.Equal("nightly", dto.Channel);
        Assert.Equal("v2026.11.12.13.557 (α)", dto.Display);
    }

    [Fact]
    public async Task A_dev_build_never_opens_the_window_by_itself()
    {
        var dto = await Service(channel: null).GetUnseenAsync(NewUser(null), isAdmin: true);
        Assert.Empty(dto.Entries);
        Assert.False(dto.AutoOpen);
        Assert.Equal("dev", dto.Channel);
    }

    // ---------- MarkSeen ----------

    [Fact]
    public async Task MarkSeen_stores_the_running_version_the_client_cannot_name_one()
    {
        var id = NewUser(null);
        await Service().MarkSeenAsync(id);

        Assert.Equal("v2026.11.12.13.557", StoredSeen(id));
        Assert.Empty((await Service().GetUnseenAsync(id, isAdmin: true)).Entries);
    }

    [Fact]
    public async Task A_dev_build_stores_nothing()
    {
        var id = NewUser(null);
        await Service(channel: null).MarkSeenAsync(id);
        Assert.Null(StoredSeen(id));
    }

    [Fact]
    public async Task A_release_build_stores_the_three_segment_version()
    {
        var id = NewUser(null);
        await Service("release").MarkSeenAsync(id);
        Assert.Equal("v2026.11.12", StoredSeen(id));
    }

    // ---------- history ----------

    [Fact]
    public void History_lists_entries_up_to_the_running_build_and_hides_maintenance_only_entries()
    {
        var dto = Service().GetHistory(isAdmin: false, limit: 50);

        Assert.Equal(["v2026.11.12.13.557", "v2026.11.10.9.300"], dto.Entries.Select(e => e.Version).ToArray());
        Assert.False(dto.AutoOpen);
        Assert.Null(dto.LastSeenVersion);
    }

    [Theory]
    [InlineData(0, 1)]        // a limit below 1 still returns one entry
    [InlineData(-5, 1)]
    [InlineData(1, 1)]
    [InlineData(1000, 3)]     // clamped to 100, there are only three visible entries for an administrator
    public void History_clamps_the_limit(int limit, int expectedCount)
    {
        Assert.Equal(expectedCount, Service().GetHistory(isAdmin: true, limit).Entries.Count);
    }
}
