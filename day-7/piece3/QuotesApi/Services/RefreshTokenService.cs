using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Abstractions;
using QuotesApi.Data;
using QuotesApi.Models;
using QuotesApi.Options;
using QuotesApi.Telemetry;

namespace QuotesApi.Services;

// Scoped (one instance per request, like the DbContext it uses), so it can take
// IOptionsSnapshot: the options are read once when the request starts and stay
// the same for the whole request, while a changed appsettings.json applies to
// the next request.
public sealed class RefreshTokenService
{
    private readonly AppDbContext _dbContext;
    private readonly IClock _clock;
    private readonly ILogger<RefreshTokenService> _logger;
    private readonly TimeSpan _lifetime;

    public RefreshTokenService(
        AppDbContext dbContext,
        IClock clock,
        ILogger<RefreshTokenService> logger,
        IOptionsSnapshot<JwtOptions> jwtOptions)
    {
        _dbContext = dbContext;
        _clock = clock;
        _logger = logger;
        _lifetime = jwtOptions.Value.RefreshTokenLifetime;
    }

    private DateTime UtcNow => _clock.UtcNow.UtcDateTime;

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
            ExpiresAt = UtcNow.Add(_lifetime)
        };

        _dbContext.RefreshTokens.Add(refreshToken);
        await _dbContext.SaveChangesAsync();

        return rawToken;
    }

    public async Task<(User User, string RefreshToken)?> RotateAsync(
        string rawToken,
        CancellationToken cancellationToken)
    {
        // Custom span: the EF spans inside show the SQL, this one shows the
        // decision (active / reused / expired / ...) that the SQL served.
        using var activity = QuotesTelemetry.Source.StartActivity(
            QuotesTelemetry.Spans.RotateRefreshToken);

        // Default isolation (READ COMMITTED). Serializable deadlocked on
        // SQL Server when two requests rotated the same token at once;
        // the RevokedAt concurrency token now guards the race instead.
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(
            cancellationToken);

        var tokenHash = HashToken(rawToken);
        var refreshToken = await _dbContext.RefreshTokens
            .Include(rt => rt.User)
            .SingleOrDefaultAsync(rt => rt.Token == tokenHash, cancellationToken);

        var now = UtcNow;
        var status = RefreshTokenPolicy.Evaluate(refreshToken, now);

        activity?.SetTag(QuotesTelemetry.Tags.RefreshTokenStatus, status.ToString());
        if (refreshToken is not null)
        {
            activity?.SetTag(QuotesTelemetry.Tags.UserId, refreshToken.UserId);
            activity?.SetTag(QuotesTelemetry.Tags.TokenFamilyId, refreshToken.FamilyId);
        }

        if (status == RefreshTokenStatus.Reused)
        {
            // A span event marks the moment inside the span, like a log line
            // attached to the trace.
            activity?.AddEvent(new ActivityEvent("refresh-token-reuse-detected"));

            var activeFamilyTokens = await _dbContext.RefreshTokens
                .Where(rt => rt.FamilyId == refreshToken!.FamilyId && rt.RevokedAt == null)
                .ToListAsync(cancellationToken);

            RefreshTokenPolicy.RevokeFamily(activeFamilyTokens, now);

            if (!await TrySaveChangesAsync(cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return null;
            }

            _logger.LogWarning(
                "Refresh token reuse detected for family {FamilyId} and user {UserId}",
                refreshToken!.FamilyId,
                refreshToken.UserId);

            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        if (status != RefreshTokenStatus.Active)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var newRawToken = GenerateRawToken();
        var newRefreshToken = RefreshTokenPolicy.Rotate(
            refreshToken!, HashToken(newRawToken), now, _lifetime);

        _dbContext.RefreshTokens.Add(newRefreshToken);

        if (!await TrySaveChangesAsync(cancellationToken))
        {
            // Another request rotated or revoked this token first.
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        await transaction.CommitAsync(cancellationToken);

        return (refreshToken!.User, newRawToken);
    }

    private async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            _logger.LogInformation(
                "Refresh token was changed by a concurrent request; rejecting this one.");
            return false;
        }
    }

    public async Task RevokeAsync(string rawToken, CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(rawToken);
        var refreshToken = await _dbContext.RefreshTokens
            .SingleOrDefaultAsync(rt => rt.Token == tokenHash, cancellationToken);

        if (refreshToken is null || refreshToken.RevokedAt is not null)
            return;

        refreshToken.RevokedAt = UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
