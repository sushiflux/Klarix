using System.Security.Cryptography;
using System.Text;

namespace Klarix.Api;

/// <summary>
/// Holds Klarix's registered FinTS product ID (HKVVB "Produktbezeichnung"), obfuscated
/// so it doesn't sit as plain text in the shipped binaries/config. The key below is
/// fixed and compiled in — it is not a per-installation secret (see Encryption:Key for
/// that) and is not intended to withstand deliberate reverse engineering, only to keep
/// the registration ID out of casual view (e.g. someone browsing app files).
/// </summary>
internal static class FinTsProductId
{
    // Fixed for good, it is the key of the compiled-in Cipher below; changing it would mean re-encrypting the product ID
    // for no benefit. Not a product label.
    private const string Passphrase = "Fluxo.FinTS.ProductId.v1-9k2Lp7Qz4RmX8vBnW3dJyT6cFhA1sE0u";
    private const string Cipher     = "7rWeScRHg0cxhzX8xu/diw6Lgk3UZ0eOT5HVoq9prJsPkUsL9mvGZqqJd4gcJsg3";

    public static string Value => Decrypt(Cipher);

    private static string Decrypt(string ciphertext)
    {
        var key      = SHA256.HashData(Encoding.UTF8.GetBytes(Passphrase));
        var combined = Convert.FromBase64String(ciphertext);
        var iv       = combined[..16];
        var cipher   = combined[16..];

        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV  = iv;

        using var dec = aes.CreateDecryptor();
        var plain     = dec.TransformFinalBlock(cipher, 0, cipher.Length);
        return Encoding.UTF8.GetString(plain);
    }
}
