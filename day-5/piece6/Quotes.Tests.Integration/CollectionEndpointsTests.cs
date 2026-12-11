using System.Net;
using System.Net.Http.Json;
using Quotes.Tests.Integration.Infrastructure;

namespace Quotes.Tests.Integration;

[Collection(SqlServerCollection.Name)]
public sealed class CollectionEndpointsTests(SqlServerContainerFixture sqlServer)
{
    // ---------- POST /api/collections ----------

    [Fact]
    public async Task CreateCollection_WithValidRequest_ReturnsCreatedWithLocation()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/collections",
            new { name = "Stoic favourites", ownerId = 1 });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var collection = await response.Content.ReadFromJsonAsync<CollectionDto>();
        collection!.Name.Should().Be("Stoic favourites");
        response.Headers.Location!.ToString().Should().Be($"/api/collections/{collection.Id}");
    }

    [Fact]
    public async Task CreateCollection_WithTooShortName_ReturnsBadRequest()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/collections",
            new { name = "ab", ownerId = 1 });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---------- GET /api/collections/{id} ----------

    [Fact]
    public async Task GetCollection_WhenCollectionExists_ReturnsItsItems()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var quote = await TestData.SeedQuoteAsync(factory, "Seneca", "A memorable quote.", "1");
        var seeded = await TestData.SeedCollectionAsync(factory, "Stoic favourites", 1, quote.Id);

        // Act
        var response = await client.GetAsync($"/api/collections/{seeded.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var collection = await response.Content.ReadFromJsonAsync<CollectionDto>();
        collection!.Items.Should().ContainSingle().Which.QuoteId.Should().Be(quote.Id);
    }

    [Fact]
    public async Task GetCollection_WhenCollectionDoesNotExist_ReturnsNotFound()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/collections/999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---------- POST /api/collections/{id}/items ----------

    [Fact]
    public async Task AddItem_WithExistingQuote_AddsQuoteToCollection()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var quote = await TestData.SeedQuoteAsync(factory, "Seneca", "A memorable quote.", "1");
        var seeded = await TestData.SeedCollectionAsync(factory, "Stoic favourites", 1);

        // Act
        var response = await client.PostAsJsonAsync($"/api/collections/{seeded.Id}/items",
            new { quoteId = quote.Id });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var reloaded = await client.GetFromJsonAsync<CollectionDto>($"/api/collections/{seeded.Id}");
        reloaded!.Items.Should().ContainSingle().Which.QuoteId.Should().Be(quote.Id);
    }

    [Fact]
    public async Task AddItem_WithUnknownQuote_ReturnsNotFound()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var seeded = await TestData.SeedCollectionAsync(factory, "Stoic favourites", 1);

        // Act
        var response = await client.PostAsJsonAsync($"/api/collections/{seeded.Id}/items",
            new { quoteId = 999 });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AddItem_WithDuplicateQuote_ReturnsProblemDetails()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var quote = await TestData.SeedQuoteAsync(factory, "Seneca", "A memorable quote.", "1");
        var seeded = await TestData.SeedCollectionAsync(factory, "Stoic favourites", 1, quote.Id);

        // Act
        var response = await client.PostAsJsonAsync($"/api/collections/{seeded.Id}/items",
            new { quoteId = quote.Id });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    // ---------- DELETE /api/collections/{id}/items/{quoteId} ----------

    [Fact]
    public async Task RemoveItem_WhenQuoteIsInCollection_ReturnsNoContentAndRemovesIt()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var quote = await TestData.SeedQuoteAsync(factory, "Seneca", "A memorable quote.", "1");
        var seeded = await TestData.SeedCollectionAsync(factory, "Stoic favourites", 1, quote.Id);

        // Act
        var response = await client.DeleteAsync($"/api/collections/{seeded.Id}/items/{quote.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var reloaded = await client.GetFromJsonAsync<CollectionDto>($"/api/collections/{seeded.Id}");
        reloaded!.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveItem_WhenQuoteIsNotInCollection_ReturnsNotFound()
    {
        // Arrange
        await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
        var client = factory.CreateClient();
        var seeded = await TestData.SeedCollectionAsync(factory, "Stoic favourites", 1);

        // Act
        var response = await client.DeleteAsync($"/api/collections/{seeded.Id}/items/999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
