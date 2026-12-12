using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Data;

namespace Quotes.Tests.Integration;

public sealed class MigrationTests
{
    [Fact]
    public async Task Startup_WithFreshDatabase_AppliesAllMigrations()
    {
        // Arrange
        await using var factory = new QuotesApiFactory();
        _ = factory.CreateClient(); // starts the app, which runs ApplyMigrationsAsync

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Act
        var applied = await db.Database.GetAppliedMigrationsAsync();
        var pending = await db.Database.GetPendingMigrationsAsync();

        // Assert
        applied.Should().BeEquivalentTo(db.Database.GetMigrations());
        pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Startup_WithFreshDatabase_CreatesEveryTable()
    {
        // Arrange
        await using var factory = new QuotesApiFactory();
        _ = factory.CreateClient();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Act
        var tables = await db.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table'")
            .ToListAsync();

        // Assert
        tables.Should().Contain(["Quotes", "Users", "Collections", "CollectionItems", "RefreshTokens"]);
    }

    [Fact]
    public async Task EachFactory_StartsWithEmptyDatabase()
    {
        // Arrange
        await using var first = new QuotesApiFactory();
        await TestData.SeedQuoteAsync(first, "Seneca", "A memorable quote.", "1");
        await using var second = new QuotesApiFactory();
        _ = second.CreateClient();

        await using var scope = second.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Act
        var count = await db.Quotes.CountAsync();

        // Assert
        count.Should().Be(0, "every factory owns its own in-memory database");
    }
}
