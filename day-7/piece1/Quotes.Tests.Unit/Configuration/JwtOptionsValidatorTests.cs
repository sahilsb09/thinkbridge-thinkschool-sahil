using QuotesApi.Options;

namespace Quotes.Tests.Unit.Configuration;

// The Task 2 startup rules, now as an IValidateOptions<T>. A failure here
// stops the app at startup (ValidateOnStart), so a weak or missing signing key
// can never reach production unnoticed.
public sealed class JwtOptionsValidatorTests
{
    private static readonly string ValidKey =
        Convert.ToBase64String(new byte[JwtOptionsValidator.MinimumSigningKeyBytes]);

    private static JwtOptions ValidJwt() => new()
    {
        SigningKey = ValidKey,
        Issuer = "QuotesApi",
        Audience = "QuotesApiClient",
        AccessTokenLifetime = TimeSpan.FromMinutes(15),
        RefreshTokenLifetime = TimeSpan.FromDays(7)
    };

    private static IEnumerable<string> Failures(JwtOptions options) =>
        new JwtOptionsValidator().Validate(null, options).Failures ?? [];

    [Fact]
    public void Validate_WithValidOptions_Succeeds()
    {
        // Act
        var result = new JwtOptionsValidator().Validate(null, ValidJwt());

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WhenSigningKeyIsMissing_FailsAndSaysHowToSetIt(string key)
    {
        // Act
        var failures = Failures(ValidJwt() with { SigningKey = key });

        // Assert
        failures.Should().ContainSingle()
            .Which.Should().StartWith("Jwt:SigningKey is required.")
            .And.Contain("dotnet user-secrets set Jwt:SigningKey");
    }

    [Fact]
    public void Validate_WhenSigningKeyIsNotBase64_Fails()
    {
        // Arrange: a plain-text password is the classic mistake.
        var options = ValidJwt() with { SigningKey = "my-super-secret-key-that-is-long-enough!" };

        // Act + Assert
        Failures(options).Should().ContainSingle()
            .Which.Should().Be("Jwt:SigningKey must be a valid Base64-encoded signing key.");
    }

    [Fact]
    public void Validate_WhenSigningKeyIsShorterThan32Bytes_Fails()
    {
        // Arrange
        var options = ValidJwt() with
        {
            SigningKey = Convert.ToBase64String(
                new byte[JwtOptionsValidator.MinimumSigningKeyBytes - 1])
        };

        // Act + Assert
        Failures(options).Should().ContainSingle()
            .Which.Should().Be("Jwt:SigningKey must decode to at least 32 bytes for HS256.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Validate_WhenIssuerIsBlank_Fails(string issuer)
    {
        Failures(ValidJwt() with { Issuer = issuer })
            .Should().ContainSingle().Which.Should().Be("Jwt:Issuer is required.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Validate_WhenAudienceIsBlank_Fails(string audience)
    {
        Failures(ValidJwt() with { Audience = audience })
            .Should().ContainSingle().Which.Should().Be("Jwt:Audience is required.");
    }

    [Theory]
    [InlineData("00:00:00")] // also what a missing setting binds to
    [InlineData("-00:05:00")]
    public void Validate_WhenAccessTokenLifetimeIsNotPositive_Fails(string lifetime)
    {
        Failures(ValidJwt() with { AccessTokenLifetime = TimeSpan.Parse(lifetime) })
            .Should().ContainSingle()
            .Which.Should().StartWith("Jwt:AccessTokenLifetime must be greater than zero");
    }

    [Fact]
    public void Validate_WhenRefreshTokenLifetimeIsMissing_Fails()
    {
        Failures(ValidJwt() with { RefreshTokenLifetime = TimeSpan.Zero })
            .Should().ContainSingle()
            .Which.Should().StartWith("Jwt:RefreshTokenLifetime must be greater than zero");
    }

    [Fact]
    public void Validate_WhenRefreshTokenOutlivesNothing_Fails()
    {
        // Arrange: a refresh token that expires before the access token it
        // refreshes is useless; almost always a typo ("00:07:00" for 7 days).
        var options = ValidJwt() with { RefreshTokenLifetime = TimeSpan.FromMinutes(7) };

        // Act + Assert
        Failures(options).Should().ContainSingle()
            .Which.Should().Be("Jwt:RefreshTokenLifetime must be longer than Jwt:AccessTokenLifetime.");
    }

    [Fact]
    public void Validate_WithSeveralProblems_ReportsAllOfThem()
    {
        // Arrange: an empty section. One startup error listing everything is
        // faster to fix than one error per restart.
        var failures = Failures(new JwtOptions());

        // Assert
        failures.Should().HaveCount(5);
    }

    [Fact]
    public void Issuer_WithSurroundingSpaces_IsTrimmedOnBind()
    {
        // The C# 14 `field` setter: "QuotesApi " from an environment variable
        // must not become an issuer no token matches.
        new JwtOptions { Issuer = " QuotesApi ", Audience = "\tQuotesApiClient " }
            .Should().Match<JwtOptions>(o =>
                o.Issuer == "QuotesApi" && o.Audience == "QuotesApiClient");
    }
}
