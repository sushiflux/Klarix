using System.Text;
using System.Text.Json;
using Klarix.Api.Versioning;
using Codes = Klarix.Api.Versioning.UpdateProtocol.ProtocolErrorCodes;

namespace Klarix.Api.Tests.Versioning;

// The three files between the app and the updater. Both programs read hostile input here (a compromised
// app writes the request, anything in the shared folder could be changed), so every rule of the reader is
// pinned: sizes, strict layout, unknown members, UUID, UTC time stamps, version strings, file names,
// codes. All values are invented.
public class UpdateProtocolTests
{
    private const string RunId = "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11";
    private static readonly DateTime T0 = new(2026, 12, 1, 14, 5, 9, DateTimeKind.Utc);
    private static readonly string Digest = "sha256:" + new string('a', 64);
    private static readonly string Digest2 = "sha256:" + new string('0', 32) + new string('f', 32);

    private const string RequestJson =
        """{"schema":2,"id":"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11","action":"update","fromVersion":"v2026.12.11.0.5067","targetVersion":"v2026.12.12.0.88","targetChannel":"nightly","requestedAt":"2026-12-01T14:05:09Z","requestedBy":{"userId":1,"userName":"admin"}}""";

    private static UpdateRequest Request() => new(
        UpdateProtocol.Version, RunId, "update", "v2026.12.11.0.5067", "v2026.12.12.0.88", "nightly", T0,
        new UpdateRequester(1, "admin"));

    private static UpdateRunStatus Running() => new(
        UpdateProtocol.Version, RunId, "running", "backup_verify", 4, 9, 42,
        [new UpdateStepStatus("preflight", "done", T0, T0.AddSeconds(2)), new UpdateStepStatus("backup_verify", "running", T0.AddSeconds(30), null)],
        "v2026.12.11.0.5067", "v2026.12.12.0.88", Digest, Digest2, false, null, null,
        "klarix-2026.12.11.0.5067-to-2026.12.12.0.88-20261201-140512.dump",
        T0, T0.AddSeconds(60), null, null);

    private static UpdateRunStatus Succeeded() => Running() with
    {
        State = "succeeded", Step = "cleanup", StepIndex = 9, Progress = 100, MigrationsRan = true, DatabaseRestored = false,
        FinishedAt = T0.AddSeconds(100),
    };

    private static UpdateRunStatus RolledBack() => Running() with
    {
        State = "rolled_back", Step = "rollback_health", StepIndex = 9, StepCount = 12, Progress = 100,
        MigrationsRan = true, DatabaseRestored = true, FinishedAt = T0.AddSeconds(200),
        Error = new UpdateRunError("updater.health_timeout", ["300"], "container klarix: unhealthy\nlast log line", "run.log"),
    };

    private static UpdateRunStatus Idle() => new(
        UpdateProtocol.Version, null, "idle", null, 0, 0, 0, [], null, null, null, null, false, null, null, null, null, T0, null, null);

    private static UpdaterHeartbeat Heartbeat() => new(
        UpdateProtocol.Version, UpdateProtocol.Version, "v2026.12.12.0.88", T0, true, "klarix", "klarix", "nightly", true, null);

    // Takes a JSON text, asserts that the part to replace is in it, and replaces it.
    private static string Mutate(string json, string from, string to)
    {
        Assert.Contains(from, json);
        return json.Replace(from, to);
    }

    private static void AssertRefused(ProtocolError? error, string code, string? field = null)
    {
        Assert.NotNull(error);
        Assert.Equal(code, error!.Code);
        if (field is not null) Assert.Equal(field, error.Field);
    }

    private static ProtocolError Refused<T>(ProtocolResult<T> result) where T : class
    {
        Assert.False(result.IsValid);
        Assert.Null(result.Value);
        return result.Error!;
    }

    // ── the request ───────────────────────────────────────────

    [Fact]
    public void A_request_is_written_with_exactly_these_members_in_this_order()
    {
        Assert.Equal(RequestJson, Encoding.UTF8.GetString(UpdateProtocol.Serialize(Request())));
    }

    [Fact]
    public void A_request_reads_back_as_written()
    {
        var result = UpdateProtocol.ParseRequest(UpdateProtocol.Serialize(Request()));
        Assert.True(result.IsValid, result.Error?.ToString());
        var r = result.Value!;
        Assert.Equal(2, r.Schema);
        Assert.Equal(RunId, r.Id);
        Assert.Equal("update", r.Action);
        Assert.Equal("v2026.12.11.0.5067", r.FromVersion);
        Assert.Equal("v2026.12.12.0.88", r.TargetVersion);
        Assert.Equal("nightly", r.TargetChannel);
        Assert.Equal(T0, r.RequestedAt);
        Assert.Equal(DateTimeKind.Utc, r.RequestedAt.Kind);
        Assert.Equal(new UpdateRequester(1, "admin"), r.RequestedBy);
    }

    [Fact]
    public void The_request_of_the_plan_is_valid()
    {
        Assert.True(UpdateProtocol.ParseRequest(RequestJson).IsValid);
    }

    [Fact]
    public void A_release_request_has_three_segments_and_a_pre_release_request_five()
    {
        var release = Request() with { FromVersion = "v2026.12.2", TargetVersion = "v2026.12.3", TargetChannel = "release" };
        Assert.Null(UpdateProtocol.Validate(release));
        // a beta installation that is offered a release: from has five segments, the target three
        var beta = Request() with { FromVersion = "v2026.12.11.0.5067", TargetVersion = "v2026.12.12", TargetChannel = "release" };
        Assert.Null(UpdateProtocol.Validate(beta));

        AssertRefused(UpdateProtocol.Validate(Request() with { TargetChannel = "release" }), Codes.Invalid, "targetVersion");   // five segments, release channel
        AssertRefused(UpdateProtocol.Validate(Request() with { TargetVersion = "v2026.12.12", TargetChannel = "nightly" }), Codes.Invalid, "targetVersion");
        AssertRefused(UpdateProtocol.Validate(Request() with { TargetVersion = "v2026.12.12", TargetChannel = "beta" }), Codes.Invalid, "targetVersion");
    }

    [Fact]
    public void Every_rule_of_the_request_names_the_member_it_refused()
    {
        AssertRefused(UpdateProtocol.Validate(Request() with { Schema = 3 }), Codes.SchemaUnsupported, "schema");
        AssertRefused(UpdateProtocol.Validate(Request() with { Schema = 0 }), Codes.SchemaUnsupported, "schema");
        AssertRefused(UpdateProtocol.Validate(Request() with { Schema = 1 }), Codes.SchemaUnsupported, "schema");   // an app of protocol 1 (PostgreSQL)
        AssertRefused(UpdateProtocol.Validate(Request() with { Action = "rollback" }), Codes.Invalid, "action");
        AssertRefused(UpdateProtocol.Validate(Request() with { Action = "Update" }), Codes.Invalid, "action");
        AssertRefused(UpdateProtocol.Validate(Request() with { TargetChannel = "dev" }), Codes.Invalid, "targetChannel");
        AssertRefused(UpdateProtocol.Validate(Request() with { TargetChannel = "Nightly" }), Codes.Invalid, "targetChannel");
        AssertRefused(UpdateProtocol.Validate(Request() with { TargetChannel = "latest" }), Codes.Invalid, "targetChannel");
        AssertRefused(UpdateProtocol.Validate(Request() with { TargetVersion = Request().FromVersion }), Codes.Invalid, "targetVersion");   // an update to itself
        AssertRefused(UpdateProtocol.Validate(Request() with { RequestedAt = DateTime.SpecifyKind(T0, DateTimeKind.Unspecified) }), Codes.Invalid, "requestedAt");
        AssertRefused(UpdateProtocol.Validate(Request() with { RequestedAt = DateTime.SpecifyKind(T0, DateTimeKind.Local) }), Codes.Invalid, "requestedAt");
        AssertRefused(UpdateProtocol.Validate(Request() with { RequestedBy = null! }), Codes.Missing, "requestedBy");
    }

