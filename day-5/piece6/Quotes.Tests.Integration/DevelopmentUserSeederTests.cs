using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Data;
using QuotesApi.Options;

namespace Quotes.Tests.Integration;

// DevelopmentUserSeeder runs on every Development startup, so it has to be
// safe to run again and must never store a plain-text password.
[Collection(SqlServerCollection.Name)]
public sealed class DevelopmentUserSeederTests(SqlServerContainerFixture sqlServer)
{
    private const string SeedEmail = "test@example.com";
    private const string SeedPassword = "Dev-Only-Pa55word";

    private static SeedUserOptions ConfigWithPassword(string? password) =>
        new() { Password = password! };

    [Fact]
    public async Task SeedAsync_OnEmptyDatabase_CreatesUserWithHashedPassword()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Act
        await DevelopmentUserSeeder.SeedAsync(db, ConfigWithPassword(SeedPassword), default);

        // Assert
        var user = await db.Users.SingleAsync(u => u.Email == SeedEmail);
        user.PasswordHash.Should().NotBe(SeedPassword, "passwords are stored hashed");
        BCrypt.Net.BCrypt.Verify(SeedPassword, user.PasswordHash).Should().BeTrue();
    }

    [Fact]
    public async Task SeedAsync_RunTwice_CreatesOnlyOneUser()
    {
        // Arrange: every app restart in Development runs the seeder again.
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var config = ConfigWithPassword(SeedPassword);
        await DevelopmentUserSeeder.SeedAsync(db, config, default);

        // Act
        await DevelopmentUserSeeder.SeedAsync(db, config, default);

        // Assert
        (await db.Users.CountAsync(u => u.Email == SeedEmail)).Should().Be(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SeedAsync_WhenPasswordIsNotConfigured_ThrowsAndCreatesNoUser(string? password)
    {
        // Arrange: no fallback password; a missing secret is an error.
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Act
        var act = () => DevelopmentUserSeeder.SeedAsync(db, ConfigWithPassword(password), default);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*SeedUser:Password*");
        (await db.Users.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task SeedAsync_WhenUserAlreadyExists_DoesNotNeedPassword()
    {
        // Arrange: a database seeded earlier keeps working on a machine
        // that doesn't have the secret configured.
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await DevelopmentUserSeeder.SeedAsync(db, ConfigWithPassword(SeedPassword), default);

        // Act
        var act = () => DevelopmentUserSeeder.SeedAsync(db, ConfigWithPassword(null), default);

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task DevelopmentStartup_SeedsUserWhoCanLogIn()
    {
        // Arrange: boots Program.cs in Development, which runs the seeder.
        await using var factory = new QuotesApiFactory(
            sqlServer.CreateDatabaseConnectionString(),
            environment: "Development",
            settings: new Dictionary<string, string> { ["SeedUser:Password"] = SeedPassword });
        var client = factory.CreateClient();

        // Act
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = SeedEmail, password = SeedPassword });

        // Assert
        login.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task NonDevelopmentStartup_WithSeedPassword_SeedsSmokeTestUser()
    {
        // Arrange: "Testing" stands in for any non-Development environment,
        // e.g. the deployed app with the seed-user-password secret set.
        await using var factory = new QuotesApiFactory(
            sqlServer.CreateDatabaseConnectionString(),
            settings: new Dictionary<string, string> { ["SeedUser:Password"] = SeedPassword });
        var client = factory.CreateClient();

        // Act
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = SeedEmail, password = SeedPassword });

        // Assert
        login.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task NonDevelopmentStartup_WithoutSeedPassword_SeedsNoUser()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = SeedEmail, password = SeedPassword });

        // Assert
        login.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
