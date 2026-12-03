using System.Net;
using System.Text.Json;
using Klarix.Api.Data;
using Klarix.Api.Desktop;
using Klarix.Api.Hosting;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Versioning;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

// `Entries` are the changelog entries parsed from the release notes (newer than the installed version, newest
// first), so the update window can show what a skipped version brought without a second request.
public sealed record UpdateOfferDto(
    string Tag, string Version, string Display, string Channel,
    DateTime? PublishedAt, string Url, string? Notes, IReadOnlyList<WhatsNewEntryDto> Entries);

// The failure of the last check, written by the app (no raw exception text). Details carry the
// technical text and are only ever handed to administrators (the endpoints are admin-only).
public sealed record UpdateErrorDto(string Code, string Message, string ErrorId, string? Details);

public sealed record UpdateStatusDto(
    string Status,              // disabled | never | up_to_date | update_available | error
    string? DisabledReason,     // dev | not-installed (the Windows program, a copy that cannot update itself), only with status "disabled"
    string CurrentVersion,
    string CurrentDisplay,
    string CurrentChannel,
    string CheckChannel,        // channel whose builds are offered: release | beta | nightly (the Windows program: release | nightly)
    string CheckFrequency,      // start | daily | weekly | manual (the setting)
    bool Checking,              // a request to the release source is in flight right now
    DateTime? CheckedAt,
    bool UpdateAvailable,
    UpdateOfferDto? Latest,
    UpdateErrorDto? Error,
    string? ErrorSource,        // manual | automatic: who started the failed check, only with status "error"
    string Platform,            // unraid | docker | windows-desktop | other
    string? Command,            // the update command where one exists (Docker/Compose only; null on Unraid, where the platform owns the update)
    string Image,               // the container image without tag, e.g. ghcr.io/sushiflux/klarix
    string ImageTag,            // the tag the offered build belongs to: nightly | beta | latest
    UpdateInstallDto Install,   // the Windows program: mode "desktop"
    DesktopUpdateDto? Desktop = null);   // only in the Windows program: the state of the program's own download and install

