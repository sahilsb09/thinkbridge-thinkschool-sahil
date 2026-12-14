using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Options;

namespace Quotes.Tests.Integration.Infrastructure;

public static class TestAuth
{
    // Mints a token for the app's real InternalJwt scheme, using the
    // issuer, audience and key the running app was configured with.
    // Lets tests add claims that /api/auth/login does not issue (e.g. scope).
    public static string CreateAccessToken(
        QuotesApiFactory factory,
        string userId,
        params string[] scopes)
    {
        var jwtOptions = factory.Services
            .GetRequiredService<IOptions<JwtOptions>>().Value;

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        claims.AddRange(scopes.Select(scope => new Claim("scope", scope)));

        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(
            issuer: jwtOptions.Issuer,
            audience: jwtOptions.Audience,
            claims: claims,
            notBefore: now,
            expires: now.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(jwtOptions.GetSigningKeyBytes()),
                SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static AuthenticationHeaderValue Bearer(string token) => new("Bearer", token);
}
