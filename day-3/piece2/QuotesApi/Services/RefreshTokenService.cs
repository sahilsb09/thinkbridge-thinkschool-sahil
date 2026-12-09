using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Services;

public sealed class RefreshTokenService
{
    private readonly AppDbContext _dbContext;
    private readonly ILogger<RefreshTokenService> _logger;

    public RefreshTokenService(AppDbContext dbContext, ILogger<RefreshTokenService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public string GenerateRawToken()
    {
        return Base64UrlEncoder.Encode(
            RandomNumberGenerator.GetBytes(64));
    }

    public string HashToken(string rawToken)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(hash);
    }

    public async Task<string> CreateAsync(User user, Guid familyId)
    {
        var rawToken = GenerateRawToken();

        var refreshToken = new RefreshToken
        {
            Token = HashToken(rawToken),
            UserId = user.Id,
            FamilyId = familyId,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        _dbContext.RefreshTokens.Add(refreshToken);
        await _dbContext.SaveChangesAsync();

        return rawToken;
    }

    public async Task<(User User, string RefreshToken)?> RotateAsync(
        string rawToken,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var tokenHash = HashToken(rawToken);
        var refreshToken = await _dbContext.RefreshTokens
            .Include(rt => rt.User)
            .SingleOrDefaultAsync(rt => rt.Token == tokenHash, cancellationToken);

        if (refreshToken is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        if (refreshToken.RevokedAt is not null)
        {
            if (refreshToken.ReplacedByToken is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return null;
            }

            var now = DateTime.UtcNow;
            var activeFamilyTokens = await _dbContext.RefreshTokens
                .Where(rt => rt.FamilyId == refreshToken.FamilyId && rt.RevokedAt == null)
                .ToListAsync(cancellationToken);

            foreach (var activeToken in activeFamilyTokens)
            {
                activeToken.RevokedAt = now;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogWarning(
                "Refresh token reuse detected for family {FamilyId} and user {UserId}",
                refreshToken.FamilyId,
                refreshToken.UserId);

            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        if (refreshToken.ExpiresAt <= DateTime.UtcNow)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var newRawToken = GenerateRawToken();
        var newTokenHash = HashToken(newRawToken);
        var rotatedAt = DateTime.UtcNow;

        refreshToken.RevokedAt = rotatedAt;
        refreshToken.ReplacedByToken = newTokenHash;

        var newRefreshToken = new RefreshToken
        {
            Token = newTokenHash,
            UserId = refreshToken.UserId,
            FamilyId = refreshToken.FamilyId,
            ExpiresAt = rotatedAt.AddDays(7)
        };

        _dbContext.RefreshTokens.Add(newRefreshToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (refreshToken.User, newRawToken);
    }

    public async Task RevokeAsync(string rawToken, CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(rawToken);
        var refreshToken = await _dbContext.RefreshTokens
            .SingleOrDefaultAsync(rt => rt.Token == tokenHash, cancellationToken);

        if (refreshToken is null || refreshToken.RevokedAt is not null)
            return;

        refreshToken.RevokedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
