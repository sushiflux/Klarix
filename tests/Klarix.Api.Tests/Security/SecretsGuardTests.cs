using Klarix.Api.Security;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Security;

// The server must refuse to start with missing, short or publicly known signing/encryption secrets.
public class SecretsGuardTests
{
    private static IReadOnlyList<string> Problems(string? jwt, string? enc) =>
        SecretsGuard.Problems(TestConfig.Of(("Jwt:Secret", jwt), ("Encryption:Key", enc)));

    [Fact]
    public void Random_long_secrets_pass()
    {
        Assert.Empty(Problems(TestConfig.RandomSecret(), TestConfig.RandomSecret()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_secrets_are_reported_for_both_settings(string? value)
    {
        var problems = Problems(value, value);
        Assert.Contains(problems, p => p.Contains("Jwt:Secret") && p.Contains("nicht gesetzt"));
        Assert.Contains(problems, p => p.Contains("Encryption:Key") && p.Contains("nicht gesetzt"));
    }

    [Fact]
    public void A_secret_of_31_characters_is_too_short_32_is_enough()
    {
        var short31 = new string('x', SecretsGuard.MinLength - 1);
        var ok32 = new string('x', SecretsGuard.MinLength);

        var problems = Problems(short31, ok32);
        Assert.Single(problems);
        Assert.Contains("Jwt:Secret", problems[0]);
        Assert.Contains("zu kurz", problems[0]);
        Assert.Contains("31", problems[0]);

        Assert.Empty(Problems(ok32, ok32));
    }

    [Theory]
    [InlineData("CHANGE-THIS-TO-A-RANDOM-SECRET-MIN-32-CHARS-FOR-PRODUCTION!!")]
    [InlineData("CHANGE-THIS-TO-A-RANDOM-SECRET-FOR-BANK-CREDENTIALS-32+")]
    [InlineData("CHANGE-THIS-TO-A-RANDOM-SECRET-MIN-32-CHARS!!")]
    [InlineData("CHANGE_ME_mindestens_32_zeichen_zufaelliger_wert")]
    [InlineData("FluxoFallback-ReinstallRequired-000000000000")]
    [InlineData("change-me-to-something-long-enough-12345")]   // any CHANGE* prefix, any case
    public void Known_placeholder_values_are_refused_for_both_settings(string placeholder)
    {
        var problems = Problems(placeholder, placeholder);
        Assert.Contains(problems, p => p.Contains("Jwt:Secret") && p.Contains("Platzhalter"));
        Assert.Contains(problems, p => p.Contains("Encryption:Key") && p.Contains("Platzhalter"));
    }

    [Fact]
    public void A_placeholder_is_refused_even_when_only_one_of_the_two_is_bad()
    {
        var problems = Problems(TestConfig.RandomSecret(), "CHANGE_ME_mindestens_32_zeichen_zufaelliger_wert");
        Assert.DoesNotContain(problems, p => p.Contains("Jwt:Secret"));
        Assert.Contains(problems, p => p.Contains("Encryption:Key") && p.Contains("Platzhalter"));
    }

    [Fact]
    public void A_bad_existing_encryption_key_adds_the_rotation_hint_with_PreviousKey()
    {
        var problems = Problems(TestConfig.RandomSecret(), "CHANGE_ME_mindestens_32_zeichen_zufaelliger_wert");
        Assert.Contains(problems, p => p.Contains("Encryption__PreviousKey"));
    }

    [Fact]
    public void A_missing_encryption_key_adds_no_rotation_hint_there_is_nothing_to_rotate()
    {
        var problems = Problems(TestConfig.RandomSecret(), null);
        Assert.DoesNotContain(problems, p => p.Contains("PreviousKey"));
    }

    [Fact]
    public void The_shipped_appsettings_carry_no_secret_values()
    {
        // Regression: the repository's appsettings.json once held a public placeholder (anyone could forge admin tokens).
        var path = Path.Combine(RepoPaths.Root, "backend", "appsettings.json");
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal("", doc.RootElement.GetProperty("Jwt").GetProperty("Secret").GetString());
        Assert.Equal("", doc.RootElement.GetProperty("Encryption").GetProperty("Key").GetString());
        Assert.Equal("", doc.RootElement.GetProperty("ConnectionStrings").GetProperty("DefaultConnection").GetString());
    }
}
