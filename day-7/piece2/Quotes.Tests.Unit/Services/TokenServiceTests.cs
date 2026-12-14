using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Quotes.Tests.Unit.Configuration;
using QuotesApi.Abstractions;
using QuotesApi.Models;
using QuotesApi.Options;
using QuotesApi.Services;

namespace Quotes.Tests.Unit.Services;

public sealed class TokenServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly User Alice = new() { Id = 7, Email = "alice@example.com" };

    private static JwtOptions Jwt(TimeSpan accessTokenLifetime) => new()
    {
        SigningKey = Convert.ToBase64String(
            Encoding.UTF8.GetBytes("unit-test-signing-key-32-bytes-long!!")),
        Issuer = "quotes-api",
        Audience = "quotes-clients",
        AccessTokenLifetime = accessTokenLifetime,
        RefreshTokenLifetime = TimeSpan.FromDays(7)
    };

    private static TokenService CreateSut(TestOptionsMonitor<JwtOptions> options)
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);
        return new TokenService(options, clock, NullLogger<TokenService>.Instance);
    }

    [Fact]
    public void GenerateAccessToken_WithFixedClock_SetsValidityWindowFromClock()
    {
        // Arrange
        var sut = CreateSut(new(Jwt(TimeSpan.FromMinutes(15))));

        // Act
        var (accessToken, _) = sut.GenerateAccessToken(Alice);

        // Assert
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        jwt.ValidFrom.Should().Be(Now.UtcDateTime);
        jwt.ValidTo.Should().Be(Now.UtcDateTime.AddMinutes(15));
    }

    [Fact]
    public void GenerateAccessToken_WithConfiguredLifetime_ReturnsExpiresInSeconds()
    {
        // Arrange
        var sut = CreateSut(new(Jwt(TimeSpan.FromMinutes(15))));

        // Act
        var (_, expiresIn) = sut.GenerateAccessToken(Alice);

        // Assert
        expiresIn.Should().Be(900);
    }

    [Fact]
    public void GenerateAccessToken_WithUser_IncludesUserIdAndEmailClaims()
    {
        // Arrange
        var sut = CreateSut(new(Jwt(TimeSpan.FromMinutes(15))));

        // Act
        var (accessToken, _) = sut.GenerateAccessToken(Alice);

        // Assert
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        jwt.Claims.Should().Contain(c => c.Type == ClaimTypes.NameIdentifier && c.Value == "7");
        jwt.Claims.Should().Contain(c => c.Type == ClaimTypes.Email && c.Value == "alice@example.com");
        jwt.Issuer.Should().Be("quotes-api");
        jwt.Audiences.Should().ContainSingle().Which.Should().Be("quotes-clients");
    }

    [Fact]
    public void GenerateAccessToken_AfterConfigurationChange_UsesNewLifetimeWithoutNewInstance()
    {
        // Arrange: TokenService is a singleton, created once for the app's
        // lifetime. IOptionsMonitor is what lets it see a later change.
        var options = new TestOptionsMonitor<JwtOptions>(Jwt(TimeSpan.FromMinutes(15)));
        var sut = CreateSut(options);
        sut.GenerateAccessToken(Alice).ExpiresIn.Should().Be(900);

        // Act: appsettings.json edited to "00:05:00" while the app runs.
        options.Change(Jwt(TimeSpan.FromMinutes(5)));
        var (accessToken, expiresIn) = sut.GenerateAccessToken(Alice);

        // Assert
        expiresIn.Should().Be(300);
        new JwtSecurityTokenHandler().ReadJwtToken(accessToken)
            .ValidTo.Should().Be(Now.UtcDateTime.AddMinutes(5));
    }
}
