using QuotesApi.Abstractions;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Services;

public enum AddCollectionItemStatus
{
    Added,
    CollectionNotFound,
    QuoteNotFound,
    InvalidItem,
    InvariantViolated
}

public sealed record AddCollectionItemResult(
    AddCollectionItemStatus Status,
    Collection? Collection = null,
    string? Error = null);

/// <summary>
/// Adds quotes to collections. The current time comes from the injected
/// IClock, never from DateTime.UtcNow, so tests can control it through DI.
/// </summary>
public class CollectionService
{
    private readonly ICollectionRepository _collectionRepository;
    private readonly IQuoteRepository _quoteRepository;
    private readonly IClock _clock;

    public CollectionService(
        ICollectionRepository collectionRepository,
        IQuoteRepository quoteRepository,
        IClock clock)
    {
        _collectionRepository = collectionRepository;
        _quoteRepository = quoteRepository;
        _clock = clock;
    }

    public async Task<AddCollectionItemResult> AddItemAsync(
        int collectionId,
        int quoteId,
        CancellationToken cancellationToken)
    {
        var collection = await _collectionRepository.GetByIdAsync(
            collectionId,
            cancellationToken);

        if (collection is null)
            return new(AddCollectionItemStatus.CollectionNotFound);

        var quote = await _quoteRepository.GetByIdAsync(
            quoteId,
            cancellationToken);

        if (quote is null)
            return new(AddCollectionItemStatus.QuoteNotFound);

        try
        {
            // Business rules are enforced inside the aggregate root.
            collection.AddItem(quoteId, _clock.UtcNow.UtcDateTime);
            // collection.AddItem(quoteId, DateTime.UtcNow);
        }
        catch (ArgumentException exception)
        {
            return new(AddCollectionItemStatus.InvalidItem, Error: exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return new(AddCollectionItemStatus.InvariantViolated, Error: exception.Message);
        }

        await _collectionRepository.UpdateAsync(
            collection,
            cancellationToken);

        return new(AddCollectionItemStatus.Added, collection);
    }
}
