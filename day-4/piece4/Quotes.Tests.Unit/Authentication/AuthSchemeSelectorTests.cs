using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Authentication;

namespace Quotes.Tests.Unit.Authentication;

// Routing rule: only a readable Bearer JWT whose issuer is exactly this
// API's issuer goes to InternalJwt. Everything else goes to EntraJwt,
// which then rejects anything it cannot validate.
public sealed class AuthSchemeSelectorTests
{
    private const string InternalIssuer = "QuotesApi";

    private static string UnsignedJwt(string? issuer) =>
        new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(issuer: issuer));

    private static string Encode(string json) => Base64UrlEncoder.Encode(json);

    [Fact]
    public void Select_WithTokenFromInternalIssuer_ReturnsInternalScheme()
    {
        // Arrange
        var header = $"Bearer {UnsignedJwt(InternalIssuer)}";

        // Act
        var scheme = AuthSchemeSelector.Select(header, InternalIssuer);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.InternalJwtScheme);
    }

    [Fact]
    public void Select_WithLowercaseBearerKeyword_StillReturnsInternalScheme()
    {
        // Arrange: the auth scheme name is case-insensitive per RFC 7235.
        var header = $"bearer {UnsignedJwt(InternalIssuer)}";

        // Act
        var scheme = AuthSchemeSelector.Select(header, InternalIssuer);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.InternalJwtScheme);
    }

    [Theory]
    [InlineData("https://login.microsoftonline.com/tenant/v2.0")]
    [InlineData("quotesapi")]  // issuer match is case-sensitive
    [InlineData("QuotesApi ")] // no trimming either
    public void Select_WithTokenFromAnyOtherIssuer_ReturnsEntraScheme(string issuer)
    {
        // Arrange
        var header = $"Bearer {UnsignedJwt(issuer)}";

        // Act
        var scheme = AuthSchemeSelector.Select(header, InternalIssuer);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.EntraJwtScheme);
    }

    [Fact]
    public void Select_WithTokenWithoutIssuer_ReturnsEntraScheme()
    {
        // Arrange
        var header = $"Bearer {UnsignedJwt(issuer: null)}";

        // Act
        var scheme = AuthSchemeSelector.Select(header, InternalIssuer);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.EntraJwtScheme);
    }

    [Theory]
    [InlineData(null)]                       // no Authorization header
    [InlineData("")]
    [InlineData("Basic dXNlcjpwYXNz")]       // wrong auth scheme
    [InlineData("Bearer")]                   // scheme without a token
    [InlineData("Bearer    ")]
    [InlineData("not a header at all ,,,")]  // unparseable header
    [InlineData("Bearer not-a-jwt")]         // CanReadToken rejects it
    public void Select_WithoutReadableBearerToken_ReturnsEntraScheme(string? header)
    {
        // Act
        var scheme = AuthSchemeSelector.Select(header, InternalIssuer);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.EntraJwtScheme);
    }

    [Theory]
    [InlineData("{\"alg\":\"none\"}", "not json")]   // payload is not JSON
    [InlineData("not json", "{}")]                    // header is not JSON
    [InlineData("{\"alg\":\"none\"}", "{\"iss\":5}")] // iss has the wrong type
    public void Select_WithTokenThatLooksLikeJwtButCannotBeParsed_ReturnsEntraScheme(
        string headerJson, string payloadJson)
    {
        // Arrange: three Base64Url parts pass CanReadToken, but parsing fails.
        // This is the path that throws inside the selector; it must not
        // crash the request.
        var token = $"{Encode(headerJson)}.{Encode(payloadJson)}.";

        // Act
        var scheme = AuthSchemeSelector.Select($"Bearer {token}", InternalIssuer);

        // Assert
        scheme.Should().Be(AuthSchemeSelector.EntraJwtScheme);
    }
}
