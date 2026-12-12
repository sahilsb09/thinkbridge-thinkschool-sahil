using QuotesApi.Models;
using QuotesApi.Services;

namespace Quotes.Tests.Unit.Services;

public sealed class RefreshTokenPolicyTests
{
    [Fact]
    public void Evaluate_WithNullToken_ReturnsNotFound()
    {
        // Arrange
        RefreshToken? token = null;
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

        // Act
        var status = RefreshTokenPolicy.Evaluate(token, now);

        // Assert
        status.Should().Be(RefreshTokenStatus.NotFound);
    }

    [Fact]
    public void Evaluate_WithUnrevokedUnexpiredToken_ReturnsActive()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var token = new RefreshToken { ExpiresAt = now.AddDays(1) };

        // Act
        var status = RefreshTokenPolicy.Evaluate(token, now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Active);
    }

    [Fact]
    public void Evaluate_WithExpiryInThePast_ReturnsExpired()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var token = new RefreshToken { ExpiresAt = now.AddMinutes(-1) };

        // Act
        var status = RefreshTokenPolicy.Evaluate(token, now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Expired);
    }

    [Fact]
    public void Evaluate_WithExpiryExactlyNow_ReturnsExpired()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var token = new RefreshToken { ExpiresAt = now };

        // Act
        var status = RefreshTokenPolicy.Evaluate(token, now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Expired);
    }

    [Fact]
    public void Evaluate_WithRotatedTokenPresentedAgain_ReturnsReused()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var token = new RefreshToken
        {
            ExpiresAt = now.AddDays(6),
            RevokedAt = now.AddMinutes(-5),
            ReplacedByToken = "NEW-HASH"
        };

        // Act
        var status = RefreshTokenPolicy.Evaluate(token, now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Reused);
    }

    [Fact]
    public void Evaluate_WithRotatedTokenThatHasAlsoExpired_ReturnsReused()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var token = new RefreshToken
        {
            ExpiresAt = now.AddDays(-1),
            RevokedAt = now.AddDays(-2),
            ReplacedByToken = "NEW-HASH"
        };

        // Act
        var status = RefreshTokenPolicy.Evaluate(token, now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Reused, "reuse must win over expiry so the family still gets revoked");
    }

    [Fact]
    public void Evaluate_WithLoggedOutToken_ReturnsRevoked()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var token = new RefreshToken
        {
            ExpiresAt = now.AddDays(6),
            RevokedAt = now.AddMinutes(-5),
            ReplacedByToken = null
        };

        // Act
        var status = RefreshTokenPolicy.Evaluate(token, now);

        // Assert
        status.Should().Be(RefreshTokenStatus.Revoked);
    }

    [Fact]
    public void RevokeFamily_WithMixedTokens_RevokesOnlyActiveTokensAtGivenTime()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var earlierRevocation = now.AddHours(-3);
        var alreadyRevoked = new RefreshToken { Token = "A", RevokedAt = earlierRevocation };
        var activeOne = new RefreshToken { Token = "B" };
        var activeTwo = new RefreshToken { Token = "C" };

        // Act
        var revokedCount = RefreshTokenPolicy.RevokeFamily(
            [alreadyRevoked, activeOne, activeTwo], now);

        // Assert
        revokedCount.Should().Be(2);
        activeOne.RevokedAt.Should().Be(now);
        activeTwo.RevokedAt.Should().Be(now);
        alreadyRevoked.RevokedAt.Should().Be(earlierRevocation);
    }

    [Fact]
    public void Rotate_WithActiveToken_RevokesCurrentAndLinksReplacement()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var current = new RefreshToken { Token = "OLD-HASH", ExpiresAt = now.AddDays(3) };

        // Act
        RefreshTokenPolicy.Rotate(current, "NEW-HASH", now, TimeSpan.FromDays(7));

        // Assert
        current.RevokedAt.Should().Be(now);
        current.ReplacedByToken.Should().Be("NEW-HASH");
    }

    [Fact]
    public void Rotate_WithActiveToken_IssuesTokenInSameFamilyExpiringAfterLifetime()
    {
        // Arrange
        var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var familyId = Guid.NewGuid();
        var current = new RefreshToken
        {
            Token = "OLD-HASH",
            UserId = 42,
            FamilyId = familyId,
            ExpiresAt = now.AddDays(3)
        };

        // Act
        // The lifetime comes from Jwt:RefreshTokenLifetime; any value works here.
        var replacement = RefreshTokenPolicy.Rotate(current, "NEW-HASH", now, TimeSpan.FromDays(10));

        // Assert
        replacement.Token.Should().Be("NEW-HASH");
        replacement.UserId.Should().Be(42);
        replacement.FamilyId.Should().Be(familyId);
        replacement.ExpiresAt.Should().Be(now.AddDays(10));
        replacement.RevokedAt.Should().BeNull();
    }
}
