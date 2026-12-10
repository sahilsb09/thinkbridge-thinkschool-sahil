using QuotesApi.Options;

namespace Quotes.Tests.Unit.Configuration;

// The app must refuse to start with missing or weak auth settings.
// Each test breaks exactly one setting of an otherwise valid configuration.
public sealed class AuthOptionsValidatorTests
{
    private static readonly string ValidKey =
        Convert.ToBase64String(new byte[AuthOptionsValidator.MinimumSigningKeyBytes]);

    private static JwtOptions ValidJwt() => new()
    {
        Key = ValidKey,
        Issuer = "QuotesApi",
        Audience = "QuotesApiClient",
        AccessTokenMinutes = 15
    };

    private static EntraOptions ValidEntra() => new()
    {
        TenantId = "tenant-id",
        ClientId = "client-id"
    };

    // ---------- Jwt ----------

    [Fact]
    public void ValidateJwt_WithValidOptions_ReturnsDecodedSigningKey()
    {
        // Act
        var keyBytes = AuthOptionsValidator.ValidateJwt(ValidJwt());

        // Assert
        keyBytes.Should().HaveCount(AuthOptionsValidator.MinimumSigningKeyBytes);
    }

    [Fact]
    public void ValidateJwt_WhenSectionIsMissing_Throws()
    {
        // Act
        var act = () => AuthOptionsValidator.ValidateJwt(null);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt configuration is required.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateJwt_WhenKeyIsBlank_Throws(string key)
    {
        // Arrange
        var options = ValidJwt();
        options.Key = key;

        // Act
        var act = () => AuthOptionsValidator.ValidateJwt(options);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:Key configuration is required.");
    }

    [Fact]
    public void ValidateJwt_WhenKeyIsNotBase64_Throws()
    {
        // Arrange: a plain-text secret pasted in without encoding.
        var options = ValidJwt();
        options.Key = "my-super-secret-key-that-is-long-enough!";

        // Act
        var act = () => AuthOptionsValidator.ValidateJwt(options);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:Key must be a valid Base64-encoded signing key.");
    }

    [Fact]
    public void ValidateJwt_WhenKeyIsOneByteShortOfMinimum_Throws()
    {
        // Arrange: 31 bytes is too weak for HS256; the boundary matters.
        var options = ValidJwt();
        options.Key = Convert.ToBase64String(
            new byte[AuthOptionsValidator.MinimumSigningKeyBytes - 1]);

        // Act
        var act = () => AuthOptionsValidator.ValidateJwt(options);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:Key must decode to at least 32 bytes for HS256.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void ValidateJwt_WhenIssuerIsBlank_Throws(string issuer)
    {
        // Arrange
        var options = ValidJwt();
        options.Issuer = issuer;

        // Act
        var act = () => AuthOptionsValidator.ValidateJwt(options);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:Issuer configuration is required.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void ValidateJwt_WhenAudienceIsBlank_Throws(string audience)
    {
        // Arrange
        var options = ValidJwt();
        options.Audience = audience;

        // Act
        var act = () => AuthOptionsValidator.ValidateJwt(options);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:Audience configuration is required.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)] // JwtOptions' default when the setting is missing
    public void ValidateJwt_WhenAccessTokenMinutesIsNotPositive_Throws(int minutes)
    {
        // Arrange
        var options = ValidJwt();
        options.AccessTokenMinutes = minutes;

        // Act
        var act = () => AuthOptionsValidator.ValidateJwt(options);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Jwt:AccessTokenMinutes must be greater than zero.");
    }

    // ---------- Entra ----------

    [Fact]
    public void ValidateEntra_WithValidOptions_DoesNotThrow()
    {
        // Act
        var act = () => AuthOptionsValidator.ValidateEntra(ValidEntra());

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void ValidateEntra_WhenSectionIsMissing_Throws()
    {
        // Act
        var act = () => AuthOptionsValidator.ValidateEntra(null);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Entra configuration is required.");
    }

    [Fact]
    public void ValidateEntra_WhenTenantIdIsBlank_Throws()
    {
        // Arrange
        var options = ValidEntra();
        options.TenantId = " ";

        // Act
        var act = () => AuthOptionsValidator.ValidateEntra(options);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Entra:TenantId configuration is required.");
    }

    [Fact]
    public void ValidateEntra_WhenClientIdIsBlank_Throws()
    {
        // Arrange
        var options = ValidEntra();
        options.ClientId = "";

        // Act
        var act = () => AuthOptionsValidator.ValidateEntra(options);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Entra:ClientId configuration is required.");
    }
}
