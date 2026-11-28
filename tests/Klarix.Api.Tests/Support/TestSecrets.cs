using System.Security.Cryptography;
using System.Text;

namespace Klarix.Api.Tests.Support;

// Every password, key, PIN and token the tests use is generated here, per test run. Nothing secret-looking is
// written into the sources, so no value can ever leak or be mistaken for a real credential.
public static class TestSecrets
{
    // Lower-case hex string of the given number of random bytes (2 characters per byte).
    public static string Hex(int bytes) => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(bytes));

    // A valid password under the default rules (>= 8 characters, an upper-case letter, a digit).
    public static string Password() => "P" + Hex(12) + "7";

    // A random secret that is not any account's password, for the
    // "wrong password" cases. It is long enough that only the credential check can refuse it.
    public static string WrongPassword() => "w" + Hex(12) + "x";

    // A password shorter than any allowed minimum length.
    public static string TooShortPassword() => Hex(2)[..3];

    // A random PIN-like or token-like value; the prefix only makes failures readable.
    public static string Value(string prefix = "v") => prefix + "-" + Hex(10);

    // A TOTP shared secret in the base32 form authenticator apps take (20 random bytes, like the server generates).
    public static string TotpSecret() => OtpNet.Base32Encoding.ToString(OtpNet.KeyGeneration.GenerateRandomKey(20));

    // A well-formed HS256 JWT (valid structure, an administrator claim, far-future expiry) signed with a random
    // key the server has never seen, so it must be rejected as a foreign signature.
    public static string ForgedAdminJwt(string issuer, string audience)
    {
        static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("""{"alg":"HS256","typ":"JWT"}"""));
        var payload = B64(Encoding.UTF8.GetBytes(
            $$"""{"sub":"1","role":"Administrator","iss":"{{issuer}}","aud":"{{audience}}","exp":4102444800}"""));
        using var hmac = new HMACSHA256(RandomNumberGenerator.GetBytes(32));
        var signature = B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)));
        return header + "." + payload + "." + signature;
    }
}
