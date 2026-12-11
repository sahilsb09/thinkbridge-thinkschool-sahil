using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Data;
using QuotesApi.Extensions;
using QuotesApi.Models;
using QuotesApi.Options;
using QuotesApi.Services;

namespace QuotesApi.Tests;

public sealed class AuthenticationIntegrationTestHost : IAsyncDisposable
{
    private const string InternalIssuer = "https://thinkschool.test/internal";
    private const string InternalAudience = "thinkschool-test-client";
    private const string InternalSigningKey =
        "0123456789abcdef0123456789abcdef";
    private const string EntraTenantId =
        "11111111-2222-3333-4444-555555555555";
    private const string EntraClientId =
        "66666666-7777-8888-9999-000000000000";
    private const string EntraKeyId = "integration-test-entra-key";

    private readonly WebApplication _app;
    private readonly SqliteConnection _connection;
    private readonly RSA _entraRsa;
    private readonly RsaSecurityKey _entraSigningKey;

    public HttpClient Client { get; }

    private AuthenticationIntegrationTestHost(
        WebApplication app,
        SqliteConnection connection,
        RSA entraRsa,
        RsaSecurityKey entraSigningKey)
    {
        _app = app;
        _connection = connection;
        _entraRsa = entraRsa;
        _entraSigningKey = entraSigningKey;
        Client = app.GetTestClient();
    }

    public static async Task<AuthenticationIntegrationTestHost> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        RSA? entraRsa = null;
        WebApplication? app = null;
        var ownershipTransferred = false;

        try
        {
            await connection.OpenAsync();

            var rsa = RSA.Create(2048);
            entraRsa = rsa;
            var entraSigningKey = new RsaSecurityKey(rsa)
            {
                KeyId = EntraKeyId
            };

            var entraAuthority =
                $"https://login.microsoftonline.com/{EntraTenantId}/v2.0";
            var entraConfiguration = new OpenIdConnectConfiguration
            {
                Issuer = entraAuthority
            };
            entraConfiguration.SigningKeys.Add(entraSigningKey);

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Jwt:SigningKey"] = Convert.ToBase64String(
                        Encoding.UTF8.GetBytes(InternalSigningKey)),
                    ["Jwt:Issuer"] = InternalIssuer,
                    ["Jwt:Audience"] = InternalAudience,
                    ["Jwt:AccessTokenLifetime"] = "00:10:00",
                    ["Jwt:RefreshTokenLifetime"] = "7.00:00:00",
                    ["Entra:TenantId"] = EntraTenantId,
                    ["Entra:ClientId"] = EntraClientId
                });

            builder.Services.AddDbContext<AppDbContext>(
                options => options.UseSqlite(connection));
            builder.Services.AddQuotesOptions(builder.Configuration);
            builder.Services.AddSingleton<ITokenService, TokenService>();
            builder.Services.AddScoped<RefreshTokenService>();
            builder.Services.AddSingleton<QuotesApi.Abstractions.IClock, SystemClock>();

            builder.Services.AddJwtAuthentication();
            builder.Services.Configure<JwtBearerOptions>(
                "EntraJwt",
                options =>
                {
                    options.ConfigurationManager =
                        new StaticConfigurationManager<OpenIdConnectConfiguration>(
                            entraConfiguration);
                });
            builder.Services.AddAuthorization();

            app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();

            app.MapAuthEndpoints();
            app.MapGet(
                "/__test/auth",
                (ClaimsPrincipal principal) => Results.Ok(new
                {
                    IsAuthenticated =
                        principal.Identity?.IsAuthenticated ?? false,
                    Subject =
                        principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
                }))
                .RequireAuthorization();

            await using (var scope = app.Services.CreateAsyncScope())
            {
                var dbContext =
                    scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await dbContext.Database.EnsureCreatedAsync();
            }

            await app.StartAsync();

            var host = new AuthenticationIntegrationTestHost(
                app,
                connection,
                rsa,
                entraSigningKey);
            ownershipTransferred = true;
            return host;
        }
        finally
        {
            if (!ownershipTransferred)
            {
                try
                {
                    if (app is not null)
                        await app.DisposeAsync();
                }
                finally
                {
                    try
                    {
                        await connection.DisposeAsync();
                    }
                    finally
                    {
                        entraRsa?.Dispose();
                    }
                }
            }
        }
    }

    public async Task<int> CreateUserAsync(string email, string password)
    {
        return await WithDbContextAsync(async dbContext =>
        {
            var user = new User
            {
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password)
            };

            dbContext.Users.Add(user);
            await dbContext.SaveChangesAsync();
            return user.Id;
        });
    }

    public async Task<TResult> WithDbContextAsync<TResult>(
        Func<AppDbContext, Task<TResult>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        await using var scope = _app.Services.CreateAsyncScope();
        var dbContext =
            scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await operation(dbContext);
    }

    public string CreateInternalToken(int userId, DateTime expiresAtUtc)
    {
        var now = DateTime.UtcNow;
        var expires = expiresAtUtc;
        var notBefore = expires < now
            ? expires.AddMinutes(-1)
            : now.AddMinutes(-1);
        var signingKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(InternalSigningKey));
        var credentials = new SigningCredentials(
            signingKey,
            SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Email, "internal-user@example.test")
        };
        var token = new JwtSecurityToken(
            issuer: InternalIssuer,
            audience: InternalAudience,
            claims: claims,
            notBefore: notBefore,
            expires: expires,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public string CreateEntraToken(
        SecurityKey? signingKey = null,
        DateTime? expiresAtUtc = null)
    {
        var now = DateTime.UtcNow;
        var expires = expiresAtUtc ?? now.AddMinutes(10);
        var notBefore = expires < now
            ? expires.AddMinutes(-1)
            : now.AddMinutes(-1);
        var credentials = new SigningCredentials(
            signingKey ?? _entraSigningKey,
            SecurityAlgorithms.RsaSha256);
        var claims = new[]
        {
            new Claim("sub", "entra-integration-test-user"),
            new Claim("name", "Entra Integration Test User")
        };
        var token = new JwtSecurityToken(
            issuer: $"https://login.microsoftonline.com/{EntraTenantId}/v2.0",
            audience: EntraClientId,
            claims: claims,
            notBefore: notBefore,
            expires: expires,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();

        try
        {
            await _app.DisposeAsync();
        }
        finally
        {
            try
            {
                await _connection.DisposeAsync();
            }
            finally
            {
                _entraRsa.Dispose();
            }
        }
    }
}
