using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using QuotesApi.Abstractions;
using QuotesApi.Data;

namespace Quotes.Tests.Integration.Infrastructure;

// Boots the real QuotesApi Program in memory against a real SQL Server
// database inside the Testcontainers container.
// Replaced: the connection string, IClock (FakeClock) and Entra's OpenID
// metadata (no network calls). Everything else is real, including the
// app's own AddDbContext/UseSqlServer registration and startup migrations.
//
// Optional knobs, for the few tests that need them:
//   environment       - "Development" runs Program's dev-only startup code.
//   settings          - extra configuration values (e.g. SeedUser:Password).
//   configureServices - swap a real service for a test double.
public sealed class QuotesApiFactory(
    string connectionString,
    string environment = "Testing",
    IReadOnlyDictionary<string, string>? settings = null,
    Action<IServiceCollection>? configureServices = null)
    : WebApplicationFactory<Program>
{
    // 32+ bytes, Base64-encoded, as AddJwtAuthentication requires.
    public static readonly string JwtSigningKey = Convert.ToBase64String(
        "integration-tests-signing-key-0123456789"u8.ToArray());

    public FakeClock Clock { get; } = new(DateTimeOffset.UtcNow);

    // False when startup failed (e.g. a test feeding invalid configuration):
    // then no database was created, and there is nothing to clean up.
    private bool _started;

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        _started = true;
        return host;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Default "Testing", not "Development": Development runs
        // DevelopmentUserSeeder, which needs a SeedUser:Password setting.
        builder.UseEnvironment(environment);

        // UseSetting is applied before Program.cs reads configuration.
        builder.UseSetting("ConnectionStrings:QuotesDb", connectionString);
        builder.UseSetting("Jwt:SigningKey", JwtSigningKey);

        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
            builder.UseSetting(key, value);

        builder.ConfigureTestServices(services =>
        {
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

            configureServices?.Invoke(services);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        // Drop this test's database so the shared container stays small.
        if (_started)
        {
            await using var scope = Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.EnsureDeletedAsync();
        }

        await base.DisposeAsync();
    }
}
