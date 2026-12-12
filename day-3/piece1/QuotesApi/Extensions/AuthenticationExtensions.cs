using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Options;

namespace QuotesApi.Extensions;

public static class AuthenticationExtensions
{
    private const string InternalJwtScheme = "InternalJwt";
    private const string EntraJwtScheme = "EntraJwt";
    private const string SmartScheme = "Smart";

    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var jwtOptions = configuration
            .GetSection(JwtOptions.SectionName)
            .Get<JwtOptions>();

        if (jwtOptions is null)
        {
            throw new InvalidOperationException(
                "Jwt configuration is required.");
        }

        if (string.IsNullOrWhiteSpace(jwtOptions.Key))
        {
            throw new InvalidOperationException(
                "Jwt:Key configuration is required.");
        }

        byte[] signingKeyBytes;

        try
        {
            signingKeyBytes = Convert.FromBase64String(jwtOptions.Key);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException(
                "Jwt:Key must be a valid Base64-encoded signing key.");
        }

        if (signingKeyBytes.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:Key must decode to at least 32 bytes for HS256.");
        }

        if (string.IsNullOrWhiteSpace(jwtOptions.Issuer))
            throw new InvalidOperationException("Jwt:Issuer configuration is required.");

        if (string.IsNullOrWhiteSpace(jwtOptions.Audience))
            throw new InvalidOperationException("Jwt:Audience configuration is required.");

        if (jwtOptions.AccessTokenMinutes <= 0)
            throw new InvalidOperationException("Jwt:AccessTokenMinutes must be greater than zero.");

        var entraOptions = configuration
            .GetSection(EntraOptions.SectionName)
            .Get<EntraOptions>();

        if (entraOptions is null)
            throw new InvalidOperationException("Entra configuration is required.");

        if (string.IsNullOrWhiteSpace(entraOptions.TenantId))
            throw new InvalidOperationException("Entra:TenantId configuration is required.");

        if (string.IsNullOrWhiteSpace(entraOptions.ClientId))
            throw new InvalidOperationException("Entra:ClientId configuration is required.");

        var entraAuthority =
            $"https://login.microsoftonline.com/{entraOptions.TenantId}/v2.0";

        var signingKey = new SymmetricSecurityKey(
            signingKeyBytes);

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = SmartScheme;
                options.DefaultChallengeScheme = SmartScheme;
            })
            .AddPolicyScheme(SmartScheme, SmartScheme, options =>
            {
                options.ForwardDefaultSelector = context =>
                    SelectScheme(context, jwtOptions.Issuer);
            })
            .AddJwtBearer(InternalJwtScheme, options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtOptions.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey,
                    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                    ClockSkew = TimeSpan.Zero
                };
            })
            .AddJwtBearer(EntraJwtScheme, options =>
            {
                options.Authority = entraAuthority;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = entraAuthority,
                    ValidateAudience = true,
                    ValidAudience = entraOptions.ClientId,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true
                };
            });

        services.AddAuthorization();

        return services;
    }

    private static string SelectScheme(HttpContext context, string internalIssuer)
    {
        var authorization = context.Request.Headers.Authorization.ToString();

        if (!AuthenticationHeaderValue.TryParse(authorization, out var header)
            || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(header.Parameter))
        {
            return EntraJwtScheme;
        }

        var tokenHandler = new JwtSecurityTokenHandler();
        if (!tokenHandler.CanReadToken(header.Parameter))
            return EntraJwtScheme;

        try
        {
            var issuer = tokenHandler.ReadJwtToken(header.Parameter).Issuer;
            return string.Equals(issuer, internalIssuer, StringComparison.Ordinal)
                ? InternalJwtScheme
                : EntraJwtScheme;
        }
        catch (ArgumentException)
        {
            return EntraJwtScheme;
        }
        catch (FormatException)
        {
            return EntraJwtScheme;
        }
        catch (JsonException)
        {
            return EntraJwtScheme;
        }
        catch (SecurityTokenException)
        {
            return EntraJwtScheme;
        }
    }
}
