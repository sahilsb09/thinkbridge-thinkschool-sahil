using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Options;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

// Configuration as the real Program.cs wires it: the real appsettings.json,
// AddQuotesOptions, ValidateOnStart.
[Collection(SqlServerCollection.Name)]
public sealed class ConfigurationTests(SqlServerContainerFixture sqlServer)
{
    [Fact]
    public async Task RealAppSettings_BindToTypedOptions()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());

        // Act
        var jwt = factory.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var paging = factory.Services.GetRequiredService<IOptions<PagingOptions>>().Value;

        // Assert: the strings in appsettings.json arrive as typed values.
        jwt.Issuer.Should().Be("QuotesApi");
        jwt.Audience.Should().Be("QuotesApiClient");
        jwt.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(15));
        jwt.RefreshTokenLifetime.Should().Be(TimeSpan.FromDays(7));
        jwt.SigningKey.Should().Be(QuotesApiFactory.JwtSigningKey, "the secret is supplied outside appsettings");
        paging.MaxPageSize.Should().Be(100);
    }

    [Fact]
    public async Task HigherPrioritySource_OverridesAppSettings()
    {
        // Arrange: UseSetting sits above appsettings.json, like an environment
        // variable or an App Service setting would in Azure.
        await using var factory = new QuotesApiFactory(
            sqlServer.CreateDatabaseConnectionString(),
            settings: new Dictionary<string, string> { ["Jwt:AccessTokenLifetime"] = "00:02:00" });
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");
        var client = factory.CreateClient();

        // Act
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });

        // Assert: the issued token follows the overriding value.
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await login.Content.ReadFromJsonAsync<Dictionary<string, object>>();
        body!["expires_in"].ToString().Should().Be("120");
    }

    [Theory]
    [InlineData("Jwt:SigningKey", "", "Jwt:SigningKey is required")]
    [InlineData("Jwt:SigningKey", "dG9vLXNob3J0", "at least 32 bytes")]
    [InlineData("Jwt:AccessTokenLifetime", "00:00:00", "Jwt:AccessTokenLifetime must be greater than zero")]
    [InlineData("Paging:MaxPageSize", "0", "MaxPageSize")]
    public async Task InvalidConfiguration_StopsTheAppAtStartup(string key, string value, string expected)
    {
        // Arrange
        await using var factory = new QuotesApiFactory(
            sqlServer.CreateDatabaseConnectionString(),
            settings: new Dictionary<string, string> { [key] = value });

        // Act: creating the client starts the app.
        var act = () => factory.CreateClient();

        // Assert
        act.Should().Throw<OptionsValidationException>()
            .Which.Message.Should().Contain(expected);
    }

    [Fact]
    public async Task MaxPageSize_ComesFromConfiguration()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(
            sqlServer.CreateDatabaseConnectionString(),
            settings: new Dictionary<string, string> { ["Paging:MaxPageSize"] = "5" });
        var client = factory.CreateClient();

        // Act
        var allowed = await client.GetAsync("/api/quotes?page=1&size=5");
        var tooBig = await client.GetAsync("/api/quotes?page=1&size=6");

        // Assert
        allowed.StatusCode.Should().Be(HttpStatusCode.OK);
        tooBig.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await tooBig.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        problem!.Errors["size"].Should().Contain("Size must be between 1 and 5.");
    }

    [Fact]
    public async Task ServiceLifetimes_MatchTheOptionsInterfaceEachOneUses()
    {
        // TokenService takes IOptionsMonitor, so it can be a singleton;
        // RefreshTokenService takes IOptionsSnapshot, so it must stay scoped.
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());

        var first = factory.Services.GetRequiredService<ITokenService>();
        var second = factory.Services.GetRequiredService<ITokenService>();
        first.Should().BeSameAs(second);

        await using var scopeA = factory.Services.CreateAsyncScope();
        await using var scopeB = factory.Services.CreateAsyncScope();
        scopeA.ServiceProvider.GetRequiredService<RefreshTokenService>()
            .Should().NotBeSameAs(scopeB.ServiceProvider.GetRequiredService<RefreshTokenService>());
    }
}
