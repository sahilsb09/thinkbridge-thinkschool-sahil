using System.Net;
using QuotesApi.Models;

namespace QuotesApi.Tests;

public sealed class QuoteOwnerAuthorizationTests
{
    [Fact]
    public async Task DeleteQuote_WhenUserOwnsQuote_ReturnsNoContent()
    {
        // Arrange
        await using var host = await QuoteAuthorizationTestHost.CreateAsync();
        host.Repository.AddQuote(new Quote { Id = 1, OwnerId = "alice" });
        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            "/api/quotes/1");
        request.Headers.Add("X-Test-User", "alice");

        // Act
        using var response = await host.Client.SendAsync(request);
        var quote = await host.Repository.GetByIdAsync(
            1, CancellationToken.None);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(quote);
    }

    [Fact]
    public async Task DeleteQuote_WhenUserDoesNotOwnQuote_ReturnsForbidden()
    {
        // Arrange
        await using var host = await QuoteAuthorizationTestHost.CreateAsync();
        host.Repository.AddQuote(new Quote { Id = 1, OwnerId = "alice" });
        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            "/api/quotes/1");
        request.Headers.Add("X-Test-User", "bob");

        // Act
        using var response = await host.Client.SendAsync(request);
        var quote = await host.Repository.GetByIdAsync(
            1, CancellationToken.None);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.NotNull(quote);
    }

    [Fact]
    public async Task DeleteQuote_WhenQuoteDoesNotExist_ReturnsNotFound()
    {
        // Arrange
        await using var host = await QuoteAuthorizationTestHost.CreateAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            "/api/quotes/999");
        request.Headers.Add("X-Test-User", "alice");

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteQuote_WithoutAuthentication_ReturnsUnauthorized()
    {
        // Arrange
        await using var host = await QuoteAuthorizationTestHost.CreateAsync();
        host.Repository.AddQuote(new Quote { Id = 1, OwnerId = "alice" });
        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            "/api/quotes/1");

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
