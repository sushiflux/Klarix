using Klarix.Api.Services;
using Klarix.Api.Versioning;

namespace Klarix.Api.Desktop;

// The state of the program's own update, part of GET /api/updates (field "desktop", only in the Windows program).
//   state: unsupported | idle | downloading | verifying | ready | scheduled | failed
//   unsupported  this copy cannot update itself (UnsupportedReason: dev | not-installed)
//   idle         nothing known, or nothing newer
//   downloading  the package of Version is being downloaded (Percent, BytesTotal)
//   verifying    the download is complete, its checksum is being checked
//   ready        downloaded and verified, waits for the restart
//   scheduled    ready, and installed when the program closes
//   failed       the download or the verification of Version failed (Error)
// NewerFailed: only with ready or scheduled, the newer version whose download failed while the older package stays ready.
public sealed record DesktopUpdateDto(
    string State,
    string? UnsupportedReason,
    string? Version,
    string? Display,
    string? Channel,
    int? Percent,
    long? BytesTotal,
    UpdateErrorDto? Error,
    DesktopNewerFailedDto? NewerFailed);

public sealed record DesktopNewerFailedDto(string Version, string Display, UpdateErrorDto Error);

// An offer the update check found for the program: what the state machine needs to download exactly this package.
public sealed record DesktopOffer(string Tag, string Version, string Display, BuildChannel Channel, PackVersion Pack, long? PackageBytes);

// POST /api/updates/desktop/restart; ConfirmRunningWork: the admin saw the running server work and wants to go on.
public sealed record DesktopRestartRequest(bool? ConfirmRunningWork);

// PUT /api/updates/desktop/apply-on-exit
public sealed record DesktopApplyOnExitRequest(bool? Enabled);

// What the host reports when a download or its verification fails. Anything else the host throws counts as DownloadFailed,
// except a message that names a checksum or size mismatch (Velopack's wording), which counts as ChecksumFailed.
public enum DesktopUpdateFailure { DownloadFailed, ChecksumFailed, NoPackage, DowngradeRefused }

public sealed class DesktopUpdateException(DesktopUpdateFailure failure, string message, Exception? inner = null) : Exception(message, inner)
{
    public DesktopUpdateFailure Failure { get; } = failure;
}
