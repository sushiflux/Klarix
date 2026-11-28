using System.Security.Cryptography;
using System.Text.Json;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public record WebAuthnCredentialDto(int Id, string Name, bool IsDiscoverable, DateTime CreatedAt, DateTime? LastUsedAt);
// Error is a message written by the app for the user; Cause is the raw library exception, which
// only goes to the server log (and to "details" for administrators) via the API error writer.
public record WebAuthnAssertionResult(bool Success, string? Error, int? UserId, Exception? Cause = null);
public record WebAuthnRegistrationResult(bool Success, string? Error, Exception? Cause = null);

public static class WebAuthnJson
{
    // Fido2NetLibs Options-Typen (CredentialCreateOptions/AssertionOptions) tragen eigene
    // [JsonConverter]-Attribute für spec-korrekte Werte (z.B. COSE-Algorithmus als negative Zahl,
    // "public-key" statt "PublicKey"). Program.cs registriert global aber einen
    // JsonStringEnumConverter für den Rest der API — und laut System.Text.Json-Präzedenz gewinnt
    // ein über JsonSerializerOptions.Converters registrierter Converter gegen ein typgebundenes
    // [JsonConverter]-Attribut. Mit den globalen Options serialisiert, kommen deshalb falsche
    // Enum-Namen statt der WebAuthn-Wire-Werte heraus — der Browser lehnt das dann ab. Fix: diese
    // Objekte separat mit unkonfigurierten Default-Options serialisieren, bevor sie in eine mit
    // Ok(...) zurückgegebene Response eingebettet werden (als JsonElement reicht der äußere
    // Serializer es unverändert durch).
    public static JsonElement ToWireJson(object options) => JsonSerializer.SerializeToElement(options);

    // Gegenrichtung desselben Problems: [FromBody]-Modellbindung nutzt ebenfalls die globalen
    // App-Options und wirft dann eine JsonException beim Parsen von z.B. "type":"public-key"
    // (der JsonStringEnumConverter aus Program.cs erwartet den Enum-Membernamen "PublicKey",
    // nicht den WebAuthn-Wire-Wert). Deshalb kommen AttestationResponse/AssertionResponse als
    // rohes JsonElement im Request-DTO an und werden hier explizit mit sauberen Options geparst.
    public static T FromWireJson<T>(JsonElement element) =>
        JsonSerializer.Deserialize<T>(element.GetRawText())!;

    // Same, but a malformed payload from the client yields null (-> 400) instead of a 500.
    public static T? TryFromWireJson<T>(JsonElement element) where T : class
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        try { return JsonSerializer.Deserialize<T>(element.GetRawText()); }
        catch (JsonException) { return null; }
    }
}

