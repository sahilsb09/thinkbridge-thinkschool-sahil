using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

public sealed class FakeQuoteRepository : IQuoteRepository
{
    private readonly Dictionary<int, Quote> _quotes = [];
    private long _nextId = 1;

    public void AddQuote(Quote quote)
    {
        _quotes.Add(quote.Id, quote);
        _nextId = Math.Max(_nextId, (long)quote.Id + 1);
    }

    public Task<IReadOnlyList<Quote>> GetPagedAsync(
        int page,
        int size,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyList<Quote> quotes = _quotes.Values
            .OrderBy(quote => quote.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToArray();

        return Task.FromResult(quotes);
    }

    public Task<Quote?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _quotes.TryGetValue(id, out var quote);
        return Task.FromResult(quote);
    }

    public Task<IReadOnlyList<Quote>> GetByIdsAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyList<Quote> quotes = ids
            .Where(_quotes.ContainsKey)
            .Select(id => _quotes[id])
            .ToArray();

        return Task.FromResult(quotes);
    }

    public Task<Quote> AddAsync(
        Quote quote,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_nextId > int.MaxValue)
            throw new InvalidOperationException("No quote IDs are available.");

        quote.Id = (int)_nextId++;
        _quotes.Add(quote.Id, quote);
        return Task.FromResult(quote);
    }

    public Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_quotes.Remove(id));
    }
}
