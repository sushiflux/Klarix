namespace Klarix.Api.Security;

public static class Policies
{
    // Defined once in Program.cs and applied per controller/action with
    // [Authorize(Policy = Policies.AdminOnly)] instead of hand-written IsAdmin checks per action.
    // The role claim is trustworthy for the token's lifetime because every request compares it
    // with the database (UserSecurityCache in JwtBearer OnTokenValidated).
    public const string AdminOnly = "AdminOnly";
}

public static class RateLimitPolicies
{
    public const string Auth      = "auth";       // login, setup, passkey login
    public const string TwoFactor = "twoFactor";  // second factor, 2FA confirm
    public const string Refresh   = "refresh";    // refresh token rotation
    public const string Sensitive = "sensitive";  // password checks (step-up, change password, 2FA disable)
}
