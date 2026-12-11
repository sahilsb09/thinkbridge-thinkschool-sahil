using System.Net;
using System.Net.Http.Json;
using QuotesApi.Authorization;
using QuotesApi.Models;

namespace QuotesApi.Tests;

public sealed class CollectionAuthorizationTests
{
    // Seeded state used by every test: collection 1 already holds quote 1,
    // and quote 2 exists but is not in the collection yet. Seeding means a
    // denied request is denied by the policy, not by a missing resource.
    private const int SeededCollectionId = 1;
    private const int QuoteInCollection = 1;
    private const int QuoteNotInCollection = 2;

    public static TheoryData<string> WriteRoutes => new()
    {
        "create-collection",
        "add-item",
        "remove-item"
    };

    [Theory]
    [MemberData(nameof(WriteRoutes))]
    public async Task WriteRoute_WithoutAuthentication_ReturnsUnauthorized(
        string route)
    {
        // Arrange
        await using var host = await CreateSeededHostAsync();
        using var request = BuildRequest(route);

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertNothingWritten(host);
    }

    [Theory]
    [MemberData(nameof(WriteRoutes))]
    public async Task WriteRoute_WithoutAnyScope_ReturnsForbidden(
        string route)
    {
        // Arrange
        await using var host = await CreateSeededHostAsync();
        using var request = BuildRequest(route);
        request.Headers.Add("X-Test-User", "alice");

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AssertNothingWritten(host);
    }

    [Theory]
    [MemberData(nameof(WriteRoutes))]
    public async Task WriteRoute_WithQuotesScopeOnly_ReturnsForbidden(
        string route)
    {
        // Arrange: a valid user holding a different policy's scope.
        await using var host = await CreateSeededHostAsync();
        using var request = BuildRequest(route);
        request.Headers.Add("X-Test-User", "alice");
        request.Headers.Add(
            "X-Test-Scope",
            AuthorizationPolicies.QuotesWriteScope);

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AssertNothingWritten(host);
    }

    [Fact]
    public async Task CreateCollection_WithCollectionsScope_ReturnsCreated()
    {
        // Arrange
        await using var host = await CreateSeededHostAsync();
        using var request = Authorized(BuildRequest("create-collection"));

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(1, host.Collections.AddCount);
    }

    [Fact]
    public async Task AddItem_WithCollectionsScope_ReturnsOk()
    {
        // Arrange
        await using var host = await CreateSeededHostAsync();
        using var request = Authorized(BuildRequest("add-item"));

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, host.Collections.UpdateCount);
        var collection = await host.Collections.GetByIdAsync(
            SeededCollectionId, CancellationToken.None);
        Assert.Contains(
            collection!.Items,
            item => item.QuoteId == QuoteNotInCollection);
    }

    [Fact]
    public async Task RemoveItem_WithCollectionsScope_ReturnsNoContent()
    {
        // Arrange
        await using var host = await CreateSeededHostAsync();
        using var request = Authorized(BuildRequest("remove-item"));

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1, host.Collections.UpdateCount);
        var collection = await host.Collections.GetByIdAsync(
            SeededCollectionId, CancellationToken.None);
        Assert.Empty(collection!.Items);
    }

    private static async Task<CollectionAuthorizationTestHost>
        CreateSeededHostAsync()
    {
        var host = await CollectionAuthorizationTestHost.CreateAsync();

        host.Quotes.AddQuote(new Quote
        {
            Id = QuoteInCollection,
            Author = "Alice",
            Text = "First quote.",
            OwnerId = "alice"
        });
        host.Quotes.AddQuote(new Quote
        {
            Id = QuoteNotInCollection,
            Author = "Bob",
            Text = "Second quote.",
            OwnerId = "bob"
        });

        var collection = new Collection("Favourites", ownerId: 1);
        collection.AddItem(QuoteInCollection);
        host.Collections.Seed(collection);

        return host;
    }

    private static HttpRequestMessage BuildRequest(string route) => route switch
    {
        "create-collection" => new HttpRequestMessage(
            HttpMethod.Post,
            "/api/collections")
        {
            Content = JsonContent.Create(new { Name = "Reading list", OwnerId = 1 })
        },
        "add-item" => new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/collections/{SeededCollectionId}/items")
        {
            Content = JsonContent.Create(new { QuoteId = QuoteNotInCollection })
        },
        "remove-item" => new HttpRequestMessage(
            HttpMethod.Delete,
            $"/api/collections/{SeededCollectionId}/items/{QuoteInCollection}"),
        _ => throw new ArgumentOutOfRangeException(nameof(route), route, null)
    };

    private static HttpRequestMessage Authorized(HttpRequestMessage request)
    {
        request.Headers.Add("X-Test-User", "alice");
        request.Headers.Add(
            "X-Test-Scope",
            AuthorizationPolicies.CollectionsWriteScope);
        return request;
    }

    private static void AssertNothingWritten(CollectionAuthorizationTestHost host)
    {
        Assert.Equal(0, host.Collections.AddCount);
        Assert.Equal(0, host.Collections.UpdateCount);
    }
}
