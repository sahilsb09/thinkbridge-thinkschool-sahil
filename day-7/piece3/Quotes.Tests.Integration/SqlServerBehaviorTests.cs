using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Data;

namespace Quotes.Tests.Integration;

// Behaviour that differs between SQLite and SQL Server.
// These are the bugs in-memory SQLite tests cannot see.
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerBehaviorTests(SqlServerContainerFixture sqlServer)
{
    [Fact]
    public async Task Refresh_WithSameTokenSentConcurrently_NeverReturnsServerError()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });
        var tokens = await login.Content.ReadFromJsonAsync<TokensDto>();

        // Act: two refreshes of the same token at the same moment
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            client.PostAsJsonAsync("/api/auth/refresh", new { refresh_token = tokens!.RefreshToken })));

        // Assert
        var statuses = responses.Select(r => r.StatusCode).ToList();
        statuses.Should().NotContain(HttpStatusCode.InternalServerError);
        statuses.Should().ContainSingle(s => s == HttpStatusCode.OK,
            "exactly one caller may rotate a refresh token");
    }

    [Fact]
    public async Task Login_WithEmailInDifferentCase_Succeeds()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "Alice.Smith@Example.com", "Correct-Horse-1");

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice.smith@EXAMPLE.COM", password = "Correct-Horse-1" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RefreshToken_ExpiresAt_RoundTripsWithFullPrecision()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");
        var expectedExpiry = factory.Clock.UtcNow.UtcDateTime.AddDays(7);

        // Act
        await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });

        // Assert
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.RefreshTokens.AsNoTracking().SingleAsync();
        stored.ExpiresAt.Ticks.Should().Be(expectedExpiry.Ticks,
            "datetime2(7) keeps every tick; the legacy datetime type would round to ~3 ms");
        stored.ExpiresAt.Kind.Should().Be(DateTimeKind.Unspecified,
            "SQL Server does not store DateTimeKind, so UTC must be a convention");
    }
}
