namespace Klarix.Api.Tests.Support;

// The identifiers of the former product name (Fluxo) that installed systems still carry. They are spelled out here
// on purpose and not taken from the code under test: they are the contract with installations in the field, so a test
// that reads them from the production constants could not notice a constant that was changed by mistake.
public static class LegacyNames
{
    public const string LegacyRefreshCookieName = "fluxo_refresh";
    public const string LegacyIssuer = "fluxo-api";
    public const string LegacyAudience = "fluxo-ui";
    public const string LegacyChannelVariable = "FLUXO_CHANNEL";
    public const string LegacyDefaultDatabaseName = "fluxo";
    public const string LegacyFrontendFolder = "fluxo-frontend";
    public const string LegacyDataProtectionApplicationName = "fluxo";
}