// Update check, run on the server so every window shows the same state: reads the GitHub releases of
// the product repository, picks the best build the channel of this installation offers and compares it
// with the running one by the channel-aware order (ReleaseOffers). Successful results are cached; a
// failure is never cached (the next call tries again) but remembered for display with its error id.
// Dev builds never check. A manual check ("Nach Updates suchen") always works, whatever the frequency;
// the frequency only decides how often the server asks by itself. The result decides whether a notice is
// shown and what an install request may name; nothing is installed here.
public sealed class UpdateCheckService(
    IHttpClientFactory httpFactory,
    IDbContextFactory<AppDbContext> dbFactory,
    VersionService version,
    IConfiguration config,
    ILogger<UpdateCheckService> logger,
    UpdateRunLogService? runs = null,
    TimeProvider? timeProvider = null,
    EditionContext? edition = null,
    DesktopUpdateCoordinator? desktop = null)
{
    public const string ClientName = "github-releases";
    public const string DefaultRepository = ReleaseOffers.DefaultRepository;
    // Test harness only: lets the release source be a plain http address that is not loopback.
    public const string AllowHttpSourceVariable = "KLARIX_UPDATE_SOURCE_ALLOW_HTTP";
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private const int MaxNotesChars = 20_000;
    public static readonly TimeSpan CacheTtl = TimeSpan.FromHours(6);
    private static readonly TimeSpan MinGap   = TimeSpan.FromSeconds(10);
    // After a failed automatic check the next one waits at least this long (the background service wakes hourly).
    private static readonly TimeSpan AutoRetryGap = TimeSpan.FromMinutes(30);

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastAttemptAt = DateTime.MinValue;
    private DateTime? _okAt;
    private UpdateOfferDto? _latest;
    private bool _updateAvailable;
    private RememberedFailure? _error;
    private DateTime? _errorAt;
    private volatile bool _checking;

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // The failure of the last check as the service keeps it: the message in every language, written
    // in the language of the request when the status is built.
    private sealed record RememberedFailure(string Code, Msg Message, string ErrorId, string? Details, bool Automatic);

    private string Repository => ReleaseOffers.ResolveRepository(config["UPDATE_REPOSITORY"]);

    // Kept as forwarders: the rules live in ReleaseOffers (shared with the updater), these names are used by tests and callers.
    public static string ResolveRepository(string? configured) => ReleaseOffers.ResolveRepository(configured);
    public static string ImageOf(string repository) => ReleaseOffers.ImageOf(repository);
    public static string ImageTagOf(BuildChannel channel) => ReleaseOffers.ImageTagOf(channel);

    // ── Settings (admin settings in the database) ─────────────

    public async Task<string> ReadFrequencyAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var values = await db.SystemSettings
            .Where(s => s.Key == AppSettingsService.Keys.UpdateCheckFrequency || s.Key == AppSettingsService.Keys.LegacyUpdateCheckEnabled)
            .ToDictionaryAsync(s => s.Key, s => s.Value);
        return AppSettingsService.ResolveUpdateCheckFrequency(
            values.GetValueOrDefault(AppSettingsService.Keys.UpdateCheckFrequency),
            values.GetValueOrDefault(AppSettingsService.Keys.LegacyUpdateCheckEnabled));
    }

    // The channel is no setting: a build follows its own channel (a dev build follows releases). It is fixed by
    // the installation (the image tag), so the UI shows it read only. The Windows program follows the channel it was
    // installed from, which is not always the one of the running build.
    private BuildChannel OfferChannel => desktop?.OfferChannel ?? ReleaseOffers.OfferChannelOf(version.Channel);

    private bool IsDesktop => edition?.IsDesktop == true;

    // No request to the release source and no offer: a development build, or a copy of the program that cannot update itself.
    private bool Disabled => version.IsDev || desktop?.Unsupported == true;

    private string? DisabledReason => version.IsDev ? "dev" : desktop?.UnsupportedReason;

    // ── Public API ────────────────────────────────────────────

    public async Task<UpdateStatusDto> GetStatusAsync(UiLanguage language = UiLanguages.Default) =>
        await BuildStatusAsync(await ReadFrequencyAsync(), language);

    // force = manual "Nach Updates suchen": ignores the frequency and the cache. Without force a fresh cached result is reused.
    public async Task<UpdateStatusDto> CheckAsync(bool force, UiLanguage language = UiLanguages.Default)
    {
        var frequency = await ReadFrequencyAsync();
        // A package that downloads is not disturbed by a check; the page just gets the state.
        if (!Disabled && desktop?.BlocksChecks != true) await RunCheckAsync(force, automatic: !force);
        return await BuildStatusAsync(frequency, language);
    }

    // The background service: asks the release source when the frequency says it is time. `atStart` is the
    // check 30 s after the server started (every frequency but "manual" does it, so the notice is right after a restart).
    // The Windows program: `atStart` is the check after the window showed (DesktopUpdateCoordinator.WindowShown), and nothing
    // runs before that or while a package downloads or installs.
    public async Task AutoCheckAsync(bool atStart)
    {
        if (Disabled) return;
        if (desktop is not null && (desktop.BlocksChecks || (!atStart && !desktop.WindowWasShown))) return;
        var frequency = await ReadFrequencyAsync();
        if (frequency == AppSettingsService.FrequencyManual) return;
        if (!atStart && !IsDue(frequency, _okAt, _lastAttemptAt, Now, desktop?.NeedsDownloadRetry == true)) return;
        await RunCheckAsync(force: true, automatic: true);
    }

    // When the next automatic check is due: `start` every 12 hours, `daily` every 24, `weekly` every 7 days since the last
    // successful check; `manual` never. Without a successful check yet (or after only failures) it is due again after
    // AutoRetryGap since the last attempt, so a broken source is not asked every few minutes.
    //
    // The Windows program follows the same schedule as the server (its hourly loop runs there too); only the first check waits
    // for the window (see AutoCheckAsync). A download that failed also makes the next hourly look due once the retry gap has
    // passed, whatever the frequency says (except "manual").
    public static bool IsDue(string frequency, DateTime? lastOkAt, DateTime lastAttemptAt, DateTime now,
        bool downloadFailed = false)
    {
        var interval = frequency switch
        {
            AppSettingsService.FrequencyStart  => TimeSpan.FromHours(12),
            AppSettingsService.FrequencyDaily  => TimeSpan.FromHours(24),
            AppSettingsService.FrequencyWeekly => TimeSpan.FromDays(7),
            _                                  => (TimeSpan?)null,
        };
        if (interval is not { } due) return false;
        if (now - lastAttemptAt < AutoRetryGap) return false;
        return lastOkAt is null || downloadFailed || now - lastOkAt.Value >= due;
    }

    // What an install request may name: the offer of the last successful check when it is an update and not
    // older than the cache lifetime (6 hours). Null otherwise: the UI checks again first.
    public UpdateOfferDto? CurrentOffer()
    {
        if (Disabled || !_updateAvailable || _okAt is not { } ok || _latest is null) return null;
        return Now - ok <= CacheTtl ? _latest : null;
    }

    // Clears the cached result ("cache flush" in the admin settings); the next check asks again.
    public void Flush()
    {
        _okAt = null;
        _latest = null;
        _updateAvailable = false;
        _error = null;
        _errorAt = null;
        _lastAttemptAt = DateTime.MinValue;
    }

    // ── Implementation ────────────────────────────────────────

    private async Task RunCheckAsync(bool force, bool automatic)
    {
        await _gate.WaitAsync();
        try
        {
            var now = Now;
            // A package started to download meanwhile (a check that waited for the gate): leave it alone.
            if (desktop?.BlocksChecks == true) return;
            var cachedFresh = _okAt is { } ok && now - ok < CacheTtl;
            if (cachedFresh && !force) return;
            // Several callers (start check, manual click, a second admin) must not hammer the API.
            if (now - _lastAttemptAt < MinGap) return;
            _lastAttemptAt = now;

            _checking = true;
            try
            {
                var offers = await FetchAsync();
                var best = ReleaseOffers.Best(offers.Select(o => o.Offer), OfferChannel);   // the Windows program's list holds no other channel than release and nightly
                var bestSource = best is null ? null : offers.First(o => ReferenceEquals(o.Offer, best));
                _latest = bestSource?.ToDto(version, ParseEntries(bestSource));
                _updateAvailable = best is not null && ReleaseOffers.IsNewer(best, version.Parsed, version.Channel);
                _okAt = Now;
                _error = null;
                _errorAt = null;
                if (_updateAvailable)
                    logger.LogInformation("Update verfügbar: {Latest} (läuft: {Running}).", _latest!.Display, version.Display);
                // The Windows program downloads what the check found at once (or keeps what it has); nothing found tells it so too.
                desktop?.OfferFound(_updateAvailable ? bestSource!.ToDesktopOffer(_latest!.Display) : null);
            }
            catch (UpdateCheckException ex)
            {
                RememberFailure(ex.Code, ex.Msg, ex.InnerException, automatic);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException)
            {
                RememberFailure("update.check_failed", Messages.Update.NetworkFailed.With(ex.GetType().Name), ex, automatic);
            }
            finally
            {
                _checking = false;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void RememberFailure(string code, Msg message, Exception? ex, bool automatic)
    {
        var errorId = ApiError.NewErrorId();
        logger.LogWarning(ex, "Fehler-ID {ErrorId}: Update-Prüfung fehlgeschlagen ({Code}, {Source}): {Message}",
            errorId, code, automatic ? "automatisch" : "von Hand", message.ToString());
        // Never cached as a result: the next check asks again. Kept only to show the cause.
        _error = new RememberedFailure(code, message, errorId, ex is null ? null : $"{ex.GetType().FullName}: {ex.Message}", automatic);
        _errorAt = Now;
    }

    private async Task<UpdateStatusDto> BuildStatusAsync(string frequency, UiLanguage language)
    {
        var platform = Platform;
        var command = CommandFor(platform);
        var channel = OfferChannel;
        string status;
        string? disabledReason = null;
        if (Disabled) { status = "disabled"; disabledReason = DisabledReason; }
        else if (_error is not null && (_okAt is null || _errorAt > _okAt)) status = "error";
        else if (_okAt is null) status = "never";
        else status = _updateAvailable ? "update_available" : "up_to_date";

        var showResult = !Disabled && _okAt is not null;
        var offer = showResult && _updateAvailable ? _latest : null;
        var failure = status == "error" ? _error : null;
        return new UpdateStatusDto(
            status, disabledReason,
            version.EntryVersion, version.Display, version.ChannelName, VersionService.ChannelNameOf(channel),
            frequency, _checking,
            showResult ? _okAt : null,
            offer is not null,
            offer,
            failure is null ? null : new UpdateErrorDto(failure.Code, failure.Message.In(language), failure.ErrorId, failure.Details),
            failure is null ? null : failure.Automatic ? "automatic" : "manual",
            platform, command,
            ReleaseOffers.ImageOf(Repository),
            // The image tag of the build that is offered; without an offer, of the channel that is checked.
            ReleaseOffers.ImageTagOf(offer is not null ? VersionService.ParseChannel(offer.Channel) ?? channel : channel),
            await DescribeInstallAsync(platform, language),
            desktop?.Describe(language));
    }

    // What the update window needs to know about installing: who does it (the updater, the platform, the admin by
    // hand) and the active or last run.
    private async Task<UpdateInstallDto> DescribeInstallAsync(string platform, UiLanguage language)
    {
        if (platform is PlatformWindowsDesktop) return new UpdateInstallDto(Disabled ? "none" : "desktop", null, null);
        if (version.IsDev || platform is PlatformOther) return new UpdateInstallDto("none", null, null);
        if (platform is PlatformUnraid) return new UpdateInstallDto("platform", null, null);

        var updater = runs?.GetUpdater() ?? UpdaterState.Absent;
        var info = new UpdaterInfoDto(updater.Present, updater.Version, updater.ProtocolOk, updater.Ready,
            updater.Present && updater.ProtocolOk && !updater.Ready ? updater.NotReadyCode : null,
            updater.AccessDenied ? UpdaterProblemAccessDenied : null);
        var run = runs is null ? null : await runs.GetRunAsync(language);
        var oneClick = updater.Present && updater.ProtocolOk && updater.Ready;
        return new UpdateInstallDto(oneClick ? "one_click" : "manual", info, run);
    }

    // Compose is the only platform where the user types the update; Unraid (Docker tab) and the others own it themselves.
    public static string? CommandFor(string platform) =>
        platform == PlatformDocker ? "docker compose pull && docker compose up -d" : null;

    // install.updater.problem: the app cannot read the exchange folder (a PUID/PGID that differs from the updater's).
    public const string UpdaterProblemAccessDenied = "access_denied";

    public const string PlatformUnraid = "unraid", PlatformDocker = "docker", PlatformWindowsDesktop = "windows-desktop", PlatformOther = "other";

    // unraid | docker | windows-desktop | other. The Windows program is a property of the edition: in it no environment variable
    // may influence the app (and a container sign in the environment of the user's account must not make it a Docker install),
    // so it is answered before anything is read. The server reads through the configuration, which includes the environment
    // variables, so a test host can set them.
    public string Platform => IsDesktop
        ? PlatformWindowsDesktop
        : DetectPlatform(name => config[name] ?? Environment.GetEnvironmentVariable(name), File.Exists("/.dockerenv"));

    // Unraid sets HOST_OS=Unraid on every container it creates and runs the Docker tab itself, so it is
    // asked first: an Unraid container also looks like any other container and must not be sent to Compose. A run that is
    // neither (a Windows or Linux process outside a container, started by hand) is "other".
    public static string DetectPlatform(Func<string, string?> environment, bool dockerEnvFileExists)
    {
        if (string.Equals(environment("HOST_OS")?.Trim(), "Unraid", StringComparison.OrdinalIgnoreCase))
            return PlatformUnraid;
        if (string.Equals(environment("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase) || dockerEnvFileExists)
            return PlatformDocker;
        return PlatformOther;
    }

    // True when the operator allowed a plain-http release source that is not on this machine (test harness only).
    // The updater reads the same variable through the same function (ReleaseOffers.IsHttpSourceSwitchOn).
    public static bool AllowsHttpSource(IConfiguration config) => ReleaseOffers.IsHttpSourceSwitchOn(config[AllowHttpSourceVariable]);

    // The GitHub API address. UPDATE_API_BASE is an operator setting for mirrors and tests; the rule (https or
    // a loopback address, plain http elsewhere only with the test switch, no user info, no query, otherwise
    // GitHub) is shared with the updater (ReleaseOffers.ResolveApiBase).
    public static string ResolveApiBase(IConfiguration config) =>
        ReleaseOffers.ResolveApiBase(config["UPDATE_API_BASE"], AllowsHttpSource(config));

    private string ApiBase => desktop?.TestApiBase ?? ResolveApiBase(config);

    // A published build of our own naming scheme with what the notice shows about it.
    // `Assets` maps the file names of the release page to their sizes; null when the release list had no "assets" property.
    private sealed record Source(ReleaseOffer Offer, DateTime? PublishedAt, string Url, string? Notes, IReadOnlyDictionary<string, long>? Assets)
    {
        public UpdateOfferDto ToDto(VersionService running, IReadOnlyList<WhatsNewEntryDto> entries) =>
            new(Offer.Tag, Offer.Version, VersionService.Format(Offer.Version, Offer.Channel),
                ReleaseOffers.ChannelNameOf(Offer.Channel), PublishedAt, Url, Notes, entries);

        // What the Windows program downloads: the package of this tag. Null for a tag that has no package.
        public DesktopOffer? ToDesktopOffer(string display)
        {
            if (!PackVersion.TryFromTag(Offer.Tag, out var pack)) return null;
            long? bytes = Assets is not null && Assets.TryGetValue(pack.FullPackageName, out var size) && size > 0 ? size : null;
            return new DesktopOffer(Offer.Tag, Offer.Version, display, Offer.Channel, pack, bytes);
        }
    }

    // The changelog entries of the release notes that are newer than the installed version, plus the offer's own
    // entry, newest first. The notes are in the layout of the channel file or, for a release that carries only its
    // own entry, in the older layout with the two headings "## English" and "## Deutsch" (ReleaseNotesEntries).
    private List<WhatsNewEntryDto> ParseEntries(Source source)
    {
        try
        {
            var parsed = ReleaseNotesEntries.Parse(source.Notes, source.Offer.Version);
            var running = version.Parsed;
            return parsed
                .Where(e => e.Id.CompareWithinChannel(source.Offer.Id) == 0 ||
                            ReleaseOffers.IsNewer(e.Id, source.Offer.Channel, running, version.Channel))
                .OrderByDescending(e => e.Id, Comparer<VersionId>.Create((a, b) => a.CompareWithinChannel(b)))
                .Select(e => WhatsNewService.ToEntryDto(e, source.Offer.Channel, isAdmin: true))
                .ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Release notes are text from outside: whatever they contain, the check itself must not fail because of them.
            logger.LogWarning(ex, "Die Release-Notizen von {Tag} konnten nicht gelesen werden; die Liste der Änderungen bleibt leer.", source.Offer.Tag);
            return [];
        }
    }

    private async Task<List<Source>> FetchAsync()
    {
        var repo = Repository;
        var url = $"{ApiBase}/repos/{repo}/releases?per_page=30";
        var client = httpFactory.CreateClient(ClientName);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        // A generic client name: the request carries no instance, user or host details.
        request.Headers.TryAddWithoutValidation("User-Agent", "Klarix-UpdateCheck");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        if (response.StatusCode != HttpStatusCode.OK)
            throw FailureFor(response, repo);

        await using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cts.Token)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxResponseBytes)
                throw new UpdateCheckException("update.response_invalid", Messages.Update.ResponseTooLarge);
        }
        buffer.Position = 0;

        using var doc = await JsonDocument.ParseAsync(buffer, cancellationToken: cts.Token);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            throw new UpdateCheckException("update.response_invalid", Messages.Update.ResponseNotAList);

        var offers = new List<Source>();
        foreach (var rel in doc.RootElement.EnumerateArray())
        {
            if (rel.ValueKind != JsonValueKind.Object) continue;
            if (rel.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            var tag = rel.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            // Only tags of our own naming scheme (ReleaseOffers.TryParseTag); anything else is not ours.
            if (!ReleaseOffers.TryParseTag(tag, out var offer)) continue;

            var link = rel.TryGetProperty("html_url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
            // Only links to the product's own repository are handed out.
            if (link is null || !link.StartsWith($"https://github.com/{repo}/", StringComparison.OrdinalIgnoreCase))
                link = $"https://github.com/{repo}/releases/tag/{offer.Tag}";

            DateTime? published = rel.TryGetProperty("published_at", out var p) && p.ValueKind == JsonValueKind.String &&
                                  DateTime.TryParse(p.GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var pd)
                ? pd : null;
            var notes = rel.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
            if (notes is { Length: > MaxNotesChars }) notes = notes[..MaxNotesChars];

            // Each edition offers only releases built for it: the Windows program needs the feed file of its package channel
            // (and never offers a channel it does not ship), the server the Compose file.
            var assets = ReadAssets(rel);
            if (IsDesktop
                    ? offer.Channel is not (BuildChannel.Release or BuildChannel.Nightly) || !ReleaseOffers.CarriesDesktopAssets(assets?.Keys.ToArray(), offer.Channel)
                    : !ReleaseOffers.CarriesServerAssets(assets?.Keys.ToArray()))
                continue;

            offers.Add(new Source(offer, published, link, notes, assets));
        }
        return offers;
    }

    // The files of a release page with their sizes. Null when the entry has no "assets" list at all; entries without a name are skipped.
    private static Dictionary<string, long>? ReadAssets(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var list) || list.ValueKind != JsonValueKind.Array) return null;
        var assets = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var asset in list.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object ||
                !asset.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String || n.GetString() is not { Length: > 0 } name) continue;
            assets[name] = asset.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number && sz.TryGetInt64(out var bytes) ? bytes : 0;
        }
        return assets;
    }

    private static UpdateCheckException FailureFor(HttpResponseMessage response, string repo)
    {
        var status = (int)response.StatusCode;
        if (response.StatusCode == HttpStatusCode.NotFound)
            return new UpdateCheckException("update.source_not_found", Messages.Update.SourceNotFound.With(repo));
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            object reset = response.Headers.TryGetValues("X-RateLimit-Reset", out var v) && long.TryParse(v.FirstOrDefault(), out var unix)
                ? Messages.Update.RateLimitedUntil.With(DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime)
                : "";
            return new UpdateCheckException("update.rate_limited", Messages.Update.RateLimited.With(status, reset));
        }
        return new UpdateCheckException("update.check_failed", Messages.Update.HttpFailed.With(status));
    }
}

