
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

public sealed class FakeQuoteRepository : IQuoteRepository
{
    public Task<IReadOnlyList<Quote>> GetPagedAsync(
        int page,
        int size,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<Quote?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<Quote> AddAsync(
        Quote quote,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();
}
