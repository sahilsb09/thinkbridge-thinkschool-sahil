using System.Net;
using System.Net.Http.Json;
using QuotesApi.Models;

namespace QuotesApi.Tests;

public sealed class QuoteClaimAuthorizationTests
{
    [Fact]
    public async Task PostQuote_WithRequiredScope_ReturnsOk()
    {
        // Arrange
        await using var host = await QuoteAuthorizationTestHost.CreateAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/quotes")
        {
            Content = JsonContent.Create(new
            {
                Author = "Alice",
                Text = "A memorable quote."
            })
        };
        request.Headers.Add("X-Test-User", "alice");
        request.Headers.Add("X-Test-Scope", "quotes.write");

        // Act
        using var response = await host.Client.SendAsync(request);
        var quote = await response.Content.ReadFromJsonAsync<Quote>();

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(quote);
        Assert.Equal("alice", quote.OwnerId);
    }

    [Fact]
    public async Task PostQuote_WithoutRequiredScope_ReturnsForbidden()
    {
        // Arrange
        await using var host = await QuoteAuthorizationTestHost.CreateAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/quotes")
        {
            Content = JsonContent.Create(new
            {
                Author = "Alice",
                Text = "A memorable quote."
            })
        };
        request.Headers.Add("X-Test-User", "alice");

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PostQuote_WithoutAuthentication_ReturnsUnauthorized()
    {
        // Arrange
        await using var host = await QuoteAuthorizationTestHost.CreateAsync();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/quotes")
        {
            Content = JsonContent.Create(new
            {
                Author = "Alice",
                Text = "A memorable quote."
            })
        };

        // Act
        using var response = await host.Client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
