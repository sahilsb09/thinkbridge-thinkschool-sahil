using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Abstractions;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;

namespace QuotesApi.Tests;

/// <summary>
/// Proves that time comes from DI: FakeClock is registered as IClock in a
/// service collection, CollectionService is resolved from that container,
/// and the item it adds carries the fake time, not the real time.
/// </summary>
public class CollectionServiceClockTests
{
    // A fixed date far in the past, so it can never be mistaken for "now".
    private static readonly DateTimeOffset FixedTime =
        new(2020, 1, 1, 9, 30, 0, TimeSpan.Zero);

    private const int CollectionId = 1;
    private const int QuoteId = 10;

    [Fact]
    public async Task AddItemAsync_UsesIClockRegisteredInDi_NotTheSystemClock()
    {
        // Arrange: build a container the same way the app does,
        // but register FakeClock as IClock.
        var collectionRepository = new InMemoryCollectionRepository();
        collectionRepository.Seed(CollectionId, new Collection("My Favorites", ownerId: 1));

        var quoteRepository = new InMemoryQuoteRepository();
        quoteRepository.Seed(new Quote { Id = QuoteId, Author = "Author", Text = "Text" });

        using var provider = BuildProvider(collectionRepository, quoteRepository);
        using var scope = provider.CreateScope();

        // Resolve the service from DI; it receives IClock from the container.
        var service = scope.ServiceProvider.GetRequiredService<CollectionService>();

        // Act
        var result = await service.AddItemAsync(
            CollectionId,
            QuoteId,
            CancellationToken.None);

        // Assert
        Assert.Equal(AddCollectionItemStatus.Added, result.Status);

        var item = Assert.Single(result.Collection!.Items);
        Assert.Equal(QuoteId, item.QuoteId);

        // The time is exactly the fake clock's time...
        Assert.Equal(FixedTime.UtcDateTime, item.AddedAt);

        // ...and not the real one: SystemClock would give a time close to now.
        Assert.True(
            DateTime.UtcNow - item.AddedAt > TimeSpan.FromDays(365),
            "AddedAt is close to the real current time, so the real clock was used.");

        // The change was saved through the repository.
        Assert.Equal(1, collectionRepository.UpdateCount);
    }

    [Fact]
    public void Container_ResolvesFakeClockAsIClock()
    {
        using var provider = BuildProvider(
            new InMemoryCollectionRepository(),
            new InMemoryQuoteRepository());

        var clock = provider.GetRequiredService<IClock>();

        Assert.IsType<FakeClock>(clock);
        Assert.IsNotType<SystemClock>(clock);
        Assert.Equal(FixedTime, clock.UtcNow);
    }

    private static ServiceProvider BuildProvider(
        ICollectionRepository collectionRepository,
        IQuoteRepository quoteRepository)
    {
        var services = new ServiceCollection();

        // Same lifetimes as InfrastructureExtensions.AddInfrastructure,
        // with the fake clock and in-memory repositories swapped in.
        services.AddSingleton<IClock>(new FakeClock(FixedTime));
        services.AddScoped(_ => collectionRepository);
        services.AddScoped(_ => quoteRepository);
        services.AddScoped<CollectionService>();

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    private sealed class InMemoryCollectionRepository : ICollectionRepository
    {
        private readonly Dictionary<int, Collection> _collections = new();

        public int UpdateCount { get; private set; }

        public void Seed(int id, Collection collection) => _collections[id] = collection;

        public Task<Collection?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
            Task.FromResult(_collections.GetValueOrDefault(id));

        public Task AddAsync(Collection collection, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task UpdateAsync(Collection collection, CancellationToken cancellationToken)
        {
            UpdateCount++;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Collection collection, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class InMemoryQuoteRepository : IQuoteRepository
    {
        private readonly Dictionary<int, Quote> _quotes = new();

        public void Seed(Quote quote) => _quotes[quote.Id] = quote;

        public Task<Quote?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
            Task.FromResult(_quotes.GetValueOrDefault(id));

        public Task<IReadOnlyList<Quote>> GetPagedAsync(int page, int size, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Quote> AddAsync(Quote quote, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> DeleteAsync(int id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
