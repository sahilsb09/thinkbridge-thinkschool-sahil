using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using NSubstitute;
using QuotesApi.Abstractions;
using QuotesApi.Models;
using QuotesApi.Options;
using QuotesApi.Services;

namespace Quotes.Tests.Unit.Services;

public sealed class TokenServiceTests
{
    [Fact]
    public void GenerateAccessToken_WithFixedClock_SetsValidityWindowFromClock()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(now);
        var options = Options.Create(new JwtOptions
        {
            Key = Convert.ToBase64String(Encoding.UTF8.GetBytes("unit-test-signing-key-32-bytes-long!!")),
            Issuer = "quotes-api",
            Audience = "quotes-clients",
            AccessTokenMinutes = 15
        });
        var sut = new TokenService(options, clock);
        var user = new User { Id = 7, Email = "alice@example.com" };

        // Act
        var (accessToken, _) = sut.GenerateAccessToken(user);

        // Assert
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        jwt.ValidFrom.Should().Be(now.UtcDateTime);
        jwt.ValidTo.Should().Be(now.UtcDateTime.AddMinutes(15));
    }

    [Fact]
    public void GenerateAccessToken_WithConfiguredMinutes_ReturnsExpiresInSeconds()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero));
        var options = Options.Create(new JwtOptions
        {
            Key = Convert.ToBase64String(Encoding.UTF8.GetBytes("unit-test-signing-key-32-bytes-long!!")),
            Issuer = "quotes-api",
            Audience = "quotes-clients",
            AccessTokenMinutes = 15
        });
        var sut = new TokenService(options, clock);
        var user = new User { Id = 7, Email = "alice@example.com" };

        // Act
        var (_, expiresIn) = sut.GenerateAccessToken(user);

        // Assert
        expiresIn.Should().Be(900);
    }

    [Fact]
    public void GenerateAccessToken_WithUser_IncludesUserIdAndEmailClaims()
    {
        // Arrange
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero));
        var options = Options.Create(new JwtOptions
        {
            Key = Convert.ToBase64String(Encoding.UTF8.GetBytes("unit-test-signing-key-32-bytes-long!!")),
            Issuer = "quotes-api",
            Audience = "quotes-clients",
            AccessTokenMinutes = 15
        });
        var sut = new TokenService(options, clock);
        var user = new User { Id = 7, Email = "alice@example.com" };

        // Act
        var (accessToken, _) = sut.GenerateAccessToken(user);

        // Assert
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        jwt.Claims.Should().Contain(c => c.Type == ClaimTypes.NameIdentifier && c.Value == "7");
        jwt.Claims.Should().Contain(c => c.Type == ClaimTypes.Email && c.Value == "alice@example.com");
        jwt.Issuer.Should().Be("quotes-api");
        jwt.Audiences.Should().ContainSingle().Which.Should().Be("quotes-clients");
    }
}
