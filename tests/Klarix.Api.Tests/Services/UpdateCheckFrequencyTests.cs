using System.Net;
using System.Text;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Tests.Versioning;
using Klarix.Api.Versioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Services;

// The check frequency (start, daily, weekly, manual), the manual check that always works, the failure source, the
// "checking" flag and the entries read from the release notes. The running build is a nightly of 2026; the invented
// feed offers builds of the year 2099.
[Collection(BaseDirectoryCollection.Name)]
public sealed class UpdateCheckFrequencyTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BaseDirFile _version = new("version.txt", "v2026.11.12\nv2026.11.12.13.557\n");
    private readonly SqliteDb _db = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(UpdateTestData.Start));

    public void Dispose()
    {
        _db.Dispose();
        _version.Dispose();
    }

    private const string Offer = """[ { "tag_name": "v2099.1.5.1.1-nightly", "published_at": "2099-01-05T10:00:00Z" } ]""";

    // Counts the requests and can hold or fail the answer.
    private sealed class Feed(string json) : IHttpClientFactory
    {
        public int Requests;
        public List<Uri> Uris { get; } = [];
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Json { get; set; } = json;
        public TaskCompletionSource? Hold { get; set; }

        private sealed class Handler(Feed feed) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref feed.Requests);
                feed.Uris.Add(request.RequestUri!);
                if (feed.Hold is { } hold) await hold.Task.WaitAsync(cancellationToken);
                return new HttpResponseMessage(feed.Status) { Content = new StringContent(feed.Json, Encoding.UTF8, "application/json") };
            }
        }

        public HttpClient CreateClient(string name) => new(new Handler(this));
    }

    private UpdateCheckService Service(Feed feed, string? channel = "nightly", params (string Key, string Value)[] extra)
    {
        var settings = new Dictionary<string, string?> { ["KLARIX_CHANNEL"] = channel };
        foreach (var (k, v) in extra) settings[k] = v;
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var version = new VersionService(new StubHostEnvironment(), config, NullLogger<VersionService>.Instance);
        return new UpdateCheckService(feed, _db.Factory, version, config, NullLogger<UpdateCheckService>.Instance, null, _time);
    }

    private void Store(string key, string value)
    {
        using var db = _db.Create();
        db.SystemSettings.Add(new SystemSetting { Key = key, Value = value });
        db.SaveChanges();
    }

    // ---------- the setting ----------

    [Theory]
    [InlineData(null, null, "start")]               // nothing stored: the default
    [InlineData(null, "true", "start")]             // the old switch was on
    [InlineData(null, "false", "manual")]           // the old switch was off: now "manually only"
    [InlineData("daily", "false", "daily")]         // a stored frequency wins over the old switch
    [InlineData("weekly", null, "weekly")]
    [InlineData("manual", "true", "manual")]
    [InlineData("hourly", null, "start")]           // a value this version does not know counts as missing
    [InlineData("hourly", "false", "manual")]
    [InlineData("", null, "start")]
    public void The_stored_values_become_one_frequency(string? stored, string? legacy, string expected) =>
        Assert.Equal(expected, AppSettingsService.ResolveUpdateCheckFrequency(stored, legacy));

    [Fact]
    public async Task An_installation_that_had_the_check_switched_off_reads_as_manual_without_any_data_changing()
    {
        Store("update.checkEnabled", "false");
        Store("update.channel", "nightly");

        var settings = await new AppSettingsService(_db.Factory).GetAllAsync();
        var status = await Service(new Feed(Offer), channel: "release").GetStatusAsync();

        Assert.Equal("manual", settings.UpdateCheckFrequency);
        Assert.Equal("manual", status.CheckFrequency);
        Assert.Equal("release", status.CheckChannel);        // the old channel setting is gone: the channel is the build's own
        using var db = _db.Create();
        Assert.Equal(2, db.SystemSettings.Count());          // nothing was rewritten
    }

    [Fact]
    public async Task Saving_the_frequency_stores_it_and_never_writes_the_removed_keys()
    {
        var service = new AppSettingsService(_db.Factory);
        var current = await service.GetAllAsync();

        await service.SaveAllAsync(new AppSettingsUpdateRequest(UpdateCheckFrequency: "weekly").Merge(current));

        Assert.Equal("weekly", (await service.GetAllAsync()).UpdateCheckFrequency);
        using var db = _db.Create();
        Assert.Contains(db.SystemSettings, s => s.Key == "update.checkFrequency" && s.Value == "weekly");
        Assert.DoesNotContain(db.SystemSettings, s => s.Key is "update.checkEnabled" or "update.channel");
    }

    [Fact]
    public async Task A_save_without_the_frequency_keeps_the_stored_one()
    {
        var service = new AppSettingsService(_db.Factory);
        await service.SaveAllAsync(new AppSettingsUpdateRequest(UpdateCheckFrequency: "daily").Merge(await service.GetAllAsync()));

        await service.SaveAllAsync(new AppSettingsUpdateRequest(FeatureDebts: false).Merge(await service.GetAllAsync()));

        Assert.Equal("daily", (await service.GetAllAsync()).UpdateCheckFrequency);
    }

    [Fact]
    public async Task An_invalid_frequency_is_a_field_error_with_the_text_of_the_contract()
    {
        var current = await new AppSettingsService(_db.Factory).GetAllAsync();

        var errors = AppSettingsService.Validate(new AppSettingsUpdateRequest(UpdateCheckFrequency: "hourly").Merge(current));

        var error = Assert.Single(errors);
        Assert.Equal("updateCheckFrequency", error.Key);
        Assert.Equal("Die Häufigkeit muss start, daily, weekly oder manual sein.", error.Value.In(Klarix.Api.Localization.UiLanguage.De));
        Assert.Equal("The frequency must be start, daily, weekly or manual.", error.Value.In(Klarix.Api.Localization.UiLanguage.En));
        Assert.Empty(AppSettingsService.Validate(new AppSettingsUpdateRequest(UpdateCheckFrequency: "manual").Merge(current)));
    }

    // ---------- when a check is due ----------

    [Theory]
    // start: every 12 hours since the last successful check
    [InlineData("start", 11, true, false)]
    [InlineData("start", 12, true, true)]
    [InlineData("daily", 23, true, false)]
    [InlineData("daily", 24, true, true)]
    [InlineData("weekly", 24 * 7 - 1, true, false)]
    [InlineData("weekly", 24 * 7, true, true)]
    // never a check by itself
    [InlineData("manual", 24 * 365, true, false)]
    // no successful check yet: due, as long as the last attempt is not recent
    [InlineData("start", 0, false, true)]
    [InlineData("weekly", 0, false, true)]
    public void The_frequency_says_when_the_next_automatic_check_is_due(string frequency, int hoursSinceLastCheck, bool hadSuccess, bool due)
    {
        var now = UpdateTestData.Start;
        DateTime? lastOk = hadSuccess ? now.AddHours(-hoursSinceLastCheck) : null;
        var lastAttempt = lastOk ?? DateTime.MinValue;

        Assert.Equal(due, UpdateCheckService.IsDue(frequency, lastOk, lastAttempt, now));
    }

    [Fact]
    public void After_only_failures_the_next_attempt_waits_half_an_hour()
    {
        var now = UpdateTestData.Start;
        Assert.False(UpdateCheckService.IsDue("start", null, now.AddMinutes(-29), now));
        Assert.True(UpdateCheckService.IsDue("start", null, now.AddMinutes(-31), now));
        // also when an old success is long overdue
        Assert.False(UpdateCheckService.IsDue("start", now.AddDays(-3), now.AddMinutes(-5), now));
    }

    [Theory]
    [InlineData("start")]
    [InlineData("daily")]
    [InlineData("weekly")]
    public async Task The_check_after_the_start_runs_for_every_frequency_but_manual(string frequency)
    {
        Store("update.checkFrequency", frequency);
        var feed = new Feed(Offer);

        await Service(feed).AutoCheckAsync(atStart: true);

        Assert.Equal(1, feed.Requests);
    }

    [Fact]
    public async Task Manual_never_checks_by_itself()
    {
        Store("update.checkFrequency", "manual");
        var feed = new Feed(Offer);
        var service = Service(feed);

        await service.AutoCheckAsync(atStart: true);
        _time.Advance(TimeSpan.FromDays(30));
        await service.AutoCheckAsync(atStart: false);

        Assert.Equal(0, feed.Requests);
    }

    [Fact]
    public async Task Start_asks_again_after_twelve_hours_daily_after_a_day_weekly_after_a_week()
    {
        foreach (var (frequency, hours) in new[] { ("start", 12), ("daily", 24), ("weekly", 24 * 7) })
        {
            using var db = _db.Create();
            db.SystemSettings.RemoveRange(db.SystemSettings.Where(s => s.Key == "update.checkFrequency"));
            db.SaveChanges();
            Store("update.checkFrequency", frequency);
            var feed = new Feed(Offer);
            var service = Service(feed);

            await service.AutoCheckAsync(atStart: true);
            _time.Advance(TimeSpan.FromHours(hours) - TimeSpan.FromMinutes(1));
            await service.AutoCheckAsync(atStart: false);
            Assert.True(feed.Requests == 1, $"{frequency}: asked again too early");

            _time.Advance(TimeSpan.FromMinutes(2));
            await service.AutoCheckAsync(atStart: false);
            Assert.True(feed.Requests == 2, $"{frequency}: did not ask when due");
        }
    }

    [Fact]
    public async Task A_dev_build_never_asks()
    {
        var feed = new Feed(Offer);
        var service = Service(feed, channel: null);

        await service.AutoCheckAsync(atStart: true);
        var status = await service.CheckAsync(force: true);

        Assert.Equal(0, feed.Requests);
        Assert.Equal("disabled", status.Status);
        Assert.Equal("dev", status.DisabledReason);
    }

    // ---------- the manual check always works ----------

    [Fact]
    public async Task The_manual_check_also_works_when_the_frequency_is_manual()
    {
        Store("update.checkFrequency", "manual");
        var feed = new Feed(Offer);

        var status = await Service(feed).CheckAsync(force: true);

        Assert.Equal(1, feed.Requests);
        Assert.Equal("update_available", status.Status);
        Assert.Equal("manual", status.CheckFrequency);
        Assert.Equal("v2099.1.5.1.1", status.Latest!.Version);
        Assert.NotNull(status.CheckedAt);
    }

    [Fact]
    public async Task The_manual_check_ignores_the_cache_but_not_the_ten_second_gap()
    {
        var feed = new Feed(Offer);
        var service = Service(feed);

        await service.CheckAsync(force: true);
        await service.CheckAsync(force: true);                       // within 10 s: no second request
        Assert.Equal(1, feed.Requests);

        _time.Advance(TimeSpan.FromSeconds(11));
        await service.CheckAsync(force: true);                       // a fresh cached result is no reason to skip a manual check
        Assert.Equal(2, feed.Requests);

        _time.Advance(TimeSpan.FromSeconds(11));
        await service.CheckAsync(force: false);                      // not forced: the cached result is used
        Assert.Equal(2, feed.Requests);
    }

    // ---------- failures ----------

    [Fact]
    public async Task A_failed_manual_check_is_marked_manual_and_an_automatic_one_automatic_and_neither_is_cached()
    {
        var feed = new Feed(Offer) { Status = HttpStatusCode.InternalServerError };
        var service = Service(feed);

        var manual = await service.CheckAsync(force: true);
        Assert.Equal("error", manual.Status);
        Assert.Equal("manual", manual.ErrorSource);
        Assert.Equal("update.check_failed", manual.Error!.Code);

        _time.Advance(TimeSpan.FromSeconds(11));
        await service.AutoCheckAsync(atStart: true);
        var automatic = await service.GetStatusAsync();
        Assert.Equal("error", automatic.Status);
        Assert.Equal("automatic", automatic.ErrorSource);
        Assert.Equal(2, feed.Requests);

        // The source recovers: the next check succeeds and the error is gone.
        feed.Status = HttpStatusCode.OK;
        _time.Advance(TimeSpan.FromSeconds(11));
        var ok = await service.CheckAsync(force: true);
        Assert.Equal("update_available", ok.Status);
        Assert.Null(ok.ErrorSource);
        Assert.Null(ok.Error);
    }

    [Fact]
    public async Task The_error_source_is_only_there_with_an_error()
    {
        var status = await Service(new Feed(Offer)).GetStatusAsync();

        Assert.Equal("never", status.Status);
        Assert.Null(status.ErrorSource);
        Assert.False(status.Checking);
    }

    [Fact]
    public async Task While_a_request_is_in_flight_every_window_sees_checking()
    {
        var feed = new Feed(Offer) { Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var service = Service(feed);

        var running = service.CheckAsync(force: true);
        while (feed.Requests == 0) await Task.Delay(5, Ct);

        Assert.True((await service.GetStatusAsync()).Checking);

        feed.Hold.SetResult();
        var done = await running;
        Assert.False(done.Checking);
        Assert.False((await service.GetStatusAsync()).Checking);
    }

    // ---------- tags and the release source ----------

    [Theory]
    [InlineData("v2099.01.5.1.1-nightly")]      // leading zero in the month
    [InlineData("v2099.13.5.1.1-nightly")]      // month 13
    [InlineData("v2099.1.05.1.1-nightly")]      // leading zero in the commit
    [InlineData("v2099.1.5.1.1")]               // five segments are no release
    [InlineData("v2099.1.5-nightly")]           // three segments are no nightly
    [InlineData("v2099.1.5.1.1-rc1")]
    [InlineData("v٢٠٩٩.1.5.1.1-nightly")]       // non-ASCII digits
    public async Task Tags_that_are_not_of_our_scheme_are_never_offered(string tag)
    {
        var status = await Service(new Feed($$"""[ { "tag_name": "{{tag}}" } ]""")).CheckAsync(force: true);

        Assert.Equal("up_to_date", status.Status);
        Assert.Null(status.Latest);
    }

    [Fact]
    public async Task The_newest_of_the_channel_is_offered_and_a_draft_never()
    {
        var feed = new Feed("""
            [ { "tag_name": "v2099.1.9.1.1-nightly", "draft": true },
              { "tag_name": "v2099.1.5.1.1-nightly" },
              { "tag_name": "v2099.1.7.2.2-nightly" },
              { "tag_name": "v2099.1.3" } ]
            """);

        var status = await Service(feed).CheckAsync(force: true);

        // Release v2099.1.3 is older (commit 3) than the nightlies of commit 5 and 7.
        Assert.Equal("v2099.1.7.2.2", status.Latest!.Version);
        Assert.Equal("v2099.1.7.2.2-nightly", status.Latest.Tag);
        Assert.Equal("nightly", status.Latest.Channel);
        Assert.Equal("nightly", status.ImageTag);
    }

    [Theory]
    [InlineData("http://updates.example.test:8080", false, "api.github.com")]    // plain http that is not this machine: refused
    [InlineData("http://updates.example.test:8080", true, "updates.example.test")] // only with the test switch
    [InlineData("http://127.0.0.1:9", false, "127.0.0.1")]                        // loopback is fine without it
    [InlineData("https://mirror.example.test", false, "mirror.example.test")]
    public async Task A_plain_http_release_source_that_is_not_loopback_needs_the_test_switch(string apiBase, bool allowHttp, string expectedHost)
    {
        var feed = new Feed("[]");
        var extra = new List<(string, string)> { ("UPDATE_API_BASE", apiBase) };
        if (allowHttp) extra.Add((UpdateCheckService.AllowHttpSourceVariable, "1"));

        await Service(feed, "nightly", [.. extra]).CheckAsync(force: true);

        Assert.Equal(expectedHost, feed.Uris.Single().Host);
    }

    // The same table as the updater's test "Release_source_address_rule" (updater/tests/.../HeartbeatAndOptionsTests.cs):
    // both read UPDATE_API_BASE through ReleaseOffers.ResolveApiBase, so user info and a query are refused on both sides.
    [Theory]
    [InlineData("https://mirror.example.org/", false, "https://mirror.example.org")]
    [InlineData("http://127.0.0.1:5329", false, "http://127.0.0.1:5329")]
    [InlineData("http://feed", false, "https://api.github.com")]
    [InlineData("http://feed", true, "http://feed")]
    [InlineData("ftp://feed", true, "https://api.github.com")]
    [InlineData("https://user:pw@mirror.example.org", false, "https://api.github.com")]
    [InlineData("http://user:pw@127.0.0.1:5329", true, "https://api.github.com")]
    [InlineData("https://mirror.example.org/?token=abc", false, "https://api.github.com")]
    [InlineData("https://mirror.example.org?", false, "https://api.github.com")]
    [InlineData("https://mirror.example.org/#frag", false, "https://api.github.com")]
    [InlineData("not an address", false, "https://api.github.com")]
    [InlineData("", false, "https://api.github.com")]
    public void The_release_source_address_follows_the_shared_rule(string apiBase, bool allowHttp, string expected)
    {
        var settings = new Dictionary<string, string?> { ["UPDATE_API_BASE"] = apiBase };
        if (allowHttp) settings[UpdateCheckService.AllowHttpSourceVariable] = "1";
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        Assert.Equal(expected, UpdateCheckService.ResolveApiBase(config));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData(" 1 ", true)]        // blanks around the value do not matter (the updater trims too)
    [InlineData("true", false)]      // only the exact value 1
    [InlineData("0", false)]
    [InlineData("", false)]
    public void The_test_switch_is_on_only_for_the_value_1(string value, bool on) =>
        Assert.Equal(on, UpdateCheckService.AllowsHttpSource(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [UpdateCheckService.AllowHttpSourceVariable] = value }).Build()));

    [Fact]
    public void Without_the_test_switch_the_default_is_off()
    {
        Assert.False(UpdateCheckService.AllowsHttpSource(new ConfigurationBuilder().Build()));
    }

    // ---------- the test switch announces itself at every start ----------

    private static async Task<CapturingLogger<UpdateCheckBackgroundService>> StartBackgroundAsync(params (string Key, string Value)[] settings)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value)).Build();
        var log = new CapturingLogger<UpdateCheckBackgroundService>();
        var scopes = new ServiceCollection().BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();
        using var service = new UpdateCheckBackgroundService(scopes, config, log);

        await service.StartAsync(Ct);   // runs up to its first wait, where the 30 seconds before the first check begin
        await service.StopAsync(Ct);
        return log;
    }

    [Fact]
    public async Task The_http_test_switch_logs_a_warning_at_every_start()
    {
        var log = await StartBackgroundAsync((UpdateCheckService.AllowHttpSourceVariable, "1"));

        var warning = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
        Assert.Contains("KLARIX_UPDATE_SOURCE_ALLOW_HTTP=1", warning.Message);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("true")]
    public async Task Without_the_switch_the_start_is_silent(string value)
    {
        Assert.Empty((await StartBackgroundAsync((UpdateCheckService.AllowHttpSourceVariable, value))).Entries);
        Assert.Empty((await StartBackgroundAsync()).Entries);
    }

    // ---------- entries read from the release notes ----------

    private const string ChannelFileLayout = """
        # Changelog

        <a id="english"></a>
        ## English

        ## v2099.1.7.2.2

        ### Dashboard
        - ✨ **New:** Seventh feature.

        ### 🛠️ For admins

        **Setup**
        - 🔧 **Fix:** Admin detail of seven.

        ## v2099.1.5.1.1

        ### Dashboard
        - 🔄 **Change:** Fifth change.

        ## v2026.11.12.13.557

        ### Dashboard
        - ✨ **New:** The running one.

        ## v2026.11.1.1.1

        ### Dashboard
        - ✨ **New:** Long ago.

        <a id="deutsch"></a>
        ## Deutsch

        ## v2099.1.7.2.2

        ### Dashboard
        - ✨ **Neu:** Siebte Funktion.

        ## v2099.1.5.1.1

        ### Dashboard
        - 🔄 **Änderung:** Fünfte Änderung.
        """;

    private static string Feed1(string tag, string notes) =>
        System.Text.Json.JsonSerializer.Serialize(new[] { new { tag_name = tag, body = notes } });

    [Fact]
    public async Task The_entries_newer_than_the_running_build_are_read_from_a_release_note_in_the_layout_of_the_channel_file_newest_first()
    {
        var status = await Service(new Feed(Feed1("v2099.1.7.2.2-nightly", ChannelFileLayout))).CheckAsync(force: true);

        var entries = status.Latest!.Entries;
        Assert.Equal(["v2099.1.7.2.2", "v2099.1.5.1.1"], entries.Select(e => e.Version).ToArray());   // not the running one, not the old one
        Assert.Equal("v2099.1.7.2.2 (α)", entries[0].Display);
        Assert.Equal("nightly", entries[0].Channel);
        Assert.Equal("Seventh feature.", entries[0].Content["en"].Areas[0].Lines[0].Text);
        Assert.Equal("Siebte Funktion.", entries[0].Content["de"].Areas[0].Lines[0].Text);
        Assert.NotNull(entries[0].Content["en"].AdminAreas);                 // the endpoint is admin-only: the admin lines are there
        Assert.Equal("Admin detail of seven.", entries[0].Content["en"].AdminAreas![0].Lines[0].Text);
        Assert.Contains("Seventh feature.", status.Latest.Notes);            // the raw notes stay as they are
    }

    [Fact]
    public async Task Older_entries_folded_away_on_the_release_page_are_read_like_the_others()
    {
        // The layout of .github/scripts/release-notes.ts: the released version is visible, the older entries are inside <details>.
        const string notes =
            "<a id=\"english\"></a>\n## English\n\n## v2099.1.7.2.2\n\n### Dashboard\n- ✨ **New:** Seventh feature.\n\n" +
            "<details>\n<summary>Earlier versions</summary>\n\n## v2099.1.5.1.1\n\n### Dashboard\n- 🔄 **Change:** Fifth change.\n\n</details>\n\n---\n\n" +
            "<a id=\"deutsch\"></a>\n## Deutsch\n\n## v2099.1.7.2.2\n\n### Dashboard\n- ✨ **Neu:** Siebte Funktion.\n\n" +
            "<details>\n<summary>Frühere Versionen</summary>\n\n## v2099.1.5.1.1\n\n### Dashboard\n- 🔄 **Geändert:** Fünfte Änderung.\n\n</details>\n";

        var status = await Service(new Feed(Feed1("v2099.1.7.2.2-nightly", notes))).CheckAsync(force: true);

        var entries = status.Latest!.Entries;
        Assert.Equal(["v2099.1.7.2.2", "v2099.1.5.1.1"], entries.Select(e => e.Version).ToArray());
        string[] Texts(string language) => entries.Select(e => Assert.Single(Assert.Single(e.Content[language].Areas).Lines).Text).ToArray();
        Assert.Equal(["Seventh feature.", "Fifth change."], Texts("en"));
        Assert.Equal(["Siebte Funktion.", "Fünfte Änderung."], Texts("de"));
    }

    [Fact]
    public async Task A_release_note_in_the_older_layout_with_only_its_own_body_gives_one_entry_of_that_version()
    {
        const string notes = "## English\n\n### Dashboard\n- ✨ **New:** Only body.\n\n---\n\n## Deutsch\n\n### Dashboard\n- ✨ **Neu:** Nur der Inhalt.\n";

        var status = await Service(new Feed(Feed1("v2099.1.5.1.1-nightly", notes))).CheckAsync(force: true);

        var entry = Assert.Single(status.Latest!.Entries);
        Assert.Equal("v2099.1.5.1.1", entry.Version);
        Assert.Equal("Only body.", entry.Content["en"].Areas[0].Lines[0].Text);
        Assert.Equal("Nur der Inhalt.", entry.Content["de"].Areas[0].Lines[0].Text);
    }

    [Fact]
    public async Task The_entry_of_the_offer_itself_is_kept_even_when_it_is_not_newer_by_the_counters()
    {
        // A release of the same commit as the running nightly outranks it, but its entry has smaller counters.
        const string notes = "<a id=\"english\"></a>\n## English\n\n## v2026.11.12\n\n### Dashboard\n- ✨ **New:** The release.\n";
        var feed = new Feed(Feed1("v2026.11.12", notes));

        var status = await Service(feed).CheckAsync(force: true);

        Assert.Equal("update_available", status.Status);
        Assert.Equal(["v2026.11.12"], status.Latest!.Entries.Select(e => e.Version).ToArray());
    }

    [Theory]
    [InlineData("")]
    [InlineData("just words")]
    [InlineData("## English\n\nno deutsch heading")]
    [InlineData("## Deutsch\n\n## English\n\nswapped")]
    public async Task Release_notes_without_entries_give_an_empty_list_and_do_not_fail_the_check(string notes)
    {
        var status = await Service(new Feed(Feed1("v2099.1.5.1.1-nightly", notes))).CheckAsync(force: true);

        Assert.Equal("update_available", status.Status);
        Assert.Empty(status.Latest!.Entries);
    }

    [Fact]
    public async Task Without_notes_there_is_an_empty_list_not_a_missing_one()
    {
        var status = await Service(new Feed(Offer)).CheckAsync(force: true);

        var json = System.Text.Json.JsonSerializer.Serialize(status, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        Assert.Equal(System.Text.Json.JsonValueKind.Array, doc.RootElement.GetProperty("latest").GetProperty("entries").ValueKind);
    }

    [Fact]
    public async Task Release_notes_of_20000_characters_are_cut_but_still_read()
    {
        var notes = ChannelFileLayout + "\n" + new string('x', 30_000);

        var status = await Service(new Feed(Feed1("v2099.1.7.2.2-nightly", notes))).CheckAsync(force: true);

        Assert.Equal(20_000, status.Latest!.Notes!.Length);
        Assert.NotEmpty(status.Latest.Entries);
    }

    // ---------- the answer carries the new members under these names ----------

    [Fact]
    public async Task The_status_carries_frequency_checking_error_source_and_install_under_these_names()
    {
        var status = await Service(new Feed(Offer), "nightly", ("DOTNET_RUNNING_IN_CONTAINER", "true")).CheckAsync(force: true);

        var json = System.Text.Json.JsonSerializer.Serialize(status, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("start", root.GetProperty("checkFrequency").GetString());
        Assert.False(root.GetProperty("checking").GetBoolean());
        Assert.Equal("manual", root.GetProperty("install").GetProperty("mode").GetString());   // docker, no updater service in this rig
        Assert.False(root.GetProperty("install").GetProperty("updater").GetProperty("present").GetBoolean());
        Assert.True(!root.TryGetProperty("errorSource", out var source) || source.ValueKind == System.Text.Json.JsonValueKind.Null);
        Assert.True(!root.TryGetProperty("disabledReason", out var reason) || reason.ValueKind == System.Text.Json.JsonValueKind.Null);
        Assert.Equal("docker compose pull && docker compose up -d", root.GetProperty("command").GetString());
    }

    [Fact]
    public async Task On_Unraid_the_platform_owns_the_update_and_there_is_no_updater_or_run_to_show()
    {
        var status = await Service(new Feed(Offer), "nightly", ("HOST_OS", "Unraid")).GetStatusAsync();

        Assert.Equal("unraid", status.Platform);
        Assert.Equal("platform", status.Install.Mode);
        Assert.Null(status.Install.Updater);
        Assert.Null(status.Install.Run);
        Assert.Null(status.Command);
    }

    [Fact]
    public async Task A_dev_build_has_no_install_mode()
    {
        var status = await Service(new Feed(Offer), channel: null, ("DOTNET_RUNNING_IN_CONTAINER", "true")).GetStatusAsync();
        Assert.Equal("none", status.Install.Mode);
    }
}
