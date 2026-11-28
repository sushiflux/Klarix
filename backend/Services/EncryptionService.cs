using System.Security.Cryptography;
using System.Text;

namespace Klarix.Api.Services;

// Encrypts credentials at rest (bank login/PIN, TOTP secrets).
//
// Current format "v1:" + base64(nonce[12] | ciphertext | tag[16]) is AES-256-GCM, i.e.
// authenticated: a modified ciphertext fails to decrypt instead of silently yielding garbage.
// The GCM key is derived from Encryption:Key with HKDF-SHA256, so operators keep their existing
// key value; the config value itself must be a long random string (enforced by SecretsGuard).
//
// Legacy format (no prefix, base64(iv[16] | ciphertext)) is AES-256-CBC with key = SHA256(key
// string), written by every version before this one. It is still read so existing installations
// keep working; DatabaseSeeder.ReencryptLegacySecretsAsync rewrites such values to v1 at startup.
// Base64 never contains ':' so the prefix is unambiguous.
public class EncryptionService
{
    private const string V1Prefix = "v1:";
    private const int NonceSize = 12;
    private const int TagSize   = 16;

    private readonly byte[] _legacyCbcKey;
    private readonly byte[] _gcmKey;
    // Key rotation: Encryption:PreviousKey is only read, never written with. It lets an operator
    // replace a weak or leaked key (e.g. the old public placeholder) without losing the stored
    // bank credentials; DatabaseSeeder.ReencryptLegacySecretsAsync rewrites them with the new key.
    private readonly byte[]? _previousCbcKey;
    private readonly byte[]? _previousGcmKey;

    public EncryptionService(IConfiguration config)
    {
        var secret = config["Encryption:Key"];
        if (string.IsNullOrEmpty(secret))
            throw new InvalidOperationException("Encryption:Key ist nicht konfiguriert.");
        (_legacyCbcKey, _gcmKey) = DeriveKeys(secret);

        var previous = config["Encryption:PreviousKey"];
        if (!string.IsNullOrEmpty(previous) && previous != secret)
            (_previousCbcKey, _previousGcmKey) = DeriveKeys(previous);
    }

    private static (byte[] Cbc, byte[] Gcm) DeriveKeys(string secret)
    {
        var secretBytes = Encoding.UTF8.GetBytes(secret);
        // Salt and info are fixed for good: every stored "v1:" value (bank credentials, TOTP secrets) was encrypted
        // with a key derived from them, so any change would make all of it unreadable. They are not product labels.
        return (SHA256.HashData(secretBytes),
            HKDF.DeriveKey(HashAlgorithmName.SHA256, secretBytes, 32,
                salt: Encoding.ASCII.GetBytes("fluxo.encryption.salt.v1"),
                info: Encoding.ASCII.GetBytes("fluxo.aes-256-gcm.v1")));
    }

    public bool HasPreviousKey => _previousGcmKey is not null;

    // True when a stored value is not yet v1 under the current key: legacy CBC, or v1 written
    // with the previous key.
    public bool NeedsUpgrade(string? ciphertext)
    {
        if (ciphertext is null) return false;
        if (IsLegacy(ciphertext)) return true;
        if (_previousGcmKey is null) return false;
        try { DecryptV1(ciphertext, _gcmKey); return false; }
        catch (CryptographicException) { return true; }
    }

    public string Encrypt(string plaintext)
    {
        var plain  = Encoding.UTF8.GetBytes(plaintext);
        var buffer = new byte[NonceSize + plain.Length + TagSize];
        var nonce  = buffer.AsSpan(0, NonceSize);
        var cipher = buffer.AsSpan(NonceSize, plain.Length);
        var tag    = buffer.AsSpan(NonceSize + plain.Length, TagSize);

        RandomNumberGenerator.Fill(nonce);
        using var gcm = new AesGcm(_gcmKey, TagSize);
        gcm.Encrypt(nonce, plain, cipher, tag);
        return V1Prefix + Convert.ToBase64String(buffer);
    }

    public string Decrypt(string ciphertext)
    {
        // CBC is unauthenticated: a wrong key can yield valid padding and garbage. So legacy values
        // are decrypted with exactly one key. When a previous key is configured, the current key is
        // new and never wrote CBC, so the previous key is the only correct one.
        if (IsLegacy(ciphertext))
            return DecryptLegacyCbc(ciphertext, _previousCbcKey ?? _legacyCbcKey);

        // GCM is authenticated, trying the previous key after a failure is safe.
        try { return DecryptV1(ciphertext, _gcmKey); }
        catch (CryptographicException) when (_previousGcmKey is not null)
        {
            return DecryptV1(ciphertext, _previousGcmKey);
        }
    }

    public static bool IsLegacy(string? ciphertext) =>
        ciphertext is not null && !ciphertext.StartsWith(V1Prefix, StringComparison.Ordinal);

    private static string DecryptV1(string ciphertext, byte[] key)
    {
        var buffer = Convert.FromBase64String(ciphertext[V1Prefix.Length..]);
        if (buffer.Length < NonceSize + TagSize)
            throw new CryptographicException("Verschlüsselter Wert ist zu kurz.");
        var cipherLen = buffer.Length - NonceSize - TagSize;
        var plain = new byte[cipherLen];
        using var gcm = new AesGcm(key, TagSize);
        gcm.Decrypt(
            buffer.AsSpan(0, NonceSize),
            buffer.AsSpan(NonceSize, cipherLen),
            buffer.AsSpan(NonceSize + cipherLen, TagSize),
            plain);
        return Encoding.UTF8.GetString(plain);
    }

    private static string DecryptLegacyCbc(string ciphertext, byte[] key)
    {
        var combined = Convert.FromBase64String(ciphertext);
        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV  = combined[..16];
        using var dec = aes.CreateDecryptor();
        var cipher = combined[16..];
        var plain  = dec.TransformFinalBlock(cipher, 0, cipher.Length);
        return Encoding.UTF8.GetString(plain);
    }
}
