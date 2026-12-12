using QuotesApi.Models;

namespace QuotesApi.Services;

public enum RefreshTokenStatus
{
    NotFound,
    Revoked,
    Reused,
    Expired,
    Active
}

// Pure rules for refresh-token rotation and reuse detection.
// No database or clock access, so it can be unit tested directly.
public static class RefreshTokenPolicy
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public static RefreshTokenStatus Evaluate(RefreshToken? token, DateTime nowUtc)
    {
        if (token is null)
            return RefreshTokenStatus.NotFound;

        if (token.RevokedAt is not null)
        {
            // A revoked token that was replaced has been rotated already.
            // Presenting it again means someone else may hold a copy.
            return token.ReplacedByToken is null
                ? RefreshTokenStatus.Revoked
                : RefreshTokenStatus.Reused;
        }

        if (token.ExpiresAt <= nowUtc)
            return RefreshTokenStatus.Expired;

        return RefreshTokenStatus.Active;
    }

    public static int RevokeFamily(IEnumerable<RefreshToken> familyTokens, DateTime nowUtc)
    {
        var revoked = 0;

        foreach (var token in familyTokens.Where(t => t.RevokedAt is null))
        {
            token.RevokedAt = nowUtc;
            revoked++;
        }

        return revoked;
    }

    public static RefreshToken Rotate(RefreshToken current, string newTokenHash, DateTime nowUtc)
    {
        current.RevokedAt = nowUtc;
        current.ReplacedByToken = newTokenHash;

        return new RefreshToken
        {
            Token = newTokenHash,
            UserId = current.UserId,
            FamilyId = current.FamilyId,
            ExpiresAt = nowUtc.Add(Lifetime)
        };
    }
}
