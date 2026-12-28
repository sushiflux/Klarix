using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Klarix.Desktop.Hosting;

/// <summary>What one installation keeps secret: the key for bank PINs and other secrets at rest, the JWT signing secret.</summary>
internal sealed record ProgramSecrets(string EncryptionKey, string JwtSecret, string? PreviousEncryptionKey);

/// <summary>The protection of the secrets file; the real one is Windows' DPAPI (<see cref="DpapiProtector"/>), tests can replace it.</summary>
internal interface ISecretProtector
{
    byte[] Protect(byte[] plain);

    /// <summary>Throws <see cref="CryptographicException"/> when the data is damaged or belongs to another Windows account.</summary>
    byte[] Unprotect(byte[] protectedData);
}

/// <summary>DPAPI, current user: only the same Windows account on the same profile can read the file (owner decision 2026-12-03).</summary>
internal sealed class DpapiProtector : ISecretProtector
{
    // Binds the blob to this use: another program of the same user does not decrypt it by accident
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Klarix.Desktop.Secrets.v1");

    public byte[] Protect(byte[] plain) => ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] protectedData) => ProtectedData.Unprotect(protectedData, Entropy, DataProtectionScope.CurrentUser);
}

/// <summary>
/// <c>keys\klarix-secrets.dat</c> (contract 2.4): the encryption key and the JWT secret of this installation, 48 random bytes each as Base64,
/// as one DPAPI blob (current user) in a file only the own Windows account can read. Created at the first start. A file that exists but
/// cannot be read is NEVER replaced: new keys would make the data encrypted with the old ones unreadable, so the program stops with
/// <c>KLX-DESK-DATA-02</c> and names the file instead.
/// </summary>
internal static class SecretsStore
{
    public const string FileName = "klarix-secrets.dat";

    /// <summary>The server refuses shorter secrets (backend SecretsGuard); 48 random bytes in Base64 are 64 characters.</summary>
    internal const int MinimumLength = 32;

    private sealed record Payload(int V, string? EncryptionKey, string? JwtSecret, string? PreviousEncryptionKey);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static ProgramSecrets LoadOrCreate(string file, ISecretProtector protector)
    {
        if (File.Exists(file)) return Load(file, protector);

        var created = new ProgramSecrets(NewSecret(), NewSecret(), null);
        try
        {
            PrivateFile.CreateNew(file, Serialize(created, protector));
        }
        catch (IOException) when (File.Exists(file))
        {
            // Another start created the file a moment ago: its keys count. Replacing them would make what that copy encrypts unreadable.
            return Load(file, protector);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new HostException(HostErrorCode.SecretsUnreadable, $"{file} konnte nicht angelegt werden: {ex.Message}", ex);
        }
        return created;
    }

    public static ProgramSecrets Load(string file, ISecretProtector protector)
    {
        try
        {
            var plain = protector.Unprotect(ReadAll(file));
            var payload = JsonSerializer.Deserialize<Payload>(plain, Json);
            if (payload is not { V: 1 } || !IsUsable(payload.EncryptionKey) || !IsUsable(payload.JwtSecret))
            {
                throw new InvalidDataException("Der Inhalt hat nicht das erwartete Format.");
            }
            return new ProgramSecrets(payload.EncryptionKey!, payload.JwtSecret!, string.IsNullOrWhiteSpace(payload.PreviousEncryptionKey) ? null : payload.PreviousEncryptionKey);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            throw new HostException(HostErrorCode.SecretsUnreadable, $"{file} ist nicht lesbar ({ex.GetType().Name}: {ex.Message})", ex);
        }
    }

    public static void Save(string file, ProgramSecrets secrets, ISecretProtector protector) => PrivateFile.WriteAtomic(file, Serialize(secrets, protector), ownerOnly: true);

    private static byte[] Serialize(ProgramSecrets secrets, ISecretProtector protector) =>
        protector.Protect(JsonSerializer.SerializeToUtf8Bytes(new Payload(1, secrets.EncryptionKey, secrets.JwtSecret, secrets.PreviousEncryptionKey), Json));

    // Shares everything: for a moment after the rename that puts the file in place, the process that created it still holds it open for that rename
    private static byte[] ReadAll(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var content = new byte[stream.Length];
        stream.ReadExactly(content);
        return content;
    }

    private static bool IsUsable(string? secret) => secret is { Length: >= MinimumLength } && secret.Trim().Length == secret.Length;

    private static string NewSecret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
}