    [Theory]
    [InlineData("3F0C9A52-6C0E-4A4E-9D55-7A1D2B9C0E11")]    // upper case
    [InlineData("3f0c9a52-6c0e-1a4e-9d55-7a1d2b9c0e11")]    // version 1
    [InlineData("3f0c9a52-6c0e-4a4e-7d55-7a1d2b9c0e11")]    // not an RFC variant
    [InlineData("3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e1")]     // too short
    [InlineData("3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e111")]   // too long
    [InlineData("3f0c9a526c0e4a4e9d557a1d2b9c0e11")]        // no dashes
    [InlineData("{3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11}")]
    [InlineData("3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\n")]
    [InlineData("../3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11")]
    [InlineData("3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e1g")]
    [InlineData("")]
    public void The_request_id_must_be_a_lower_case_uuid_v4(string id)
    {
        AssertRefused(UpdateProtocol.Validate(Request() with { Id = id }), Codes.Invalid, "id");
        Assert.False(UpdateProtocol.IsRequestId(id));
    }

    [Fact]
    public void A_new_request_id_is_a_valid_one_and_never_repeats()
    {
        var ids = Enumerable.Range(0, 50).Select(_ => UpdateProtocol.NewRequestId()).ToList();
        Assert.All(ids, id => Assert.True(UpdateProtocol.IsRequestId(id), id));
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Theory]
    [InlineData("v2026.12.3/../x")]
    [InlineData("../v2026.12.3")]
    [InlineData("v2026.12.3;rm -rf /")]
    [InlineData("v2026.12.3 && id")]
    [InlineData("v2026.12.3$(id)")]
    [InlineData("v2026.12.3`id`")]
    [InlineData("v2026.12.3|cat")]
    [InlineData("v2026.12.3\n")]
    [InlineData("v2026.12.3 ")]
    [InlineData("v2026.12.3\0")]
    [InlineData("v2026.12.12.0.88-nightly")]                // the tag, not the version
    [InlineData("2026.12.3")]
    [InlineData("latest")]
    [InlineData("v2026.13.3")]
    [InlineData("v2026.12.03")]
    [InlineData("v2026.12.3.4")]
    [InlineData("v２０２６.12.3")]
    [InlineData("")]
    public void Versions_with_path_or_shell_characters_or_any_other_shape_are_refused(string version)
    {
        AssertRefused(UpdateProtocol.Validate(Request() with { FromVersion = version }), Codes.Invalid, "fromVersion");
        AssertRefused(UpdateProtocol.Validate(Request() with { TargetVersion = version, TargetChannel = "release" }), Codes.Invalid, "targetVersion");
        AssertRefused(UpdateProtocol.Validate(Request() with { TargetVersion = version, TargetChannel = "nightly" }), Codes.Invalid, "targetVersion");
    }

    [Fact]
    public void Missing_versions_are_refused()
    {
        AssertRefused(UpdateProtocol.Validate(Request() with { FromVersion = null! }), Codes.Invalid, "fromVersion");
        AssertRefused(UpdateProtocol.Validate(Request() with { TargetVersion = null! }), Codes.Invalid, "targetVersion");
        AssertRefused(UpdateProtocol.Validate(Request() with { Id = null! }), Codes.Invalid, "id");
    }

