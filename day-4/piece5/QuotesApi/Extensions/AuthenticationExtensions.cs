using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Authentication;
using QuotesApi.Options;

namespace QuotesApi.Extensions;

public static class AuthenticationExtensions
{
    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var jwtOptions = configuration
            .GetSection(JwtOptions.SectionName)
            .Get<JwtOptions>();

        // Throws on missing or weak settings, so the app fails at startup.
        var signingKeyBytes = AuthOptionsValidator.ValidateJwt(jwtOptions);

        var entraOptions = configuration
            .GetSection(EntraOptions.SectionName)
            .Get<EntraOptions>();

        AuthOptionsValidator.ValidateEntra(entraOptions);

        var internalIssuer = jwtOptions!.Issuer;
        var entraAuthority =
            $"https://login.microsoftonline.com/{entraOptions!.TenantId}/v2.0";

        var signingKey = new SymmetricSecurityKey(signingKeyBytes);

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = AuthSchemeSelector.SmartScheme;
                options.DefaultChallengeScheme = AuthSchemeSelector.SmartScheme;
            })
            .AddPolicyScheme(AuthSchemeSelector.SmartScheme, AuthSchemeSelector.SmartScheme, options =>
            {
                options.ForwardDefaultSelector = context =>
                    AuthSchemeSelector.Select(
                        context.Request.Headers.Authorization.ToString(),
                        internalIssuer);
            })
            .AddJwtBearer(AuthSchemeSelector.InternalJwtScheme, options =>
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
            .AddJwtBearer(AuthSchemeSelector.EntraJwtScheme, options =>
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

        return services;
    }
}
