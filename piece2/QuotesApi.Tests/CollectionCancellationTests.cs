using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Extensions;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

public class CollectionCancellationTests
{
    [Fact]
    public async Task GetCollection_WhenRequestIsCancelled_RepositoryObservesCancellation()
    {
        // Arrange: create a fake repository.
        var fakeRepository = new FakeCollectionRepository();

        var builder = WebApplication.CreateBuilder();

        builder.WebHost.UseTestServer();

        builder.Services.AddSingleton<ICollectionRepository>(
            fakeRepository);

        // Register this because MapCollectionEndpoints()
        // also maps an endpoint that requires IQuoteRepository.
        builder.Services.AddSingleton<IQuoteRepository,
            FakeQuoteRepository>();

        var app = builder.Build();

        app.MapCollectionEndpoints();

        await app.StartAsync();

        using var client = app.GetTestClient();
        using var cancellationSource = new CancellationTokenSource();

        try
        {
            // Act: start the HTTP request without awaiting it.
            var requestTask = client.GetAsync(
                "/api/collections/1",
                cancellationSource.Token);

            // Wait until the repository operation has started.
            await fakeRepository.RequestStarted.WaitAsync(
                TimeSpan.FromSeconds(5));

            // Cancel the request while the repository is waiting.
            await cancellationSource.CancelAsync();

            // The client should observe the aborted request.
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                async () => await requestTask);

            // Assert: verify cancellation reached the repository.
            await fakeRepository.CancellationObserved.WaitAsync(
                TimeSpan.FromSeconds(5));
        }
        finally
        {
            await app.DisposeAsync();
        }
    }
}
