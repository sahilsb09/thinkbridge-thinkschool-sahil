using System.Reflection;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

public sealed class FakeCollectionRepository : ICollectionRepository
{
    private static readonly PropertyInfo IdProperty =
        typeof(Collection).GetProperty(nameof(Collection.Id))!;

    private readonly Dictionary<int, Collection> _collections = [];
    private int _nextId = 1;

    public int AddCount { get; private set; }
    public int UpdateCount { get; private set; }

    // Seeds a collection without counting it as a write made by an endpoint.
    public Collection Seed(Collection collection)
    {
        AssignId(collection);
        return collection;
    }

    public Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _collections.TryGetValue(id, out var collection);
        return Task.FromResult(collection);
    }

    public Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AssignId(collection);
        AddCount++;
        return Task.CompletedTask;
    }

    public Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        UpdateCount++;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(
        Collection collection,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _collections.Remove(collection.Id);
        return Task.CompletedTask;
    }

    // Collection.Id has a private setter (EF Core assigns it), so the fake
    // sets it the same way EF would.
    private void AssignId(Collection collection)
    {
        IdProperty.SetValue(collection, _nextId++);
        _collections.Add(collection.Id, collection);
    }
}