    [Fact]
    public void The_user_name_is_one_to_64_characters_of_plain_text()
    {
        Assert.Null(UpdateProtocol.Validate(Request() with { RequestedBy = new UpdateRequester(1, new string('n', 64)) }));
        Assert.Null(UpdateProtocol.Validate(Request() with { RequestedBy = new UpdateRequester(1, "Zoë Müller 管理者") }));
        Assert.Null(UpdateProtocol.Validate(Request() with { RequestedBy = new UpdateRequester(1, "a😀b") }));
        Assert.Null(UpdateProtocol.Validate(Request() with { RequestedBy = new UpdateRequester(int.MaxValue, "x") }));

        foreach (var name in new[]
        {
            "", new string('n', 65), "a\nb", "a\rb", "a\tb", "a\0b", "a\u001bb", "a\u0085b",     // length, control characters
            "a\u202eb", "a\u200bb", "a\u2028b", "a\u2029b",                                       // bidi override, zero-width, line and paragraph separator
            "a\ud800b", "a\udc00b", "ab\ud83d",                                                    // unpaired surrogates
        })
            AssertRefused(UpdateProtocol.Validate(Request() with { RequestedBy = new UpdateRequester(1, name) }), Codes.Invalid, "requestedBy.userName");
        AssertRefused(UpdateProtocol.Validate(Request() with { RequestedBy = new UpdateRequester(1, null!) }), Codes.Invalid, "requestedBy.userName");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void The_user_id_is_a_positive_number(int userId)
    {
        AssertRefused(UpdateProtocol.Validate(Request() with { RequestedBy = new UpdateRequester(userId, "admin") }), Codes.Invalid, "requestedBy.userId");
    }

    [Fact]
    public void A_user_name_is_made_safe_before_it_is_written()
    {
        Assert.Equal("admin", UpdateProtocol.SanitizeUserName("admin"));
        Assert.Equal("a b", UpdateProtocol.SanitizeUserName("a\nb"));
        Assert.Equal("a b c", UpdateProtocol.SanitizeUserName("a\u202eb\u0000c"));
        Assert.Equal("Zoë 管理者", UpdateProtocol.SanitizeUserName("Zoë 管理者"));
        Assert.Equal("?", UpdateProtocol.SanitizeUserName(null));
        Assert.Equal("?", UpdateProtocol.SanitizeUserName(""));
        Assert.Equal("?", UpdateProtocol.SanitizeUserName("\n\n"));
        Assert.Equal("a b", UpdateProtocol.SanitizeUserName("a\ud800b"));

        var cut = UpdateProtocol.SanitizeUserName(new string('n', 100));
        Assert.Equal(64, cut.Length);
        // the cut never splits a surrogate pair
        var emoji = UpdateProtocol.SanitizeUserName(new string('x', 63) + "😀");
        Assert.Equal(new string('x', 63), emoji);
        Assert.Equal(64, UpdateProtocol.SanitizeUserName(string.Concat(Enumerable.Repeat("😀", 40))).Length);

        foreach (var raw in new[] { "a\nb", "a\u202eb", new string('n', 100), "\n", "a\ud800b", string.Concat(Enumerable.Repeat("😀", 40)) })
            Assert.Null(UpdateProtocol.Validate(Request() with { RequestedBy = new UpdateRequester(1, UpdateProtocol.SanitizeUserName(raw)) }));
    }

    [Fact]
    public void A_request_that_would_not_be_accepted_is_not_written()
    {
        var error = Assert.Throws<ArgumentException>(() => UpdateProtocol.Serialize(Request() with { Id = "x" }));
        Assert.Contains("id", error.Message);
    }

    // ── reading hostile bytes ─────────────────────────────────

    [Fact]
    public void Layout_and_value_errors_are_found_in_the_bytes()
    {
        AssertRefused(Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, "\"schema\":2", "\"schema\":3"))), Codes.SchemaUnsupported, "schema");
        AssertRefused(Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, "\"action\":\"update\"", "\"action\":\"delete\""))), Codes.Invalid, "action");
        AssertRefused(Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, "\"targetVersion\":\"v2026.12.12.0.88\"", "\"targetVersion\":\"v2026.12.12.0.88/../../x\""))), Codes.Invalid, "targetVersion");
        AssertRefused(Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, "\"userName\":\"admin\"", "\"userName\":\"ad\\nmin\""))), Codes.Invalid, "requestedBy.userName");
    }

    [Theory]
    [InlineData("\"id\":\"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\"", "\"id\":\"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\",\"extra\":1", "extra")]
    [InlineData("\"action\":\"update\"", "\"action\":\"update\",\"command\":\"rm -rf /\"", "command")]
    [InlineData("\"userName\":\"admin\"", "\"userName\":\"admin\",\"role\":\"admin\"", "requestedBy.role")]
    [InlineData("\"schema\":2", "\"Schema\":2", "Schema")]                                       // names are case-sensitive
    [InlineData("\"targetChannel\":\"nightly\"", "\"targetchannel\":\"nightly\"", "targetchannel")]
    [InlineData("\"schema\":2", "\"sch$ema\":2", "sch?ema")]                                       // the name is made printable for the log
    public void Unknown_members_are_refused_and_never_ignored(string from, string to, string field)
    {
        AssertRefused(Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, from, to))), Codes.UnknownMember, field);
    }

    [Fact]
    public void A_very_long_member_name_is_cut_in_the_error()
    {
        var json = Mutate(RequestJson, "\"schema\":2", "\"" + new string('x', 500) + "\":1,\"schema\":2");
        var error = Refused(UpdateProtocol.ParseRequest(json));
        Assert.Equal(Codes.UnknownMember, error.Code);
        Assert.True(error.Field!.Length <= 48);
    }

    [Theory]
    [InlineData("\"action\":\"update\",", "", "action")]
    [InlineData(",\"requestedAt\":\"2026-12-01T14:05:09Z\"", "", "requestedAt")]
    [InlineData(",\"requestedBy\":{\"userId\":1,\"userName\":\"admin\"}", "", "requestedBy")]
    [InlineData("\"userId\":1,", "", "requestedBy.userId")]
    [InlineData("\"schema\":2,", "", "schema")]
    public void Missing_members_are_named(string from, string to, string field)
    {
        AssertRefused(Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, from, to))), Codes.Missing, field);
    }

    [Theory]
    [InlineData("\"action\":\"update\"", "\"action\":null", "action")]
    [InlineData("\"requestedBy\":{\"userId\":1,\"userName\":\"admin\"}", "\"requestedBy\":null", "requestedBy")]
    [InlineData("\"requestedBy\":{\"userId\":1,\"userName\":\"admin\"}", "\"requestedBy\":[]", "requestedBy")]
    [InlineData("\"requestedBy\":{\"userId\":1,\"userName\":\"admin\"}", "\"requestedBy\":\"admin\"", "requestedBy")]
    [InlineData("\"userName\":\"admin\"", "\"userName\":null", "requestedBy.userName")]
    public void A_required_member_that_is_null_or_of_the_wrong_kind_is_invalid(string from, string to, string field)
    {
        AssertRefused(Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, from, to))), Codes.Invalid, field);
    }

    [Theory]
    [InlineData("\"schema\":2", "\"schema\":\"2\"")]
    [InlineData("\"schema\":2", "\"schema\":2.5")]
    [InlineData("\"schema\":2", "\"schema\":true")]
    [InlineData("\"schema\":2", "\"schema\":99999999999")]
    [InlineData("\"userId\":1", "\"userId\":\"1\"")]
    [InlineData("\"userId\":1", "\"userId\":1e400")]
    [InlineData("\"id\":\"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\"", "\"id\":42")]
    public void A_value_of_the_wrong_type_is_invalid(string from, string to)
    {
        Assert.Equal(Codes.Invalid, Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, from, to))).Code);
    }

    [Theory]
    [InlineData("2026-12-01T14:05:09Z", true)]
    [InlineData("2026-12-01T14:05:09.1Z", true)]
    [InlineData("2026-12-01T14:05:09.1234567Z", true)]
    [InlineData("2026-12-01T14:05:09+00:00", false)]        // an offset, even a zero one, is not UTC "Z"
    [InlineData("2026-12-01T16:05:09+02:00", false)]
    [InlineData("2026-12-01T14:05:09", false)]               // no zone
    [InlineData("2026-12-01T14:05:09z", false)]
    [InlineData("2026-12-01 14:05:09Z", false)]
    [InlineData("2026-12-01", false)]
    [InlineData("20261201T140509Z", false)]
    [InlineData("2026-13-01T14:05:09Z", false)]              // month 13
    [InlineData("2026-12-32T14:05:09Z", false)]
    [InlineData("2026-12-01T25:05:09Z", false)]
    [InlineData("2026-12-01T14:05:60Z", false)]
    [InlineData("2026-02-30T14:05:09Z", false)]
    [InlineData("2026-12-01T14:05:09.12345678Z", false)]     // eight fraction digits
    [InlineData("2026-12-01T14:05:09Z ", false)]
    [InlineData("tomorrow", false)]
    [InlineData("", false)]
    public void Time_stamps_are_ISO_8601_in_UTC_with_a_Z_or_refused(string stamp, bool valid)
    {
        var result = UpdateProtocol.ParseRequest(Mutate(RequestJson, "2026-12-01T14:05:09Z", stamp));
        Assert.Equal(valid, result.IsValid);
        if (valid) Assert.Equal(DateTimeKind.Utc, result.Value!.RequestedAt.Kind);
        else Assert.Equal(Codes.Invalid, result.Error!.Code);
    }

    [Fact]
    public void A_time_stamp_that_is_not_a_string_is_refused()
    {
        Assert.Equal(Codes.Invalid, Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, "\"requestedAt\":\"2026-12-01T14:05:09Z\"", "\"requestedAt\":1764597909"))).Code);
    }

    [Fact]
    public void Times_are_written_in_whole_seconds_with_a_Z_whatever_the_kind_of_the_input()
    {
        var withFraction = Request() with { RequestedAt = T0.AddTicks(1234567) };
        Assert.Contains("\"requestedAt\":\"2026-12-01T14:05:09Z\"", Encoding.UTF8.GetString(UpdateProtocol.Serialize(withFraction)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    [InlineData("{}")]
    public void Bytes_that_are_no_request_are_refused(string text)
    {
        var result = UpdateProtocol.ParseRequest(text);
        Assert.False(result.IsValid);
        Assert.Null(result.Value);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void Empty_input_and_broken_json_have_their_own_codes()
    {
        Assert.Equal(Codes.Empty, Refused(UpdateProtocol.ParseRequest("")).Code);
        Assert.Equal(Codes.Empty, Refused(UpdateProtocol.ParseRequest((string?)null)).Code);
        Assert.Equal(Codes.Empty, Refused(UpdateProtocol.ParseRequest(ReadOnlySpan<byte>.Empty)).Code);
        Assert.Equal(Codes.NotJson, Refused(UpdateProtocol.ParseRequest("{")).Code);
        Assert.Equal(Codes.NotJson, Refused(UpdateProtocol.ParseRequest("not json")).Code);
        Assert.Equal(Codes.Invalid, Refused(UpdateProtocol.ParseRequest("[]")).Code);
        Assert.Equal(Codes.Missing, Refused(UpdateProtocol.ParseRequest("{}")).Code);
    }

    [Fact]
    public void Bytes_that_are_not_UTF8_are_refused()
    {
        Assert.Equal(Codes.NotJson, Refused(UpdateProtocol.ParseRequest(new byte[] { 0x7B, 0xFF, 0xFE, 0x7D })).Code);
    }

    [Fact]
    public void Comments_trailing_commas_and_duplicate_members_are_refused()
    {
        Assert.Equal(Codes.NotJson, Refused(UpdateProtocol.ParseRequest(RequestJson.Replace("{\"schema\"", "/* x */{\"schema\""))).Code);
        Assert.Equal(Codes.NotJson, Refused(UpdateProtocol.ParseRequest(RequestJson.Replace("\"nightly\",", "\"nightly\",//x\n"))).Code);
        Assert.Equal(Codes.NotJson, Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, "\"userName\":\"admin\"}", "\"userName\":\"admin\",}"))).Code);
        // the second "action" would silently win in a plain reader
        Assert.Equal(Codes.NotJson, Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, "\"action\":\"update\"", "\"action\":\"update\",\"action\":\"rollback\""))).Code);
    }

    [Fact]
    public void Deep_nesting_is_refused()
    {
        var nest = string.Concat(Enumerable.Repeat("{\"a\":", 30)) + "1" + new string('}', 30);
        Assert.Equal(Codes.NotJson, Refused(UpdateProtocol.ParseRequest(Mutate(RequestJson, "\"schema\":2", "\"x\":" + nest + ",\"schema\":2"))).Code);
    }

    [Fact]
    public void The_size_limit_is_checked_before_anything_is_parsed()
    {
        // 4096 bytes are fine (trailing blanks are valid JSON), one more is not
        var exactly = RequestJson + new string(' ', UpdateProtocol.MaxRequestBytes - Encoding.UTF8.GetByteCount(RequestJson));
        Assert.Equal(UpdateProtocol.MaxRequestBytes, Encoding.UTF8.GetByteCount(exactly));
        Assert.True(UpdateProtocol.ParseRequest(exactly).IsValid);
        Assert.True(UpdateProtocol.ParseRequest(Encoding.UTF8.GetBytes(exactly)).IsValid);

        Assert.Equal(Codes.TooLarge, Refused(UpdateProtocol.ParseRequest(exactly + " ")).Code);
        Assert.Equal(Codes.TooLarge, Refused(UpdateProtocol.ParseRequest(Encoding.UTF8.GetBytes(exactly + " "))).Code);
        Assert.Equal(Codes.TooLarge, Refused(UpdateProtocol.ParseRequest(new string('x', 10_000_000))).Code);
        Assert.Equal(Codes.TooLarge, Refused(UpdateProtocol.ParseRequest(new byte[UpdateProtocol.MaxRequestBytes + 1])).Code);
    }

    [Fact]
    public void A_text_below_the_limit_in_characters_but_above_it_in_bytes_is_refused()
    {
        // 2000 two-byte characters in a name field: under 4096 characters in all, over 4096 bytes
        var name = new string('é', 2100);
        var json = Mutate(RequestJson, "\"userName\":\"admin\"", "\"userName\":\"" + name + "\"");
        Assert.True(json.Length < UpdateProtocol.MaxRequestBytes + 10);
        Assert.True(Encoding.UTF8.GetByteCount(json) > UpdateProtocol.MaxRequestBytes);
        Assert.Equal(Codes.TooLarge, Refused(UpdateProtocol.ParseRequest(json)).Code);
    }

    // ── freshness and replay window ───────────────────────────

    [Theory]
    [InlineData(0, null)]
    [InlineData(9 * 60 + 59, null)]
    [InlineData(10 * 60, null)]                       // exactly ten minutes is still accepted
    [InlineData(10 * 60 + 1, Codes.Expired)]
    [InlineData(3600, Codes.Expired)]
    [InlineData(-119, null)]                          // up to two minutes ahead
    [InlineData(-120, null)]
    [InlineData(-121, Codes.Future)]
    [InlineData(-86400, Codes.Future)]
    public void A_request_must_be_at_most_ten_minutes_old_and_two_minutes_ahead(int ageSeconds, string? expected)
    {
        var request = Request() with { RequestedAt = T0 };
        var now = T0.AddSeconds(ageSeconds);
        var error = UpdateProtocol.CheckFreshness(request, now);
        if (expected is null) Assert.Null(error);
        else AssertRefused(error, expected, "requestedAt");
    }

    // ── the status ────────────────────────────────────────────

    [Fact]
    public void Status_files_round_trip_in_every_state()
    {
        foreach (var status in new[] { Idle(), Running(), Succeeded(), RolledBack() })
        {
            var bytes = UpdateProtocol.Serialize(status);
            Assert.True(bytes.Length <= UpdateProtocol.MaxStatusBytes);
            var result = UpdateProtocol.ParseStatus(bytes);
            Assert.True(result.IsValid, $"{status.State}: {result.Error}");
            var read = result.Value!;
            Assert.Equal(status.State, read.State);
            Assert.Equal(status.RunId, read.RunId);
            Assert.Equal(status.Step, read.Step);
            Assert.Equal(status.StepIndex, read.StepIndex);
            Assert.Equal(status.StepCount, read.StepCount);
            Assert.Equal(status.Progress, read.Progress);
            Assert.Equal(status.Steps, read.Steps);
            Assert.Equal(status.FromVersion, read.FromVersion);
            Assert.Equal(status.TargetVersion, read.TargetVersion);
            Assert.Equal(status.TargetDigest, read.TargetDigest);
            Assert.Equal(status.ImageId, read.ImageId);
            Assert.Equal(status.AppOffline, read.AppOffline);
            Assert.Equal(status.MigrationsRan, read.MigrationsRan);
            Assert.Equal(status.DatabaseRestored, read.DatabaseRestored);
            Assert.Equal(status.BackupFile, read.BackupFile);
            Assert.Equal(status.StartedAt, read.StartedAt);
            Assert.Equal(status.UpdatedAt, read.UpdatedAt);
            Assert.Equal(status.FinishedAt, read.FinishedAt);
            Assert.Equal(status.Error?.Code, read.Error?.Code);
            Assert.Equal(status.Error?.Params, read.Error?.Params);
            Assert.Equal(status.Error?.Detail, read.Error?.Detail);
            Assert.Equal(status.Error?.LogFile, read.Error?.LogFile);
        }
    }

    [Fact]
    public void Status_members_have_the_camel_case_names_of_the_contract()
    {
        var json = Encoding.UTF8.GetString(UpdateProtocol.Serialize(RolledBack()));
        foreach (var member in new[]
        {
            "schema", "runId", "state", "step", "stepIndex", "stepCount", "progress", "steps", "fromVersion", "targetVersion", "targetDigest",
            "imageId", "appOffline", "migrationsRan", "databaseRestored", "backupFile", "startedAt", "updatedAt", "finishedAt", "error",
            "code", "params", "detail", "logFile", "startedAt", "endedAt",
        })
            Assert.Contains($"\"{member}\":", json);
        Assert.Contains("\"state\":\"rolled_back\"", json);
        Assert.Contains("\"updatedAt\":\"2026-12-01T14:06:09Z\"", json);
        Assert.DoesNotContain("null", json);        // nulls are left out
    }

    [Fact]
    public void An_idle_status_is_small_and_has_no_run()
    {
        var json = Encoding.UTF8.GetString(UpdateProtocol.Serialize(Idle()));
        Assert.DoesNotContain("runId", json);
        Assert.True(UpdateProtocol.ParseStatus(json).IsValid);
    }

    [Fact]
    public void The_status_rules_per_state()
    {
        Assert.Null(UpdateProtocol.Validate(Running()));
        Assert.Null(UpdateProtocol.Validate(Succeeded()));
        Assert.Null(UpdateProtocol.Validate(RolledBack()));

        // not a state of the file ("queued" is only ever reported by the app)
        AssertRefused(UpdateProtocol.Validate(Running() with { State = "queued" }), Codes.Invalid, "state");
        AssertRefused(UpdateProtocol.Validate(Running() with { State = "Running" }), Codes.Invalid, "state");
        AssertRefused(UpdateProtocol.Validate(Running() with { State = "" }), Codes.Invalid, "state");
        AssertRefused(UpdateProtocol.Validate(Running() with { State = null! }), Codes.Invalid, "state");

        // a run has an id; only idle may go without
        AssertRefused(UpdateProtocol.Validate(Running() with { RunId = null }), Codes.Missing, "runId");
        AssertRefused(UpdateProtocol.Validate(Running() with { RunId = "not-a-uuid" }), Codes.Invalid, "runId");
        Assert.Null(UpdateProtocol.Validate(Idle()));

        // running: no end time, no error; versions and start time present
        AssertRefused(UpdateProtocol.Validate(Running() with { FinishedAt = T0 }), Codes.Invalid, "finishedAt");
        AssertRefused(UpdateProtocol.Validate(Running() with { Error = RolledBack().Error }), Codes.Invalid, "error");
        AssertRefused(UpdateProtocol.Validate(Running() with { FromVersion = null }), Codes.Missing, "fromVersion");
        AssertRefused(UpdateProtocol.Validate(Running() with { TargetVersion = null }), Codes.Missing, "targetVersion");
        AssertRefused(UpdateProtocol.Validate(Running() with { StartedAt = null }), Codes.Missing, "startedAt");

        // succeeded: an end time, no error
        AssertRefused(UpdateProtocol.Validate(Succeeded() with { FinishedAt = null }), Codes.Missing, "finishedAt");
        AssertRefused(UpdateProtocol.Validate(Succeeded() with { Error = RolledBack().Error }), Codes.Invalid, "error");

        // every state that stopped on a problem: an end time and an error
        foreach (var state in new[] { "refused", "failed", "rolled_back", "rollback_failed", "interrupted" })
        {
            var ok = RolledBack() with { State = state };
            Assert.Null(UpdateProtocol.Validate(ok));
            AssertRefused(UpdateProtocol.Validate(ok with { Error = null }), Codes.Missing, "error");
            AssertRefused(UpdateProtocol.Validate(ok with { FinishedAt = null }), Codes.Missing, "finishedAt");
        }
    }

    [Fact]
    public void Steps_progress_and_counters_are_bounded()
    {
        AssertRefused(UpdateProtocol.Validate(Running() with { Schema = 3 }), Codes.SchemaUnsupported, "schema");
        AssertRefused(UpdateProtocol.Validate(Running() with { Step = "format_disk" }), Codes.Invalid, "step");
        AssertRefused(UpdateProtocol.Validate(Running() with { Step = "../x" }), Codes.Invalid, "step");
        AssertRefused(UpdateProtocol.Validate(Running() with { Progress = 101 }), Codes.Invalid, "progress");
        AssertRefused(UpdateProtocol.Validate(Running() with { Progress = -1 }), Codes.Invalid, "progress");
        AssertRefused(UpdateProtocol.Validate(Running() with { StepCount = 25 }), Codes.Invalid, "stepCount");
        AssertRefused(UpdateProtocol.Validate(Running() with { StepCount = -1 }), Codes.Invalid, "stepCount");
        AssertRefused(UpdateProtocol.Validate(Running() with { StepIndex = 10 }), Codes.Invalid, "stepIndex");
        AssertRefused(UpdateProtocol.Validate(Running() with { StepIndex = -1 }), Codes.Invalid, "stepIndex");
        Assert.Null(UpdateProtocol.Validate(Running() with { Progress = 0, StepIndex = 0 }));
        Assert.Null(UpdateProtocol.Validate(Running() with { Progress = 100, StepIndex = 9 }));

        AssertRefused(UpdateProtocol.Validate(Running() with { Steps = null! }), Codes.Missing, "steps");
        AssertRefused(UpdateProtocol.Validate(Running() with { Steps = [new UpdateStepStatus("unknown", "done", null, null)] }), Codes.Invalid, "steps[0].id");
        AssertRefused(UpdateProtocol.Validate(Running() with { Steps = [new UpdateStepStatus("pull", "done", null, null), new UpdateStepStatus("pull", "done", null, null)] }), Codes.Invalid, "steps[1].id");
        AssertRefused(UpdateProtocol.Validate(Running() with { Steps = [new UpdateStepStatus("pull", "finished", null, null)] }), Codes.Invalid, "steps[0].state");
        AssertRefused(UpdateProtocol.Validate(Running() with { Steps = [new UpdateStepStatus("pull", "done", DateTime.SpecifyKind(T0, DateTimeKind.Unspecified), null)] }), Codes.Invalid, "steps[0].startedAt");

        var forwardSteps = UpdateProtocol.StepIds.Forward.Select(s => new UpdateStepStatus(s.Id, "done", null, null)).ToList();
        Assert.Null(UpdateProtocol.Validate(Running() with { Steps = forwardSteps }));
        var rollbackSteps = forwardSteps.Concat(new[] { "rollback_image", "rollback_database", "rollback_health" }.Select(id => new UpdateStepStatus(id, "pending", null, null))).ToList();
        Assert.Null(UpdateProtocol.Validate(Running() with { Steps = rollbackSteps }));
    }

    [Fact]
    public void Forward_steps_weigh_one_hundred_in_total_and_all_step_ids_are_known()
    {
        Assert.Equal(100, UpdateProtocol.StepIds.Forward.Sum(s => s.Weight));
        Assert.Equal(9, UpdateProtocol.StepIds.Forward.Count);
        Assert.Equal(
            new[] { "preflight", "fetch_list", "pull", "stop_app", "backup", "backup_verify", "start_app", "health", "cleanup" },
            UpdateProtocol.StepIds.Forward.Select(s => s.Id).ToArray());
        Assert.Equal(new[] { 5, 5, 30, 5, 15, 15, 10, 10, 5 }, UpdateProtocol.StepIds.Forward.Select(s => s.Weight).ToArray());
    }

    [Theory]
    [InlineData("sha256:")]
    [InlineData("sha256:ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789")]   // upper case
    [InlineData("sha1:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa1")]   // 65 digits
    [InlineData("sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]    // 63 digits
    [InlineData("ghcr.io/sushiflux/klarix@sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\n")]
    [InlineData("")]
    public void Digests_and_image_ids_are_sha256_in_lower_case_hex(string digest)
    {
        AssertRefused(UpdateProtocol.Validate(Running() with { TargetDigest = digest }), Codes.Invalid, "targetDigest");
        AssertRefused(UpdateProtocol.Validate(Running() with { ImageId = digest }), Codes.Invalid, "imageId");
    }

    [Theory]
    [InlineData("../klarix.dump")]
    [InlineData("/etc/passwd")]
    [InlineData("backups/klarix.dump")]
    [InlineData("backups\\klarix.dump")]
    [InlineData("C:klarix.dump")]
    [InlineData(".hidden")]
    [InlineData("..")]
    [InlineData("a..b.dump")]
    [InlineData("a b.dump")]
    [InlineData("a;b.dump")]
    [InlineData("a$(id).dump")]
    [InlineData("a`id`.dump")]
    [InlineData("a|b.dump")]
    [InlineData("a\n.dump")]
    [InlineData("a\0.dump")]
    [InlineData("é.dump")]
    [InlineData("")]
    public void File_names_in_the_status_are_names_not_paths(string name)
    {
        AssertRefused(UpdateProtocol.Validate(Running() with { BackupFile = name }), Codes.Invalid, "backupFile");
        AssertRefused(UpdateProtocol.Validate(RolledBack() with { Error = RolledBack().Error! with { LogFile = name } }), Codes.Invalid, "error.logFile");
    }

    [Fact]
    public void A_file_name_is_at_most_200_characters()
    {
        Assert.Null(UpdateProtocol.Validate(Running() with { BackupFile = new string('a', 200) }));
        AssertRefused(UpdateProtocol.Validate(Running() with { BackupFile = new string('a', 201) }), Codes.Invalid, "backupFile");
    }

    [Theory]
    [InlineData("health_timeout")]                  // no "updater." prefix
    [InlineData("update.health_timeout")]
    [InlineData("updater.")]
    [InlineData("updater.Health")]
    [InlineData("updater.health timeout")]
    [InlineData("updater.health-timeout")]
    [InlineData("updater.1x")]
    [InlineData("updater.health_timeout\n")]
    [InlineData("updater.health_timeout; rm")]
    [InlineData("updater.a.b")]
    [InlineData("")]
    public void Error_codes_have_the_shape_updater_dot_name(string code)
    {
        AssertRefused(UpdateProtocol.Validate(RolledBack() with { Error = RolledBack().Error! with { Code = code } }), Codes.Invalid, "error.code");
    }

    [Fact]
    public void Every_code_of_the_contract_is_accepted_and_the_list_is_complete()
    {
        var all = UpdateProtocol.UpdaterErrorCodes.All;
        Assert.Equal(31, all.Count);
        Assert.Equal(all.Count, all.Distinct().Count());
        foreach (var code in all)
            Assert.Null(UpdateProtocol.Validate(RolledBack() with { Error = RolledBack().Error! with { Code = code, Params = null } }));
        Assert.Contains("updater.health_timeout", all);
        Assert.Contains("updater.rollback_failed", all);
        Assert.Contains("updater.mounts_differ", all);
        Assert.Contains("updater.disk_unmeasurable", all);
        Assert.Contains("updater.recovery_skipped", all);
    }

    [Theory]
    [InlineData("updater.disk_space", new[] { "150", "100", "backups" }, true)]
    [InlineData("updater.disk_space", new[] { "150", "100", "database_volume" }, true)]   // written by updaters of protocol 1
    [InlineData("updater.disk_space", new[] { "150", "100", "data_volume" }, true)]
    [InlineData("updater.disk_space", new[] { "150", "100" }, true)]                // an updater from before the location existed
    [InlineData("updater.disk_space", new[] { "150", "100", "elsewhere" }, false)]
    [InlineData("updater.disk_space", new[] { "150", "100", "" }, false)]
    [InlineData("updater.disk_space", new[] { "150", "100", "Backups" }, false)]
    [InlineData("updater.disk_unmeasurable", new[] { "backups" }, true)]
    [InlineData("updater.disk_unmeasurable", new[] { "database_volume" }, true)]
    [InlineData("updater.disk_unmeasurable", new[] { "data_volume" }, true)]
    [InlineData("updater.disk_unmeasurable", new[] { "Data_volume" }, false)]
    [InlineData("updater.disk_unmeasurable", new string[0], true)]
    [InlineData("updater.disk_unmeasurable", new[] { "elsewhere" }, false)]
    [InlineData("updater.pull_failed", new[] { "x", "y", "elsewhere" }, true)]      // the rule belongs to the two disk codes only
    public void The_location_of_a_disk_error_is_one_of_the_known_places(string code, string[] ps, bool valid)
    {
        var result = UpdateProtocol.Validate(RolledBack() with { Error = RolledBack().Error! with { Code = code, Params = ps } });

        if (valid) Assert.Null(result);
        else AssertRefused(result, Codes.Invalid, code == "updater.disk_space" ? "error.params[2]" : "error.params[0]");
    }

    [Fact]
    public void A_disk_error_with_a_location_survives_writing_and_reading()
    {
        var status = RolledBack() with { Error = new UpdateRunError("updater.disk_unmeasurable", ["database_volume"], "df failed", null) };

        var read = UpdateProtocol.ParseStatus(UpdateProtocol.Serialize(status));

        Assert.True(read.IsValid);
        Assert.Equal(["database_volume"], read.Value!.Error!.Params);
    }

    [Fact]
    public void Error_params_and_detail_are_limited_plain_text()
    {
        UpdateRunStatus With(UpdateRunError error) => RolledBack() with { Error = error };
        var code = "updater.health_timeout";

        Assert.Null(UpdateProtocol.Validate(With(new UpdateRunError(code, null, null, null))));
        Assert.Null(UpdateProtocol.Validate(With(new UpdateRunError(code, Enumerable.Repeat("x", 8).ToList(), null, null))));
        Assert.Null(UpdateProtocol.Validate(With(new UpdateRunError(code, [new string('x', 200)], null, null))));
        AssertRefused(UpdateProtocol.Validate(With(new UpdateRunError(code, Enumerable.Repeat("x", 9).ToList(), null, null))), Codes.Invalid, "error.params");
        AssertRefused(UpdateProtocol.Validate(With(new UpdateRunError(code, [new string('x', 201)], null, null))), Codes.Invalid, "error.params[0]");
        AssertRefused(UpdateProtocol.Validate(With(new UpdateRunError(code, ["ok", "a\nb"], null, null))), Codes.Invalid, "error.params[1]");
        AssertRefused(UpdateProtocol.Validate(With(new UpdateRunError(code, [null!], null, null))), Codes.Invalid, "error.params[0]");
        AssertRefused(UpdateProtocol.Validate(With(new UpdateRunError(code, ["a\u202eb"], null, null))), Codes.Invalid, "error.params[0]");

        // the technical detail may have several lines and tabs, but not other control characters
        Assert.Null(UpdateProtocol.Validate(With(new UpdateRunError(code, null, new string('d', 8192), null))));
        Assert.Null(UpdateProtocol.Validate(With(new UpdateRunError(code, null, "line 1\r\nline 2\n\tindented", null))));
        AssertRefused(UpdateProtocol.Validate(With(new UpdateRunError(code, null, new string('d', 8193), null))), Codes.Invalid, "error.detail");
        AssertRefused(UpdateProtocol.Validate(With(new UpdateRunError(code, null, "a\u001bb", null))), Codes.Invalid, "error.detail");
        AssertRefused(UpdateProtocol.Validate(With(new UpdateRunError(code, null, "a\u202eb", null))), Codes.Invalid, "error.detail");
    }

    [Fact]
    public void Status_layout_errors_are_found_in_nested_objects()
    {
        var json = Encoding.UTF8.GetString(UpdateProtocol.Serialize(RolledBack()));

        AssertRefused(Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"state\":\"rolled_back\"", "\"state\":\"rolled_back\",\"extra\":1"))), Codes.UnknownMember, "extra");
        AssertRefused(Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"id\":\"preflight\"", "\"id\":\"preflight\",\"cmd\":\"x\""))), Codes.UnknownMember, "steps[0].cmd");
        AssertRefused(Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"code\":\"updater.health_timeout\"", "\"code\":\"updater.health_timeout\",\"shell\":\"x\""))), Codes.UnknownMember, "error.shell");
        AssertRefused(Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"appOffline\":false,", ""))), Codes.Missing, "appOffline");
        AssertRefused(Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"steps\":[", "\"steps\":{\"a\":["))), Codes.NotJson);
        AssertRefused(Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"params\":[\"300\"]", "\"params\":\"300\""))), Codes.Invalid, "error.params");
        Assert.Equal(Codes.Invalid, Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"progress\":100", "\"progress\":\"100\""))).Code);
        // the optional time stamps are held to the same UTC rule as the required ones
        Assert.Equal(Codes.Invalid, Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"finishedAt\":\"2026-12-01T14:08:29Z\"", "\"finishedAt\":\"2026-12-01T14:08:29+01:00\""))).Code);
        Assert.Equal(Codes.Invalid, Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"startedAt\":\"2026-12-01T14:05:09Z\",\"updatedAt\"", "\"startedAt\":\"2026-12-01T14:05:09\",\"updatedAt\""))).Code);
        Assert.Equal(Codes.Invalid, Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"endedAt\":\"2026-12-01T14:05:11Z\"", "\"endedAt\":\"yesterday\""))).Code);
        Assert.Equal(Codes.Invalid, Refused(UpdateProtocol.ParseStatus(Mutate(json, "\"updatedAt\":\"2026-12-01T14:06:09Z\"", "\"updatedAt\":\"2026-12-01T14:06:09+01:00\""))).Code);
    }

    [Fact]
    public void A_status_over_64_KB_is_refused_without_parsing_it()
    {
        var json = Encoding.UTF8.GetString(UpdateProtocol.Serialize(Running()));
        var padded = json + new string(' ', UpdateProtocol.MaxStatusBytes - Encoding.UTF8.GetByteCount(json));
        Assert.True(UpdateProtocol.ParseStatus(padded).IsValid);
        Assert.Equal(Codes.TooLarge, Refused(UpdateProtocol.ParseStatus(padded + " ")).Code);
        Assert.Equal(Codes.TooLarge, Refused(UpdateProtocol.ParseStatus(Encoding.UTF8.GetBytes(padded + " "))).Code);
    }

    [Fact]
    public void A_status_the_updater_could_not_have_written_is_not_written_by_it_either()
    {
        Assert.Throws<ArgumentException>(() => UpdateProtocol.Serialize(Running() with { BackupFile = "../x" }));
        Assert.Throws<ArgumentException>(() => UpdateProtocol.Serialize(Succeeded() with { FinishedAt = null }));
    }

    // ── the heartbeat ─────────────────────────────────────────

    [Fact]
    public void A_heartbeat_round_trips_and_has_the_names_of_the_contract()
    {
        var bytes = UpdateProtocol.Serialize(Heartbeat());
        Assert.Equal(
            """{"schema":2,"protocol":2,"version":"v2026.12.12.0.88","heartbeatAt":"2026-12-01T14:05:09Z","dockerOk":true,"project":"klarix","service":"klarix","channelTag":"nightly","ready":true}""",
            Encoding.UTF8.GetString(bytes));
        var result = UpdateProtocol.ParseHeartbeat(bytes);
        Assert.True(result.IsValid, result.Error?.ToString());
        Assert.Equal(Heartbeat(), result.Value);

        var notReady = Heartbeat() with { Ready = false, DockerOk = false, NotReadyCode = "updater.docker_unreachable" };
        Assert.Equal(notReady, UpdateProtocol.ParseHeartbeat(UpdateProtocol.Serialize(notReady)).Value);
    }

    [Fact]
    public void The_heartbeat_of_the_plan_is_valid()
    {
        const string json =
            """{ "schema": 2, "protocol": 2, "version": "v2026.12.12.0.88", "heartbeatAt": "2026-12-01T14:05:09Z", "dockerOk": true, "project": "klarix", "service": "klarix", "channelTag": "nightly", "ready": true, "notReadyCode": null }""";
        Assert.True(UpdateProtocol.ParseHeartbeat(json).IsValid);
    }

    [Fact]
    public void Heartbeat_rules()
    {
        AssertRefused(UpdateProtocol.Validate(Heartbeat() with { Schema = 3 }), Codes.SchemaUnsupported, "schema");
        AssertRefused(UpdateProtocol.Validate(Heartbeat() with { Protocol = 3 }), Codes.ProtocolMismatch, "protocol");
        AssertRefused(UpdateProtocol.Validate(Heartbeat() with { Version = "v2026.12.12.0.88-nightly" }), Codes.Invalid, "version");
        AssertRefused(UpdateProtocol.Validate(Heartbeat() with { Version = "latest" }), Codes.Invalid, "version");
        AssertRefused(UpdateProtocol.Validate(Heartbeat() with { HeartbeatAt = DateTime.SpecifyKind(T0, DateTimeKind.Local) }), Codes.Invalid, "heartbeatAt");
        foreach (var channelTag in new[] { "stable", "Latest", "release", "2026.12.12.0.88", "", "latest\n" })
            AssertRefused(UpdateProtocol.Validate(Heartbeat() with { ChannelTag = channelTag }), Codes.Invalid, "channelTag");
        foreach (var tag in new[] { "latest", "beta", "nightly" })
            Assert.Null(UpdateProtocol.Validate(Heartbeat() with { ChannelTag = tag }));
        foreach (var name in new[] { "Klarix", "my project", "../x", "a/b", "-x", "_x", "x;y", "x$y", "", new string('a', 64), "é" })
        {
            AssertRefused(UpdateProtocol.Validate(Heartbeat() with { Project = name }), Codes.Invalid, "project");
            AssertRefused(UpdateProtocol.Validate(Heartbeat() with { Service = name }), Codes.Invalid, "service");
        }
        foreach (var name in new[] { "klarix", "klarix-prod", "my_project_2", "a", new string('a', 63) })
        {
            Assert.Null(UpdateProtocol.Validate(Heartbeat() with { Project = name }));
            Assert.Null(UpdateProtocol.Validate(Heartbeat() with { Service = name }));
        }
        AssertRefused(UpdateProtocol.Validate(Heartbeat() with { NotReadyCode = "docker_unreachable" }), Codes.Invalid, "notReadyCode");
        Assert.Null(UpdateProtocol.Validate(Heartbeat() with { Ready = false, NotReadyCode = "updater.docker_unreachable" }));
    }

    [Fact]
    public void A_heartbeat_of_another_protocol_is_recognised_even_when_its_layout_differs()
    {
        // a newer updater: another protocol, new members, a changed version format
        const string newer =
            """{"schema":3,"protocol":3,"version":"v2026.12.20.0.100","heartbeatAt":"2026-12-01T14:05:09Z","somethingNew":{"a":1},"ready":true}""";
        var result = UpdateProtocol.ParseHeartbeat(newer);
        AssertRefused(Refused(result), Codes.ProtocolMismatch, "protocol");

        var peek = UpdateProtocol.PeekHeartbeat(newer);
        Assert.NotNull(peek);
        Assert.Equal(3, peek!.Protocol);
        Assert.Equal("v2026.12.20.0.100", peek.Version);
        Assert.Equal(T0, peek.HeartbeatAt);
    }

    [Fact]
    public void Peeking_gives_nothing_for_bytes_that_are_no_heartbeat()
    {
        foreach (var text in new[] { "", "[]", "{}", "not json", "{\"protocol\":\"1\"}", "{\"protocol\":1.5}", "null", "{\"protocol\":99999999999}" })
            Assert.Null(UpdateProtocol.PeekHeartbeat(text));
        Assert.Null(UpdateProtocol.PeekHeartbeat(new byte[UpdateProtocol.MaxHeartbeatBytes + 1]));
        // version and time are only passed on when they look right
        var peek = UpdateProtocol.PeekHeartbeat("""{"protocol":1,"version":"../../x","heartbeatAt":"yesterday"}""");
        Assert.NotNull(peek);
        Assert.Null(peek!.Version);
        Assert.Null(peek.HeartbeatAt);
    }

    [Theory]
    [InlineData("\"ready\":true", "\"ready\":true,\"extra\":1", Codes.UnknownMember)]
    [InlineData("\"ready\":true", "\"ready\":\"yes\"", Codes.Invalid)]
    [InlineData("\"ready\":true", "\"ready\":null", Codes.Invalid)]
    [InlineData(",\"ready\":true", "", Codes.Missing)]
    [InlineData("\"service\":\"klarix\",", "", Codes.Missing)]
    [InlineData("\"dockerOk\":true", "\"dockerOk\":1", Codes.Invalid)]
    public void Heartbeat_layout_errors(string from, string to, string code)
    {
        var json = Encoding.UTF8.GetString(UpdateProtocol.Serialize(Heartbeat()));
        Assert.Equal(code, Refused(UpdateProtocol.ParseHeartbeat(Mutate(json, from, to))).Code);
    }

    [Fact]
    public void A_heartbeat_over_4_KB_is_refused()
    {
        var json = Encoding.UTF8.GetString(UpdateProtocol.Serialize(Heartbeat()));
        var padded = json + new string(' ', UpdateProtocol.MaxHeartbeatBytes - Encoding.UTF8.GetByteCount(json));
        Assert.True(UpdateProtocol.ParseHeartbeat(padded).IsValid);
        Assert.Equal(Codes.TooLarge, Refused(UpdateProtocol.ParseHeartbeat(padded + " ")).Code);
        Assert.Equal(Codes.Empty, Refused(UpdateProtocol.ParseHeartbeat("")).Code);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(30, true)]
    [InlineData(89, true)]
    [InlineData(90, false)]                // the limit itself is already stale
    [InlineData(91, false)]
    [InlineData(3600, false)]
    [InlineData(-60, true)]                // a clock a minute ahead is tolerated
    [InlineData(-120, true)]
    [InlineData(-121, false)]              // a time stamp from the future is not a sign of life
    [InlineData(-86400, false)]
    public void A_heartbeat_counts_as_present_for_90_seconds(int ageSeconds, bool fresh)
    {
        var now = T0.AddSeconds(ageSeconds);
        Assert.Equal(fresh, UpdateProtocol.IsFresh(T0, now));
        Assert.Equal(fresh, UpdateProtocol.IsFresh(Heartbeat(), now));
    }

    // ── shared options and independence ───────────────────────

    [Fact]
    public void The_shared_json_options_are_strict_and_fixed()
    {
        var o = UpdateProtocol.JsonOptions;
        Assert.True(o.IsReadOnly);
        Assert.Equal(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow, o.UnmappedMemberHandling);
        Assert.False(o.PropertyNameCaseInsensitive);
        Assert.False(o.AllowTrailingCommas);
        Assert.Equal(JsonCommentHandling.Disallow, o.ReadCommentHandling);
        Assert.False(o.AllowDuplicateProperties);
        Assert.Equal(System.Text.Json.Serialization.JsonNumberHandling.Strict, o.NumberHandling);
        Assert.Equal(System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull, o.DefaultIgnoreCondition);
        Assert.Equal(JsonNamingPolicy.CamelCase, o.PropertyNamingPolicy);
        Assert.Equal(8, o.MaxDepth);
        Assert.False(o.WriteIndented);
    }

    [Fact]
    public void The_shared_options_alone_also_refuse_what_the_readers_refuse()
    {
        // a program that uses the options directly (and not ParseRequest) gets the same strictness
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UpdateRequest>(Mutate(RequestJson, "\"schema\":2", "\"schema\":2,\"x\":1"), UpdateProtocol.JsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UpdateRequest>(Mutate(RequestJson, "\"schema\":2", "\"Schema\":2"), UpdateProtocol.JsonOptions));
        Assert.NotNull(JsonSerializer.Deserialize<UpdateRequest>(RequestJson, UpdateProtocol.JsonOptions));
    }

    // The two files are linked as source into the updater project, so they may only use the BCL and each other.
    [Theory]
    [InlineData("UpdateProtocol.cs")]
    [InlineData("ReleaseOffers.cs")]
    [InlineData("VersionId.cs")]
    public void The_shared_sources_use_only_the_base_class_library(string fileName)
    {
        var path = FindVersioningFile(fileName);
        if (path is null) return;     // the sources are not next to the test binaries (a packaged run): nothing to check

        var source = File.ReadAllText(path);
        var usings = System.Text.RegularExpressions.Regex.Matches(source, @"^using\s+(?:static\s+)?([\w.]+)\s*;", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).ToList();
        Assert.All(usings, u => Assert.True(u == "System" || u.StartsWith("System.", StringComparison.Ordinal), $"{fileName} uses {u}"));
        Assert.DoesNotContain("Microsoft.", source.Replace("Microsoft.NET", ""));
        Assert.DoesNotContain("Klarix.Api.Services", source);
        Assert.DoesNotContain("Klarix.Api.Data", source);
        Assert.DoesNotContain("Klarix.Api.Security", source);
        Assert.DoesNotContain("Klarix.Api.Localization", source);
        Assert.Contains("namespace Klarix.Api.Versioning;", source);
    }

    private static string? FindVersioningFile(string fileName)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "backend", "Versioning", fileName);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