public sealed class UpdateCheckException(string code, Msg message) : Exception(message.ToString())
{
    public Msg Msg { get; } = message;
    public string Code { get; } = code;
}

// Reads the entries out of the notes of a release. Two layouts exist:
//  - the layout of the channel file (anchors `<a id="english">` / `<a id="deutsch">` and one `## v<version>`
//    heading per entry): read with ChangelogParser, any number of entries;
//  - the layout the release workflow wrote so far: only the entry's body under `## English` and `## Deutsch`,
//    no version heading and no anchors. ChangelogParser finds no entry in it, so the body is wrapped under a
//    heading with the version of the release and read the same way.
public static class ReleaseNotesEntries
{
    public static IReadOnlyList<ChangelogEntry> Parse(string? notes, string offerVersion)
    {
        if (string.IsNullOrWhiteSpace(notes)) return [];
        var entries = ChangelogParser.Parse(notes);
        if (entries.Count > 0) return entries;

        var lines = notes.Replace("\r\n", "\n").Split('\n');
        var en = Array.FindIndex(lines, l => l.Trim().Equals("## English", StringComparison.OrdinalIgnoreCase));
        var de = Array.FindIndex(lines, l => l.Trim().Equals("## Deutsch", StringComparison.OrdinalIgnoreCase));
        if (en < 0 || de < 0 || de < en) return [];

        var heading = "## " + offerVersion;
        var wrapped = new List<string> { "<a id=\"english\"></a>", heading };
        wrapped.AddRange(lines[(en + 1)..de]);
        wrapped.Add("<a id=\"deutsch\"></a>");
        wrapped.Add(heading);
        wrapped.AddRange(lines[(de + 1)..]);
        return ChangelogParser.Parse(string.Join('\n', wrapped));
    }
}

