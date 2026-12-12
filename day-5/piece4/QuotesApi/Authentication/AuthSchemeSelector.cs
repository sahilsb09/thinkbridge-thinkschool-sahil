using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;

namespace QuotesApi.Authentication;

// Decides which JWT scheme validates a request: tokens issued by this API
// go to InternalJwt, everything else goes to EntraJwt.
// Takes the raw Authorization header instead of HttpContext, so the rules
// can be unit tested with plain strings.
public static class AuthSchemeSelector
{
    public const string InternalJwtScheme = "InternalJwt";
    public const string EntraJwtScheme = "EntraJwt";
    public const string SmartScheme = "Smart";

    public static string Select(string? authorizationHeader, string internalIssuer)
    {
        if (!AuthenticationHeaderValue.TryParse(authorizationHeader, out var header)
            || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(header.Parameter))
        {
            return EntraJwtScheme;
        }

        var tokenHandler = new JwtSecurityTokenHandler();
        if (!tokenHandler.CanReadToken(header.Parameter))
            return EntraJwtScheme;

        try
        {
            var issuer = tokenHandler.ReadJwtToken(header.Parameter).Issuer;
            return string.Equals(issuer, internalIssuer, StringComparison.Ordinal)
                ? InternalJwtScheme
                : EntraJwtScheme;
        }
        // Once CanReadToken has passed, JwtSecurityTokenHandler reports every
        // parse failure (bad Base64, bad JSON, wrong claim types) as an
        // ArgumentException; its SecurityTokenMalformedException derives from
        // it too. Catches for FormatException, JsonException and
        // SecurityTokenException used to sit here; tests showed they could
        // never run, so they were removed as dead code.
        catch (ArgumentException)
        {
            return EntraJwtScheme;
        }
    }
}
