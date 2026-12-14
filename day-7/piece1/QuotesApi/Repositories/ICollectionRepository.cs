
// using QuotesApi.Models;

// namespace QuotesApi.Repositories;

// public interface ICollectionRepository
// {
//     Task<Collection?> GetByIdAsync(
//         int id,
//         CancellationToken cancellationToken = default);

//     Task AddAsync(
//         Collection collection,
//         CancellationToken cancellationToken = default);

//     void Update(Collection collection);

//     void Delete(Collection collection);
// }




using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface ICollectionRepository
{
    Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken);

    Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken);

    Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        Collection collection,
        CancellationToken cancellationToken);
}
