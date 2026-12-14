using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Authentication;
using QuotesApi.Options;

namespace QuotesApi.Extensions;

public static class AuthenticationExtensions
{
    // Expects AddQuotesOptions to have registered JwtOptions and EntraOptions.
    //
    // The bearer settings are built from the same validated IOptions<T> the
    // rest of the app injects, instead of reading the "Jwt" section a second
    // time with GetSection().Get<T>(). One source, one set of rules.
    // AddOptions<JwtBearerOptions>(scheme).Configure<IOptions<JwtOptions>>(...)
    // runs when the scheme is first used, after DI is built, so the options are
    // available (and validated) by then.
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services)
    {
        // The EntraJwt scheme downloads Entra's signing keys through this
        // resilient client, so the two are always registered together.
        services.AddEntraMetadataHttpClient();

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = AuthSchemeSelector.SmartScheme;
                options.DefaultChallengeScheme = AuthSchemeSelector.SmartScheme;
            })
            .AddPolicyScheme(AuthSchemeSelector.SmartScheme, AuthSchemeSelector.SmartScheme, _ => { })
            .AddJwtBearer(AuthSchemeSelector.InternalJwtScheme)
            .AddJwtBearer(AuthSchemeSelector.EntraJwtScheme);

        services.AddOptions<PolicySchemeOptions>(AuthSchemeSelector.SmartScheme)
            .Configure<IOptions<JwtOptions>>((options, jwt) =>
            {
                var internalIssuer = jwt.Value.Issuer;
                options.ForwardDefaultSelector = context =>
                    AuthSchemeSelector.Select(
                        context.Request.Headers.Authorization.ToString(),
                        internalIssuer);
            });

        // Startup values on purpose (IOptions, not IOptionsMonitor): changing the
        // signing key, issuer or audience needs a restart, so tokens are never
        // validated against a different key than the one they were signed with.
        services.AddOptions<JwtBearerOptions>(AuthSchemeSelector.InternalJwtScheme)
            .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(jwt.GetSigningKeyBytes()),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.Zero
                };
            });

        // Entra's OpenID metadata and signing keys are downloaded through the
        // "entra-metadata" client (ResilienceExtensions): retries with
        // exponential backoff, circuit breaker and timeouts. Without this,
        // JwtBearer creates its own plain HttpClient with none of them.
        services.AddOptions<JwtBearerOptions>(AuthSchemeSelector.EntraJwtScheme)
            .Configure<IOptions<EntraOptions>, IHttpClientFactory>((options, entraOptions, httpClientFactory) =>
            {
                var entra = entraOptions.Value;
                options.Backchannel = httpClientFactory.CreateClient(
                    ResilienceExtensions.EntraMetadataClient);
                options.Authority = entra.Authority;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = entra.Authority,
                    ValidateAudience = true,
                    ValidAudience = entra.ClientId,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true
                };
            });

        return services;
    }
}
