using System.Security.Cryptography;
using System.Text;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Security;

// Credentials at rest (bank login/PIN, TOTP secrets): AES-256-GCM "v1:" format, read compatibility
// with the legacy CBC format, key rotation through Encryption:PreviousKey.
public class EncryptionServiceTests
{
    private static readonly string KeyA = TestConfig.RandomSecret();   // keys are generated per test run
    private static readonly string KeyB = TestConfig.RandomSecret();
    private static readonly string PinValue = TestSecrets.Value("pin");

    private static EncryptionService Create(string key, string? previous = null) =>
        new(TestConfig.Of(("Encryption:Key", key), ("Encryption:PreviousKey", previous)));

    // Legacy format written by every version before v1: base64(iv[16] | AES-256-CBC ciphertext), key = SHA256(key string).
    private static string LegacyCbc(string key, string plaintext)
    {
        using var aes = Aes.Create();
        aes.Key = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        aes.GenerateIV();
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = aes.CreateEncryptor().TransformFinalBlock(plain, 0, plain.Length);
        return Convert.ToBase64String(aes.IV.Concat(cipher).ToArray());
    }

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("12345678")]
    [InlineData("Müller-Löhne ÄÖÜ ß € 日本語 🔐")]
    public void Round_trip_returns_the_original_text(string plaintext)
    {
        var svc = Create(KeyA);
        Assert.Equal(plaintext, svc.Decrypt(svc.Encrypt(plaintext)));
    }

    [Fact]
    public void Round_trip_of_a_long_value()
    {
        var svc = Create(KeyA);
        var text = new string('Z', 100_000);
        Assert.Equal(text, svc.Decrypt(svc.Encrypt(text)));
    }

    [Fact]
    public void Encrypt_writes_the_v1_layout_nonce_ciphertext_tag()
    {
        var svc = Create(KeyA);
        var value = svc.Encrypt("secret-pin");

        Assert.StartsWith("v1:", value, StringComparison.Ordinal);
        var raw = Convert.FromBase64String(value["v1:".Length..]);
        // 12 byte nonce + ciphertext (same length as the plaintext in GCM) + 16 byte tag.
        Assert.Equal(12 + Encoding.UTF8.GetByteCount("secret-pin") + 16, raw.Length);
        Assert.DoesNotContain("secret-pin", value);
        Assert.False(EncryptionService.IsLegacy(value));
    }

    [Fact]
    public void The_on_disk_format_is_pinned_to_HKDF_SHA256_with_the_documented_salt_and_info()
    {
        // Known-answer check: values already stored in installations must stay readable, so key derivation
        // (salt "fluxo.encryption.salt.v1", info "fluxo.aes-256-gcm.v1") must not change silently.
        var value = Create(KeyA).Encrypt("pinned");
        var raw = Convert.FromBase64String(value["v1:".Length..]);
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(KeyA), 32,
            salt: Encoding.ASCII.GetBytes("fluxo.encryption.salt.v1"), info: Encoding.ASCII.GetBytes("fluxo.aes-256-gcm.v1"));

        var plain = new byte[raw.Length - 12 - 16];
        using var gcm = new AesGcm(key, 16);
        gcm.Decrypt(raw.AsSpan(0, 12), raw.AsSpan(12, plain.Length), raw.AsSpan(12 + plain.Length, 16), plain);
        Assert.Equal("pinned", Encoding.UTF8.GetString(plain));
    }

    [Fact]
    public void The_same_plaintext_never_produces_the_same_value_twice()
    {
        var svc = Create(KeyA);
        var values = Enumerable.Range(0, 50).Select(_ => svc.Encrypt("same")).ToHashSet();
        Assert.Equal(50, values.Count);   // a fresh random nonce per call
    }

    [Theory]
    [InlineData(0)]      // first nonce byte
    [InlineData(12)]     // first ciphertext byte
    [InlineData(-17)]    // first tag byte
    [InlineData(-1)]     // last tag byte
    public void A_modified_value_fails_to_decrypt_instead_of_returning_garbage(int index)
    {
        var svc = Create(KeyA);
        var raw = Convert.FromBase64String(svc.Encrypt(PinValue)["v1:".Length..]);
        raw[index < 0 ? raw.Length + index : index] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => svc.Decrypt("v1:" + Convert.ToBase64String(raw)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(27)]   // shorter than nonce + tag
    public void A_value_shorter_than_nonce_plus_tag_is_refused(int length)
    {
        var svc = Create(KeyA);
        var value = "v1:" + Convert.ToBase64String(new byte[length]);
        var ex = Assert.Throws<CryptographicException>(() => svc.Decrypt(value));
        Assert.Contains("zu kurz", ex.Message);
    }

    [Fact]
    public void A_truncated_value_is_refused()
    {
        var svc = Create(KeyA);
        var raw = Convert.FromBase64String(svc.Encrypt(PinValue)["v1:".Length..]);
        Assert.ThrowsAny<CryptographicException>(() => svc.Decrypt("v1:" + Convert.ToBase64String(raw[..^1])));
    }

    [Fact]
    public void A_value_written_with_another_key_cannot_be_read_without_a_previous_key()
    {
        var value = Create(KeyA).Encrypt("pin");
        Assert.ThrowsAny<CryptographicException>(() => Create(KeyB).Decrypt(value));
    }

    [Fact]
    public void Legacy_CBC_values_are_still_readable_and_flagged_for_upgrade()
    {
        var legacy = LegacyCbc(KeyA, PinValue);
        var svc = Create(KeyA);

        Assert.True(EncryptionService.IsLegacy(legacy));
        Assert.True(svc.NeedsUpgrade(legacy));
        Assert.Equal(PinValue, svc.Decrypt(legacy));
    }

    [Fact]
    public void Values_in_the_current_format_do_not_need_an_upgrade()
    {
        var svc = Create(KeyA);
        Assert.False(svc.NeedsUpgrade(svc.Encrypt("x")));
        Assert.False(svc.NeedsUpgrade(null));
        Assert.False(svc.HasPreviousKey);
    }

    [Fact]
    public void Upgrading_a_legacy_value_yields_v1_and_the_same_plaintext()
    {
        var svc = Create(KeyA);
        var upgraded = svc.Encrypt(svc.Decrypt(LegacyCbc(KeyA, "carry-over")));
        Assert.StartsWith("v1:", upgraded, StringComparison.Ordinal);
        Assert.False(svc.NeedsUpgrade(upgraded));
        Assert.Equal("carry-over", svc.Decrypt(upgraded));
    }

    [Fact]
    public void PreviousKey_still_reads_v1_values_written_with_the_old_key_and_marks_them_for_upgrade()
    {
        var oldValue = Create(KeyA).Encrypt(PinValue);
        var svc = Create(KeyB, previous: KeyA);

        Assert.True(svc.HasPreviousKey);
        Assert.Equal(PinValue, svc.Decrypt(oldValue));
        Assert.True(svc.NeedsUpgrade(oldValue));
    }

    [Fact]
    public void PreviousKey_reads_legacy_CBC_values_written_with_the_old_key()
    {
        var svc = Create(KeyB, previous: KeyA);
        var legacy = LegacyCbc(KeyA, "legacy-under-old-key");

        Assert.True(svc.NeedsUpgrade(legacy));
        Assert.Equal("legacy-under-old-key", svc.Decrypt(legacy));
    }

    [Fact]
    public void New_values_are_always_written_with_the_current_key_never_the_previous_one()
    {
        var svc = Create(KeyB, previous: KeyA);
        var value = svc.Encrypt("fresh");

        Assert.False(svc.NeedsUpgrade(value));
        Assert.Equal("fresh", Create(KeyB).Decrypt(value));                              // the current key alone suffices
        Assert.ThrowsAny<CryptographicException>(() => Create(KeyA).Decrypt(value));     // the old key cannot read it
    }

    [Fact]
    public void A_PreviousKey_equal_to_the_current_key_is_ignored()
    {
        Assert.False(Create(KeyA, previous: KeyA).HasPreviousKey);
        Assert.False(Create(KeyA, previous: "").HasPreviousKey);
    }

    [Fact]
    public void A_missing_key_is_a_configuration_error()
    {
        Assert.Throws<InvalidOperationException>(() => new EncryptionService(TestConfig.Of()));
        Assert.Throws<InvalidOperationException>(() => new EncryptionService(TestConfig.Of(("Encryption:Key", ""))));
    }
}
