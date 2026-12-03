using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Klarix.Api.Versioning;

namespace Klarix.Updater.Run;

// The error codes of the updater. The updater writes code + params only; the app
// turns them into a sentence in the reader's language.
public static class Codes
{
    public const string RequestInvalid = "updater.request_invalid";
    public const string RequestReplayed = "updater.request_replayed";
    public const string RequestExpired = "updater.request_expired";
    public const string FromMismatch = "updater.from_mismatch";
    public const string TargetNotOffered = "updater.target_not_offered";
    public const string TargetOutdated = "updater.target_outdated";
    public const string Downgrade = "updater.downgrade";
    public const string ChannelMismatch = "updater.channel_mismatch";
    public const string ImagePinned = "updater.image_pinned";
    public const string ProjectMismatch = "updater.project_mismatch";
    public const string MountsDiffer = "updater.mounts_differ";
    public const string RebootPending = "updater.reboot_pending";
    public const string DockerUnreachable = "updater.docker_unreachable";
    public const string SourceFailed = "updater.source_failed";
    public const string PullFailed = "updater.pull_failed";
    public const string ImageUnverified = "updater.image_unverified";
    // The app's klarix.db or the folders around it cannot be reached (param: reason, e.g. data_file_missing). Protocol 1
    // also sent updater.pg_version and updater.db_privileges; protocol 2 has no database server, the app keeps their texts.
    public const string DbUnreachable = "updater.db_unreachable";
    public const string DiskSpace = "updater.disk_space";
    public const string DiskUnmeasurable = "updater.disk_unmeasurable";
    public const string BackupFailed = "updater.backup_failed";
    public const string BackupVerifyFailed = "updater.backup_verify_failed";
    public const string StartFailed = "updater.start_failed";
    public const string HealthTimeout = "updater.health_timeout";
    public const string VersionMismatch = "updater.version_mismatch";
    public const string RollbackFailed = "updater.rollback_failed";
    public const string Interrupted = "updater.interrupted";
    // The recovery left an interrupted run alone because the installation is no longer the one the run left behind
    // (param "installation_changed") or the new version ran unsupervised too long for a database swap ("stale_run").
    public const string RecoverySkipped = "updater.recovery_skipped";
    public const string Busy = "updater.busy";
    public const string NotResponding = "updater.not_responding";
}

// A step failed with a contract code. Params are short, language-neutral values (versions, image names,
// numbers, technical reason tokens such as "http_404"); Detail is technical text for the log and admins.
public sealed class StepFailure(string code, IReadOnlyList<string> parameters, string? detail = null)
    : Exception($"{code} [{string.Join(", ", parameters)}]")
{
    public string Code { get; } = code;
    public IReadOnlyList<string> Params { get; } = parameters.Select(Text.Param).ToList();
    public string? Detail { get; } = detail;

    public StepFailure(string code, params string[] parameters) : this(code, (IReadOnlyList<string>)parameters) { }

    public static StepFailure WithDetail(string code, string? detail, params string[] parameters) => new(code, parameters, detail);

    public UpdateRunError ToRunError(string? logFile, Func<string, string> scrub) =>
        new(Code, Params.Count == 0 ? null : Params.Select(p => Text.Param(scrub(p))).ToList(),
            Detail is null ? null : Text.Detail(scrub(Detail)), logFile);
}

// Turning arbitrary text (child output, exception messages) into what the protocol accepts.
public static class Text
{
    // A param: one line, plain characters, at most 200 characters.
    public static string Param(string? value)
    {
        var s = Plain(value ?? "", allowLineBreaks: false);
        return s.Length <= UpdateProtocol.MaxParamChars ? s : s[..UpdateProtocol.MaxParamChars];
    }

    // Detail: plain text with line breaks, at most 8 KB, the end kept (that is where tools put the cause).
    public static string Detail(string value)
    {
        var s = Plain(value, allowLineBreaks: true).Trim();
        const int max = UpdateProtocol.MaxErrorDetailChars;
        return s.Length <= max ? s : "…" + s[^(max - 1)..];
    }

    // One log line: no line breaks (a forged line in a log is a lie in the log).
    public static string Line(string value) => Plain(value, allowLineBreaks: false);

    // The last non-empty line of a tool's error output, for a param (e.g. the reason docker gives).
    public static string LastLine(string? output)
    {
        var line = (output ?? "").Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";
        return Param(line);
    }

    public static string Plain(string value, bool allowLineBreaks)
    {
        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                var rune = new Rune(c, value[i + 1]);
                sb.Append(IsSafe(rune) ? rune.ToString() : "?");
                i++;
                continue;
            }
            if (char.IsSurrogate(c)) { sb.Append('?'); continue; }
            if (c == '\r') continue;
            if (c is '\n' or '\t') { sb.Append(allowLineBreaks ? c : ' '); continue; }
            sb.Append(IsSafe(new Rune(c)) ? c : ' ');
        }
        return sb.ToString();
    }

    private static bool IsSafe(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);

    // "v2026.12.12.0.88" -> "2026.12.12.0.88" (image tags and file names carry versions without the "v").
    public static string Bare(string version) => version.StartsWith('v') ? version[1..] : version;

    public static string Mb(long bytes) => ((bytes + (1024 * 1024) - 1) / (1024 * 1024)).ToString(CultureInfo.InvariantCulture);

    public static string Num(long value) => value.ToString(CultureInfo.InvariantCulture);
}
