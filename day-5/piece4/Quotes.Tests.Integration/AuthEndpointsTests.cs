using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Data;

namespace Quotes.Tests.Integration;

[Collection(SqlServerCollection.Name)]
public sealed class AuthEndpointsTests(SqlServerContainerFixture sqlServer)
{
    // ---------- POST /api/auth/login ----------

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsAccessAndRefreshTokens()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "ALICE@example.com", password = "Correct-Horse-1" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await response.Content.ReadFromJsonAsync<TokensDto>();
        tokens!.AccessToken.Should().NotBeNullOrWhiteSpace();
        tokens.RefreshToken.Should().NotBeNullOrWhiteSpace();
        tokens.ExpiresIn.Should().Be(15 * 60);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "wrong-password" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_ThenCallProtectedEndpoint_AcceptsIssuedAccessToken()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var user = await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");
        var quote = await TestData.SeedQuoteAsync(factory, "Seneca", "A memorable quote.", user.Id.ToString());
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });
        var tokens = await login.Content.ReadFromJsonAsync<TokensDto>();
        client.DefaultRequestHeaders.Authorization = TestAuth.Bearer(tokens!.AccessToken);

        // Act
        var response = await client.DeleteAsync($"/api/quotes/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // ---------- POST /api/auth/refresh ----------

    [Fact]
    public async Task Refresh_WithActiveToken_ReturnsRotatedRefreshToken()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });
        var original = await login.Content.ReadFromJsonAsync<TokensDto>();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/refresh",
            new { refresh_token = original!.RefreshToken });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = await response.Content.ReadFromJsonAsync<TokensDto>();
        rotated!.RefreshToken.Should().NotBe(original.RefreshToken);
    }

    [Fact]
    public async Task Refresh_WithReusedToken_ReturnsUnauthorizedAndRevokesFamily()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });
        var original = await login.Content.ReadFromJsonAsync<TokensDto>();
        var firstRefresh = await client.PostAsJsonAsync("/api/auth/refresh",
            new { refresh_token = original!.RefreshToken });
        var rotated = await firstRefresh.Content.ReadFromJsonAsync<TokensDto>();

        // Act
        var reuse = await client.PostAsJsonAsync("/api/auth/refresh",
            new { refresh_token = original.RefreshToken });

        // Assert
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var rotatedAfterReuse = await client.PostAsJsonAsync("/api/auth/refresh",
            new { refresh_token = rotated!.RefreshToken });
        rotatedAfterReuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized,
            "reuse detection must revoke every token in the family");
    }

    [Fact]
    public async Task Refresh_AfterRefreshTokenLifetime_ReturnsUnauthorized()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });
        var tokens = await login.Content.ReadFromJsonAsync<TokensDto>();
        factory.Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromSeconds(1));

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/refresh",
            new { refresh_token = tokens!.RefreshToken });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- POST /api/auth/logout ----------

    [Fact]
    public async Task Logout_WithRefreshToken_ReturnsNoContentAndBlocksRefresh()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });
        var tokens = await login.Content.ReadFromJsonAsync<TokensDto>();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/logout",
            new { refresh_token = tokens!.RefreshToken });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var refreshAfterLogout = await client.PostAsJsonAsync("/api/auth/refresh",
            new { refresh_token = tokens.RefreshToken });
        refreshAfterLogout.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_Twice_ReturnsNoContentAndKeepsOriginalRevocationTime()
    {
        // Arrange: a user double-clicks "log out", or a client retries.
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });
        var tokens = await login.Content.ReadFromJsonAsync<TokensDto>();
        var loggedOutAt = factory.Clock.UtcNow.UtcDateTime;
        await client.PostAsJsonAsync("/api/auth/logout",
            new { refresh_token = tokens!.RefreshToken });
        factory.Clock.Advance(TimeSpan.FromHours(1));

        // Act
        var secondLogout = await client.PostAsJsonAsync("/api/auth/logout",
            new { refresh_token = tokens.RefreshToken });

        // Assert
        secondLogout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.RefreshTokens.SingleAsync();
        stored.RevokedAt.Should().BeCloseTo(loggedOutAt, TimeSpan.FromMilliseconds(1),
            "a repeated logout must not rewrite when the token was revoked");
    }

    [Fact]
    public async Task Logout_WithUnknownToken_ReturnsNoContent()
    {
        // Arrange: logout must not reveal whether a token ever existed.
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/logout",
            new { refresh_token = "never-issued-token" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
