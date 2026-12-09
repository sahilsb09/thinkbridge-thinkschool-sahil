using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using QuotesApi.Abstractions;
using QuotesApi.Data;

namespace Quotes.Tests.Integration.Infrastructure;

// Boots the real QuotesApi Program in memory.
// Replaced: the database (fresh in-memory SQLite), IClock (FakeClock)
// and Entra's OpenID metadata (no network calls). Everything else is real.
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    // 32+ bytes, Base64-encoded, as AddJwtAuthentication requires.
    public static readonly string JwtSigningKey = Convert.ToBase64String(
        "integration-tests-signing-key-0123456789"u8.ToArray());

    // An in-memory SQLite database lives only while its connection is open,
    // so the factory owns one open connection for its whole lifetime.
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public QuotesApiFactory()
    {
        _connection.Open();
    }

    public FakeClock Clock { get; } = new(DateTimeOffset.UtcNow);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not "Development": that would run DevelopmentUserSeeder,
        // which needs a SeedUser:Password secret.
        builder.UseEnvironment("Testing");

        // UseSetting is applied before Program.cs reads configuration.
        builder.UseSetting("Jwt:Key", JwtSigningKey);

        builder.ConfigureTestServices(services =>
        {
            // Swap the file database for this factory's in-memory one.
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);

            // Entra would otherwise download its signing keys from
            // login.microsoftonline.com. Tests must not touch the network.
            services.PostConfigure<JwtBearerOptions>("EntraJwt", options =>
            {
                options.ConfigurationManager =
                    new StaticConfigurationManager<OpenIdConnectConfiguration>(
                        new OpenIdConnectConfiguration());
            });
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
