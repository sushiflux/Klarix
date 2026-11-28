using Microsoft.Extensions.Configuration;

namespace Klarix.Api.Tests.Support;

public static class TestConfig
{
    // Builds an IConfiguration from flat key/value pairs ("Encryption:Key" style keys).
    public static IConfiguration Of(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

    // A syntactically valid, random secret (>= 32 characters) that is not a known placeholder.
    public static string RandomSecret() => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
}
