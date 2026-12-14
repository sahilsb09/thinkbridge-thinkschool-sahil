using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Data;

namespace Quotes.Tests.Integration;

// /health checks the app and its database; /health/live only the process.
// Neither needs a token: platforms call them without credentials.
[Collection(SqlServerCollection.Name)]
public sealed class HealthEndpointsTests(SqlServerContainerFixture sqlServer)
{
    [Fact]
    public async Task Health_WhenDatabaseIsReachable_ReturnsHealthyWithoutAToken()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/health");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task Live_ReturnsHealthyWithoutAToken()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/health/live");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task WhenDatabaseIsGone_HealthIsUnhealthyButLiveStaysHealthy()
    {
        // Arrange: start the app normally, then delete its database.
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.EnsureDeletedAsync();
        }

        // Act
        var health = await client.GetAsync("/health");
        var live = await client.GetAsync("/health/live");

        // Assert: the database check fails, the process check does not.
        health.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await health.Content.ReadAsStringAsync()).Should().Be("Unhealthy");

        live.StatusCode.Should().Be(HttpStatusCode.OK,
            "a database outage must not make the platform restart the container");
    }
}
