using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Klarix.Api.Data;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Versioning;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public sealed record UpdateOfferDto(
    string Tag, string Version, string Display, string Channel,
    DateTime? PublishedAt, string Url, string? Notes);

// The failure of the last check, written by the app (no raw exception text). Details carry the
// technical text and are only ever handed to administrators (the endpoints are admin-only).
public sealed record UpdateErrorDto(string Code, string Message, string ErrorId, string? Details);

public sealed record UpdateStatusDto(
    string Status,              // disabled | never | up_to_date | update_available | error
    string? DisabledReason,     // dev | switched_off, only with status "disabled"
    string CurrentVersion,
    string CurrentDisplay,
    string CurrentChannel,
    string CheckChannel,        // channel whose builds are offered: release | beta | nightly
    DateTime? CheckedAt,
    bool UpdateAvailable,
    UpdateOfferDto? Latest,
    UpdateErrorDto? Error,
    string Platform,            // unraid | docker | windows | other
    string? Command,            // the update command where one exists (Docker/Compose only; null on Unraid, where the platform owns the update)
    string Image,               // the container image without tag, e.g. ghcr.io/sushiflux/klarix
    string ImageTag);           // the tag the offered build belongs to: nightly | beta | latest

// Update check, run on the server so every window shows the same
// state: reads the GitHub releases of the product repository, picks the best build the chosen
// channel offers and compares it with the running one by the channel-aware order (same year and
// commit first, then release above beta above nightly). Successful results are cached; a failure is
// never cached (the next call tries again) but remembered for display with its error id. Dev
// builds never check. The result only decides whether a notice is shown, nothing is installed.
public sealed partial class UpdateCheckService(
    IHttpClientFactory httpFactory,
    IDbContextFactory<AppDbContext> dbFactory,
    VersionService version,
    IConfiguration config,
    ILogger<UpdateCheckService> logger)
{
    public const string ClientName = "github-releases";
    public const string DefaultRepository = "sushiflux/Klarix";
    private const int MaxResponseBytes = 2 * 1024 * 1024;
    private const int MaxNotesChars = 20_000;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromHours(6);
    private static readonly TimeSpan MinGap   = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastAttemptAt = DateTime.MinValue;
    private DateTime? _okAt;
    private UpdateOfferDto? _latest;
    private bool _updateAvailable;
    private RememberedFailure? _error;
    private DateTime? _errorAt;

    // The failure of the last check as the service keeps it: the message in every language, written
    // in the language of the request when the status is built.
    private sealed record RememberedFailure(string Code, Msg Message, string ErrorId, string? Details);

    [GeneratedRegex(@"\Av(\d{4}\.\d{1,2}\.\d+(?:\.\d+\.\d+)?)(?:-(nightly|beta))?\z")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9_.-]{1,100}/[A-Za-z0-9_.-]{1,100}\z")]
    private static partial Regex RepositoryPattern();

    private string Repository => ResolveRepository(config["UPDATE_REPOSITORY"]);

    // UPDATE_REPOSITORY (owner/name) wins when it has the right shape; anything else falls back to the default.
    public static string ResolveRepository(string? configured) =>
        configured is { Length: > 0 } && RepositoryPattern().IsMatch(configured) ? configured : DefaultRepository;

    // ── Settings (admin settings in the database) ─────────────

    private async Task<(bool Enabled, BuildChannel Channel)> ReadSettingsAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var values = await db.SystemSettings
            .Where(s => s.Key == AppSettingsService.Keys.UpdateCheckEnabled || s.Key == AppSettingsService.Keys.UpdateChannel)
            .ToDictionaryAsync(s => s.Key, s => s.Value);

        var enabled = !values.TryGetValue(AppSettingsService.Keys.UpdateCheckEnabled, out var e) || e != "false";
        var channel = values.TryGetValue(AppSettingsService.Keys.UpdateChannel, out var c) &&
                      VersionService.ParseChannel(c) is { } chosen and not BuildChannel.Dev
            ? chosen
            : OwnOfferChannel;
        return (enabled, channel);
    }

    // Without an explicit choice a build follows its own channel; a dev build follows releases.
    private BuildChannel OwnOfferChannel => version.IsDev ? BuildChannel.Release : version.Channel;

    // ── Public API ────────────────────────────────────────────

    public async Task<UpdateStatusDto> GetStatusAsync(UiLanguage language = UiLanguages.Default)
    {
        var (enabled, channel) = await ReadSettingsAsync();
        return BuildStatus(enabled, channel, language);
    }

    // force = manual "Nach Updates suchen"; otherwise a fresh cached result is reused.
    public async Task<UpdateStatusDto> CheckAsync(bool force, UiLanguage language = UiLanguages.Default)
    {
        var (enabled, channel) = await ReadSettingsAsync();
        if (version.IsDev || !enabled) return BuildStatus(enabled, channel, language);

        await _gate.WaitAsync();
        try
        {
            var now = DateTime.UtcNow;
            var cachedFresh = _okAt is { } ok && now - ok < CacheTtl && _cachedChannel == channel;
            if (cachedFresh && !force) return BuildStatus(enabled, channel, language);
            // Several callers (start check, manual click, a second admin) must not hammer the API.
            if (now - _lastAttemptAt < MinGap) return BuildStatus(enabled, channel, language);
            _lastAttemptAt = now;

            try
            {
                var offers = await FetchAsync(channel);
                _latest = Best(offers, channel);
                _updateAvailable = _latest is not null && IsNewerThanRunning(_latest);
                _cachedChannel = channel;
                _okAt = DateTime.UtcNow;
                _error = null;
                _errorAt = null;
                if (_updateAvailable)
                    logger.LogInformation("Update verfügbar: {Latest} (läuft: {Running}).", _latest!.Display, version.Display);
            }
            catch (UpdateCheckException ex)
            {
                RememberFailure(ex.Code, ex.Msg, ex.InnerException);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException)
            {
                RememberFailure("update.check_failed", Messages.Update.NetworkFailed.With(ex.GetType().Name), ex);
            }
            return BuildStatus(enabled, channel, language);
        }
        finally
        {
            _gate.Release();
        }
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

    private BuildChannel? _cachedChannel;

    // ── Implementation ────────────────────────────────────────

    private void RememberFailure(string code, Msg message, Exception? ex)
    {
        var errorId = ApiError.NewErrorId();
        logger.LogWarning(ex, "Fehler-ID {ErrorId}: Update-Prüfung fehlgeschlagen ({Code}): {Message}", errorId, code, message.ToString());
        // Never cached as a result: the next check asks again. Kept only to show the cause.
        _error = new RememberedFailure(code, message, errorId, ex is null ? null : $"{ex.GetType().FullName}: {ex.Message}");
        _errorAt = DateTime.UtcNow;
    }

    private UpdateStatusDto BuildStatus(bool enabled, BuildChannel channel, UiLanguage language)
    {
        var platform = Platform();
        var command = CommandFor(platform);
        string status;
        string? disabledReason = null;
        if (version.IsDev) { status = "disabled"; disabledReason = "dev"; }
        else if (!enabled) { status = "disabled"; disabledReason = "switched_off"; }
        else if (_error is not null && (_okAt is null || _errorAt > _okAt)) status = "error";
        else if (_okAt is null) status = "never";
        else status = _updateAvailable ? "update_available" : "up_to_date";

        var showResult = !version.IsDev && enabled && _okAt is not null && _cachedChannel == channel;
        return new UpdateStatusDto(
            status, disabledReason,
            version.EntryVersion, version.Display, version.ChannelName, VersionService.ChannelNameOf(channel),
            showResult ? _okAt : null,
            showResult && _updateAvailable,
            showResult && _updateAvailable ? _latest : null,
            status == "error" && _error is { } failure
                ? new UpdateErrorDto(failure.Code, failure.Message.In(language), failure.ErrorId, failure.Details)
                : null,
            platform, command,
            ImageOf(Repository),
            // The image tag of the build that is offered; without an offer, of the channel that is checked.
            ImageTagOf(showResult && _updateAvailable && _latest is { } offer
                ? VersionService.ParseChannel(offer.Channel) ?? channel
                : channel));
    }

    // Compose is the only platform where the user types the update; Unraid (Docker tab) and the others own it themselves.
    public static string? CommandFor(string platform) =>
        platform == PlatformDocker ? "docker compose pull && docker compose up -d" : null;

    public const string PlatformUnraid = "unraid", PlatformDocker = "docker", PlatformWindows = "windows", PlatformOther = "other";

    // The container image of a repository ("owner/name" on GitHub): the registry address in lower case,
    // as image names must be. Without a tag.
    public static string ImageOf(string repository) => "ghcr.io/" + repository.ToLowerInvariant();

    // The tag a channel is published under: releases are ":latest", the pre-release channels carry their own name.
    public static string ImageTagOf(BuildChannel channel) => channel switch
    {
        BuildChannel.Nightly => "nightly",
        BuildChannel.Beta    => "beta",
        _                    => "latest",
    };

    private static string Platform() => DetectPlatform(
        Environment.GetEnvironmentVariable, File.Exists("/.dockerenv"), RuntimeInformation.IsOSPlatform(OSPlatform.Windows));

    // Unraid sets HOST_OS=Unraid on every container it creates and runs the Docker tab itself, so it is
    // asked first: an Unraid container also looks like any other container and must not be sent to Compose.
    public static string DetectPlatform(Func<string, string?> environment, bool dockerEnvFileExists, bool isWindows)
    {
        if (string.Equals(environment("HOST_OS")?.Trim(), "Unraid", StringComparison.OrdinalIgnoreCase))
            return PlatformUnraid;
        if (string.Equals(environment("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase) || dockerEnvFileExists)
            return PlatformDocker;
        return isWindows ? PlatformWindows : PlatformOther;
    }

    private static VersionId Normalize(VersionId id, BuildChannel channel) =>
        channel == BuildChannel.Release ? id with { Prompts = 0, Lines = 0 } : id;

    private bool IsNewerThanRunning(UpdateOfferDto offer)
    {
        if (!VersionId.TryParse(offer.Version, out var candidate)) return false;
        var channel = VersionService.ParseChannel(offer.Channel) ?? BuildChannel.Release;
        return VersionId.CompareForUpdate(
            Normalize(candidate, channel), channel,
            Normalize(version.Parsed, version.Channel), version.Channel) > 0;
    }

    // The newest build the chosen channel offers: a release channel only sees releases, beta also
    // sees releases and betas, nightly sees everything.
    private static UpdateOfferDto? Best(IEnumerable<UpdateOfferDto> offers, BuildChannel offered)
    {
        UpdateOfferDto? best = null;
        VersionId bestId = default;
        BuildChannel bestChannel = default;
        foreach (var o in offers)
        {
            var ch = VersionService.ParseChannel(o.Channel) ?? BuildChannel.Release;
            if (ch < offered) continue;
            if (!VersionId.TryParse(o.Version, out var id)) continue;
            id = Normalize(id, ch);
            if (best is null || VersionId.CompareForUpdate(id, ch, bestId, bestChannel) > 0)
            {
                best = o; bestId = id; bestChannel = ch;
            }
        }
        return best;
    }

    // The GitHub API address. UPDATE_API_BASE is an operator setting for mirrors and tests; only https
    // or a loopback address is accepted, anything else falls back to GitHub.
    private string ApiBase
    {
        get
        {
            var configured = config["UPDATE_API_BASE"];
            if (configured is { Length: > 0 } && Uri.TryCreate(configured, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
                return configured.TrimEnd('/');
            return "https://api.github.com";
        }
    }

    private async Task<List<UpdateOfferDto>> FetchAsync(BuildChannel channel)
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

        var offers = new List<UpdateOfferDto>();
        foreach (var rel in doc.RootElement.EnumerateArray())
        {
            if (rel.ValueKind != JsonValueKind.Object) continue;
            if (rel.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            var tag = rel.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            if (tag is null || TagPattern().Match(tag) is not { Success: true } m) continue;

            var suffix = m.Groups[2].Success ? m.Groups[2].Value : null;
            var tagChannel = suffix switch { "nightly" => BuildChannel.Nightly, "beta" => BuildChannel.Beta, _ => BuildChannel.Release };
            var segments = m.Groups[1].Value.Split('.').Length;
            // A release tag has three segments, nightly and beta tags five; anything else is not ours.
            if (tagChannel == BuildChannel.Release ? segments != 3 : segments != 5) continue;

            var versionText = "v" + m.Groups[1].Value;
            var link = rel.TryGetProperty("html_url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
            // Only links to the product's own repository are handed out.
            if (link is null || !link.StartsWith($"https://github.com/{repo}/", StringComparison.OrdinalIgnoreCase))
                link = $"https://github.com/{repo}/releases/tag/{tag}";

            DateTime? published = rel.TryGetProperty("published_at", out var p) && p.ValueKind == JsonValueKind.String &&
                                  DateTime.TryParse(p.GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var pd)
                ? pd : null;
            var notes = rel.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
            if (notes is { Length: > MaxNotesChars }) notes = notes[..MaxNotesChars];

            offers.Add(new UpdateOfferDto(tag, versionText, VersionService.Format(versionText, tagChannel),
                VersionService.ChannelNameOf(tagChannel), published, link, notes));
        }
        return offers;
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

// Automatic check at every program start and then twice a day. Dev builds and switched-off
// instances do nothing (CheckAsync returns without a request).
public sealed class UpdateCheckBackgroundService(IServiceScopeFactory scopes, ILogger<UpdateCheckBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var svc = scope.ServiceProvider.GetRequiredService<UpdateCheckService>();
                    await svc.CheckAsync(force: false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Die automatische Update-Prüfung ist fehlgeschlagen.");
                }
                await Task.Delay(TimeSpan.FromHours(12), stoppingToken);
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }
}
