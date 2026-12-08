
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

public sealed class FakeCollectionRepository : ICollectionRepository
{
    private readonly TaskCompletionSource _requestStarted =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource _cancellationObserved =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task RequestStarted => _requestStarted.Task;

    public Task CancellationObserved => _cancellationObserved.Task;

    public async Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        // Tell the test that the repository operation has started.
        _requestStarted.TrySetResult();

        try
        {
            // Wait indefinitely until cancellation is requested.
            await Task.Delay(
                Timeout.InfiniteTimeSpan,
                cancellationToken);

            return null;
        }
        catch (OperationCanceledException)
        {
            // Tell the test that the repository received cancellation.
            _cancellationObserved.TrySetResult();

            throw;
        }
    }

    public Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task DeleteAsync(
        Collection collection,
        CancellationToken cancellationToken)
        => throw new NotSupportedException();
}