// Automatic check by frequency (decision 2026-12-01): 30 s after the start, then every hour a look whether the
// frequency makes it due (start: 12 h, daily: 24 h, weekly: 7 days since the last successful check, manual: never).
// Dev builds do nothing (the check returns without a request).
//
// The Windows program has no "30 seconds after the start": its first check runs when the window showed
// (DesktopUpdateCoordinator.WindowShown); this service only does the hourly look for "daily", "weekly" and a retry.
public sealed class UpdateCheckBackgroundService(
    IServiceScopeFactory scopes, IConfiguration config, ILogger<UpdateCheckBackgroundService> logger, EditionContext? edition = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Every start says it, so nobody forgets the test switch in a real installation.
        if (UpdateCheckService.AllowsHttpSource(config))
            logger.LogWarning("{Variable}=1: Die Release-Quelle darf eine unverschlüsselte http-Adresse sein. Das ist nur für Tests gedacht und darf in einer echten Installation nicht gesetzt sein.",
                UpdateCheckService.AllowHttpSourceVariable);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            var atStart = true;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var svc = scope.ServiceProvider.GetRequiredService<UpdateCheckService>();
                    if (!(atStart && edition?.IsDesktop == true)) await svc.AutoCheckAsync(atStart);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Die automatische Update-Prüfung ist fehlgeschlagen.");
                }
                atStart = false;
                await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }
}
