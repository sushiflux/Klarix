using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Microsoft.IdentityModel.Tokens;

namespace Klarix.Api.Services;

public sealed record IssuedToken(string Token, bool MustSetup2FA);

public class TokenService(IConfiguration config, UserSecurityCache securityCache)
{
    // Issuer and audience that access tokens carried before the product rename. Validation still accepts them (see
    // Program.cs); new tokens use Jwt:Issuer and Jwt:Audience. Remove with the other Legacy* fallbacks.
    public const string LegacyIssuer   = "fluxo-api";
    public const string LegacyAudience = "fluxo-ui";

    // sessionVersion: pass the version of the session the token belongs to (refresh rotation), so
    // a reset that lands between rotation and this call cannot hand out a token with the new
    // version. Without it the current version is used (fresh sign-in, own password change).
    public async Task<IssuedToken> CreateTokenAsync(ApplicationUser user, int? sessionVersion = null)
    {
        // Fresh read: the token must reflect the state right after a login, password change or
        // 2FA setup, not a cached value from before it.
        var info = await securityCache.GetAsync(user.Id, fresh: true);
        var mustSetup2Fa = info?.MustSetup2FA ?? false;

        var key   = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Secret"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub,  user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Name, user.Username),
            new Claim("displayName",          user.DisplayName),
            new Claim("role",                 user.Role),
            new Claim("isAdmin",              user.IsAdmin ? "true" : "false"),
            new Claim("mustChangePassword",   user.MustChangePassword ? "true" : "false"),
            new Claim("mustSetup2FA",         mustSetup2Fa ? "true" : "false"),
            new Claim(UserSecurityCache.SessionVersionClaim, (sessionVersion ?? info?.SessionVersion ?? user.SessionVersion).ToString()),
        };

        // Short-lived on purpose: session longevity lives in the httpOnly refresh cookie
        // (RefreshTokenService), which script code cannot read.
        var token = new JwtSecurityToken(
            issuer:   config["Jwt:Issuer"],
            audience: config["Jwt:Audience"],
            claims:   claims,
            expires:  DateTime.UtcNow.AddMinutes(15),
            signingCredentials: creds);

        return new IssuedToken(new JwtSecurityTokenHandler().WriteToken(token), mustSetup2Fa);
    }
}