public class WebAuthnService(
    IDbContextFactory<AppDbContext> factory,
    IHttpContextAccessor httpContextAccessor,
    WebAuthnCeremonyStateService ceremonyState)
{
    // Display name only (shown by the browser's passkey dialog). The relying party ID is the hostname, so renaming the
    // product does not invalidate any stored passkey; only a different hostname would.
    public const string RelyingPartyName = "Klarix";

    // Fido2Configuration is built PER REQUEST from the actual host instead of a fixed value —
    // Klarix runs under different hostnames depending on deployment (Caddy locally, an Unraid
    // hostname, IIS), and WebAuthn requires an exact origin match. The host is trustworthy here
    // because the request-hardening middleware already rejected every Host header that is not
    // on the allowlist (ALLOWED_HOSTS). The scheme comes from Request.Scheme only, which reflects
    // X-Forwarded-Proto solely when it was sent by a configured proxy (TRUSTED_PROXIES); reading
    // the header directly would let any client choose it.
    private Fido2 BuildFido2()
    {
        var http = httpContextAccessor.HttpContext ?? throw new InvalidOperationException("Kein HttpContext verfügbar.");
        var req = http.Request;
        var config = new Fido2Configuration
        {
            RPID    = req.Host.Host,
            RPName  = RelyingPartyName,
            Origins = new HashSet<string> { $"{req.Scheme}://{req.Host}" },
        };
        return new Fido2(config, metadataService: null);
    }

    private static async Task<byte[]> GetOrCreateUserHandleAsync(AppDbContext db, ApplicationUser user)
    {
        if (user.WebAuthnUserHandle is not null) return user.WebAuthnUserHandle;
        user.WebAuthnUserHandle = RandomNumberGenerator.GetBytes(32);
        await db.SaveChangesAsync();
        return user.WebAuthnUserHandle;
    }

    public async Task<(CredentialCreateOptions Options, string CeremonyKey)> BeginRegistrationAsync(int userId, bool discoverable)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId) ?? throw new InvalidOperationException("Benutzer nicht gefunden.");
        var handle = await GetOrCreateUserHandleAsync(db, user);

        var existing = await db.WebAuthnCredentials
            .Where(c => c.UserId == userId)
            .Select(c => c.CredentialId)
            .ToListAsync();

        var options = BuildFido2().RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User { Name = user.Username, Id = handle, DisplayName = user.DisplayName },
            ExcludeCredentials = existing.Select(id => new PublicKeyCredentialDescriptor(id)).ToList(),
            AuthenticatorSelection = new AuthenticatorSelection
            {
                ResidentKey       = discoverable ? ResidentKeyRequirement.Required : ResidentKeyRequirement.Discouraged,
                UserVerification  = UserVerificationRequirement.Preferred,
            },
            AttestationPreference = AttestationConveyancePreference.None,
        });

        var key = ceremonyState.StoreRegistration(options, userId);
        return (options, key);
    }

    public async Task<WebAuthnRegistrationResult> CompleteRegistrationAsync(
        int userId, string ceremonyKey, AuthenticatorAttestationRawResponse attestationResponse, string name, bool discoverable)
    {
        var stored = ceremonyState.ConsumeRegistration(ceremonyKey);
        if (stored is null || stored.Value.UserId != userId)
            return new WebAuthnRegistrationResult(false, "Registrierung abgelaufen (5 Minuten). Bitte erneut starten.");

        await using var db = await factory.CreateDbContextAsync();

        RegisteredPublicKeyCredential result;
        try
        {
            result = await BuildFido2().MakeNewCredentialAsync(new MakeNewCredentialParams
            {
                AttestationResponse = attestationResponse,
                OriginalOptions     = stored.Value.Options,
                IsCredentialIdUniqueToUserCallback = async (p, _) =>
                    !await db.WebAuthnCredentials.AnyAsync(c => c.CredentialId == p.CredentialId),
            }, CancellationToken.None);
        }
        catch (Exception ex)
        {
            return new WebAuthnRegistrationResult(false,
                "Der Sicherheitsschlüssel konnte nicht registriert werden: Seine Antwort wurde nicht akzeptiert. Bitte erneut versuchen.", ex);
        }

        db.WebAuthnCredentials.Add(new WebAuthnCredential
        {
            UserId         = userId,
            CredentialId   = result.Id,
            PublicKey      = result.PublicKey,
            SignCount      = result.SignCount,
            Name           = string.IsNullOrWhiteSpace(name) ? "Sicherheitsschlüssel" : name.Trim(),
            IsDiscoverable = discoverable,
            AaGuid         = result.AaGuid,
        });
        await db.SaveChangesAsync();
        return new WebAuthnRegistrationResult(true, null);
    }

    public async Task<(AssertionOptions Options, string CeremonyKey)> BeginLoginAssertionAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var credentialIds = await db.WebAuthnCredentials
            .Where(c => c.UserId == userId)
            .Select(c => c.CredentialId)
            .ToListAsync();

        var options = BuildFido2().GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = credentialIds.Select(id => new PublicKeyCredentialDescriptor(id)).ToList(),
            UserVerification   = UserVerificationRequirement.Preferred,
        });

        var key = ceremonyState.StoreAssertion(options, userId);
        return (options, key);
    }

    // Passwortloser Login: AllowedCredentials bleibt leer, der Browser löst selbst auf, welches
    // (discoverable) Credential passt — der Server erfährt erst in CompleteAssertionAsync über
    // den CredentialId-Lookup, welcher User das ist.
    public async Task<(AssertionOptions Options, string CeremonyKey)> BeginPasswordlessAssertionAsync()
    {
        var options = BuildFido2().GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = [],
            UserVerification   = UserVerificationRequirement.Preferred,
        });

        var key = ceremonyState.StoreAssertion(options, null);
        return (options, key);
    }

    // Ein Codepfad für 2FA- und passwortlosen Login — sie unterscheiden sich nur darin, was beim
    // vorangegangenen Begin in AllowedCredentials stand (leer vs. an den User gebunden).
    public async Task<WebAuthnAssertionResult> CompleteAssertionAsync(string ceremonyKey, AuthenticatorAssertionRawResponse assertionResponse)
    {
        var stored = ceremonyState.ConsumeAssertion(ceremonyKey);
        if (stored is null)
            return new WebAuthnAssertionResult(false, "Anmeldevorgang abgelaufen (5 Minuten). Bitte erneut versuchen.", null);

        await using var db = await factory.CreateDbContextAsync();
        var credential = await db.WebAuthnCredentials.FirstOrDefaultAsync(c => c.CredentialId == assertionResponse.RawId);
        if (credential is null)
            return new WebAuthnAssertionResult(false, "Dieser Sicherheitsschlüssel bzw. Passkey ist in Klarix nicht registriert.", null);

        // Bei der 2FA-Variante war der User beim Begin schon bekannt — sicherstellen, dass die
        // Assertion nicht gegen einen anderen User "umgeleitet" wird.
        if (stored.Value.UserId is not null && stored.Value.UserId != credential.UserId)
            return new WebAuthnAssertionResult(false, "Dieser Sicherheitsschlüssel gehört nicht zu dem Konto, das sich gerade anmeldet.", null);

        VerifyAssertionResult result;
        try
        {
            result = await BuildFido2().MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse            = assertionResponse,
                OriginalOptions              = stored.Value.Options,
                StoredPublicKey              = credential.PublicKey,
                StoredSignatureCounter       = credential.SignCount,
                IsUserHandleOwnerOfCredentialIdCallback = async (p, _) =>
                {
                    var owner = await db.WebAuthnCredentials
                        .Where(c => c.CredentialId == p.CredentialId)
                        .Select(c => c.User.WebAuthnUserHandle)
                        .FirstOrDefaultAsync();
                    return owner is not null && owner.SequenceEqual(p.UserHandle);
                },
            }, CancellationToken.None);
        }
        catch (Exception ex)
        {
            return new WebAuthnAssertionResult(false,
                "Die Antwort des Sicherheitsschlüssels wurde nicht akzeptiert (Signatur, Herkunft oder Zähler stimmen nicht).", null, ex);
        }

        credential.SignCount   = result.SignCount;
        credential.LastUsedAt  = DateTime.UtcNow;
        await db.SaveChangesAsync();

        return new WebAuthnAssertionResult(true, null, credential.UserId);
    }

    public async Task<List<WebAuthnCredentialDto>> GetForUserAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.WebAuthnCredentials
            .Where(c => c.UserId == userId)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new WebAuthnCredentialDto(c.Id, c.Name, c.IsDiscoverable, c.CreatedAt, c.LastUsedAt))
            .ToListAsync();
    }

    public async Task<bool> HasAnyAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.WebAuthnCredentials.AnyAsync(c => c.UserId == userId);
    }

    // Returns the removed credential, or null when the id is unknown or belongs to someone else
    // (both answer the same, so foreign ids cannot be probed).
    public async Task<WebAuthnCredentialDto?> DeleteAsync(int userId, int credentialId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var credential = await db.WebAuthnCredentials
            .Where(c => c.Id == credentialId && c.UserId == userId)
            .Select(c => new WebAuthnCredentialDto(c.Id, c.Name, c.IsDiscoverable, c.CreatedAt, c.LastUsedAt))
            .FirstOrDefaultAsync();
        if (credential is null) return null;
        var removed = await db.WebAuthnCredentials
            .Where(c => c.Id == credentialId && c.UserId == userId)
            .ExecuteDeleteAsync();
        return removed == 0 ? null : credential;
    }
}
