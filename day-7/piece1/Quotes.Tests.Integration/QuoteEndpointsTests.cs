using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Data;

namespace Quotes.Tests.Integration;

[Collection(SqlServerCollection.Name)]
public sealed class QuoteEndpointsTests(SqlServerContainerFixture sqlServer)
{
    // ---------- GET /api/quotes ----------

    [Fact]
    public async Task GetQuotes_WithValidPaging_ReturnsRequestedPage()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        await TestData.SeedQuoteAsync(factory, "Seneca", "First quote text.", "1");
        await TestData.SeedQuoteAsync(factory, "Marcus Aurelius", "Second quote text.", "1");
        await TestData.SeedQuoteAsync(factory, "Epictetus", "Third quote text.", "1");

        // Act
        var response = await client.GetAsync("/api/quotes?page=2&size=2");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var quotes = await response.Content.ReadFromJsonAsync<List<QuoteDto>>();
        quotes.Should().ContainSingle().Which.Author.Should().Be("Epictetus");
    }

    [Fact]
    public async Task GetQuotes_WithInvalidPaging_ReturnsValidationProblemDetails()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/quotes?page=0&size=500");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem!.Errors["page"].Should().Contain("Page must be at least 1.");
        problem.Errors["size"].Should().Contain("Size must be between 1 and 100.");
    }

    // ---------- GET /api/quotes/{id} ----------

    [Fact]
    public async Task GetQuoteById_WhenQuoteExists_ReturnsQuote()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var seeded = await TestData.SeedQuoteAsync(factory, "Seneca", "A memorable quote.", "1");

        // Act
        var response = await client.GetAsync($"/api/quotes/{seeded.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var quote = await response.Content.ReadFromJsonAsync<QuoteDto>();
        quote.Should().Be(new QuoteDto(seeded.Id, "Seneca", "A memorable quote.", "1"));
    }

    [Fact]
    public async Task GetQuoteById_WhenQuoteDoesNotExist_ReturnsNotFound()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/quotes/999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---------- POST /api/quotes ----------

    [Fact]
    public async Task CreateQuote_WithWriteScopeAndValidBody_SavesQuoteOwnedByCaller()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var token = TestAuth.CreateAccessToken(factory, userId: "42", "quotes.write");
        client.DefaultRequestHeaders.Authorization = TestAuth.Bearer(token);

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes",
            new { author = "  Seneca  ", text = "Luck is preparation meeting opportunity." });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var created = await response.Content.ReadFromJsonAsync<QuoteDto>();
        created!.Author.Should().Be("Seneca");
        created.OwnerId.Should().Be("42");

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.Quotes.FindAsync(created.Id);
        saved!.Text.Should().Be("Luck is preparation meeting opportunity.");
    }

    [Fact]
    public async Task CreateQuote_WithoutToken_ReturnsUnauthorized()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes",
            new { author = "Seneca", text = "A memorable quote." });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateQuote_WithTokenMissingWriteScope_ReturnsForbidden()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var token = TestAuth.CreateAccessToken(factory, userId: "42");
        client.DefaultRequestHeaders.Authorization = TestAuth.Bearer(token);

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes",
            new { author = "Seneca", text = "A memorable quote." });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateQuote_WithInvalidBody_ReturnsValidationProblemDetails()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var token = TestAuth.CreateAccessToken(factory, userId: "42", "quotes.write");
        client.DefaultRequestHeaders.Authorization = TestAuth.Bearer(token);

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes",
            new { author = "   ", text = "abc" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem!.Title.Should().Be("Quote validation failed.");
        problem.Errors["Author"].Should().Equal("Author cannot be empty or whitespace.");
        problem.Errors["Text"].Should().Equal("Text must be between 5 and 1000 characters.");
    }

    // ---------- DELETE /api/quotes/{id} ----------

    [Fact]
    public async Task DeleteQuote_ByOwner_ReturnsNoContentAndRemovesQuote()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var seeded = await TestData.SeedQuoteAsync(factory, "Seneca", "A memorable quote.", "42");
        client.DefaultRequestHeaders.Authorization =
            TestAuth.Bearer(TestAuth.CreateAccessToken(factory, userId: "42"));

        // Act
        var response = await client.DeleteAsync($"/api/quotes/{seeded.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var followUp = await client.GetAsync($"/api/quotes/{seeded.Id}");
        followUp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteQuote_WithoutToken_ReturnsUnauthorized()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var seeded = await TestData.SeedQuoteAsync(factory, "Seneca", "A memorable quote.", "42");

        // Act
        var response = await client.DeleteAsync($"/api/quotes/{seeded.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DeleteQuote_ByNonOwner_ReturnsForbiddenAndKeepsQuote()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var seeded = await TestData.SeedQuoteAsync(factory, "Seneca", "A memorable quote.", "42");
        client.DefaultRequestHeaders.Authorization =
            TestAuth.Bearer(TestAuth.CreateAccessToken(factory, userId: "99"));

        // Act
        var response = await client.DeleteAsync($"/api/quotes/{seeded.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var followUp = await client.GetAsync($"/api/quotes/{seeded.Id}");
        followUp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteQuote_WhenQuoteDoesNotExist_ReturnsNotFound()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            TestAuth.Bearer(TestAuth.CreateAccessToken(factory, userId: "42"));

        // Act
        var response = await client.DeleteAsync("/api/quotes/999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
