using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Abstractions;
using QuotesApi.Models;
using QuotesApi.Options;

namespace QuotesApi.Services;

public interface ITokenService
{
    (string AccessToken, int ExpiresIn)
        GenerateAccessToken(User user);
}

// Registered as a singleton: it holds no per-request state.
//
// A singleton lives for the whole app, so it cannot take IOptionsSnapshot
// (scoped, one value per request). IOptionsMonitor is the singleton-safe way
// to see changed configuration: CurrentValue is read on every call, so a new
// Jwt:AccessTokenLifetime in appsettings.json applies to the next token
// without a restart.
public sealed class TokenService : ITokenService, IDisposable
{
    private readonly IOptionsMonitor<JwtOptions> _jwtOptions;
    private readonly IClock _clock;
    private readonly IDisposable? _changeSubscription;

    public TokenService(
        IOptionsMonitor<JwtOptions> jwtOptions,
        IClock clock,
        ILogger<TokenService> logger)
    {
        _jwtOptions = jwtOptions;
        _clock = clock;

        // OnChange: a notification when the section is reloaded. Logged so a
        // config change in production shows up in the logs.
        _changeSubscription = jwtOptions.OnChange(changed =>
            logger.LogInformation(
                "Jwt options reloaded; access token lifetime is now {AccessTokenLifetime}",
                changed.AccessTokenLifetime));
    }

    public (string AccessToken, int ExpiresIn)
        GenerateAccessToken(User user)
    {
        // Read once per call, so every value in this token comes from the same
        // version of the configuration.
        var jwt = _jwtOptions.CurrentValue;

        var now = _clock.UtcNow.UtcDateTime;
        var expiresAt = now.Add(jwt.AccessTokenLifetime);
        var signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(jwt.GetSigningKeyBytes()),
            SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email)
        };

        var token = new JwtSecurityToken(
            issuer: jwt.Issuer,
            audience: jwt.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: signingCredentials);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        var expiresIn = (int)jwt.AccessTokenLifetime.TotalSeconds;

        return (accessToken, expiresIn);
    }

    public void Dispose() => _changeSubscription?.Dispose();
}
