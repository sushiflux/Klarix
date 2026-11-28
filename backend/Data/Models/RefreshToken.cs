using System.Text.Json.Serialization;

namespace Klarix.Api.Data.Models;

public class RefreshToken
{
    public int    Id                    { get; set; }
    public int    UserId                { get; set; }
    // SHA-256 hash of the raw token — the raw value only ever exists in the httpOnly cookie
    // and in memory for the duration of one request, never persisted or logged.
    public string TokenHash             { get; set; } = "";
    public DateTime  ExpiresAt          { get; set; }
    public DateTime  CreatedAt          { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt          { get; set; }
    // Set when this token was rotated into a successor — lets RotateAsync detect reuse of an
    // already-superseded token (a strong signal of theft) and revoke the whole family.
    public string? ReplacedByTokenHash  { get; set; }
    public string  CreatedByIp          { get; set; } = "";
    // ApplicationUser.SessionVersion at the time the session was established. Rotation refuses a
    // token whose value no longer matches the user's, so a rotation racing an "end all sessions"
    // (password change, admin reset, role change, reuse) cannot hand out a surviving successor.
    public int     SessionVersion       { get; set; }

    [JsonIgnore] public ApplicationUser User { get; set; } = null!;
}
