using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace Quotes.Tests.Integration;

// The unit tests prove what ExceptionHandlingMiddleware does. This test
// proves the real app actually runs it: if UseMiddleware is removed or
// moved after the endpoints, an unexpected error stops being a clean 500.
[Collection(SqlServerCollection.Name)]
public sealed class ErrorHandlingTests(SqlServerContainerFixture sqlServer)
{
    [Fact]
    public async Task UnhandledException_ReturnsProblemDetailsWithoutInternalDetails()
    {
        // Arrange: the repository fails the way a lost database connection would.
        await using var factory = new QuotesApiFactory(
            sqlServer.CreateDatabaseConnectionString(),
            configureServices: services =>
            {
                services.RemoveAll<IQuoteRepository>();
                services.AddScoped<IQuoteRepository, FailingQuoteRepository>();
            });
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/quotes/1");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain(FailingQuoteRepository.SecretDetail);
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("title").GetString()
            .Should().Be("An unexpected error occurred.");
    }

    private sealed class FailingQuoteRepository : IQuoteRepository
    {
        public const string SecretDetail = "Login failed for user 'sa' on server prod-sql-01";

        private static Exception Failure() => new InvalidOperationException(SecretDetail);

        public Task<IReadOnlyList<Quote>> GetPagedAsync(int page, int size, CancellationToken cancellationToken) =>
            throw Failure();

        public Task<Quote?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
            throw Failure();

        public Task<IReadOnlyList<Quote>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
            throw Failure();

        public Task<Quote> AddAsync(Quote quote, CancellationToken cancellationToken) =>
            throw Failure();

        public Task<bool> DeleteAsync(int id, CancellationToken cancellationToken) =>
            throw Failure();
    }
}
