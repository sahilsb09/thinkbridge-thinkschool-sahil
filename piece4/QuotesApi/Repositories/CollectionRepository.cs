
// using Microsoft.EntityFrameworkCore;
// using QuotesApi.Data;
// using QuotesApi.Models;

// namespace QuotesApi.Repositories;

// public class CollectionRepository : ICollectionRepository
// {
//     private readonly AppDbContext _context;

//     public CollectionRepository(AppDbContext context)
//     {
//         _context = context;
//     }

//     public async Task<Collection?> GetByIdAsync(
//         int id,
//         CancellationToken cancellationToken = default)
//     {
//         return await _context.Collections
//             .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
//     }

//     public async Task AddAsync(
//         Collection collection,
//         CancellationToken cancellationToken = default)
//     {
//         await _context.Collections.AddAsync(collection, cancellationToken);
//     }

//     public void Update(Collection collection)
//     {
//         _context.Collections.Update(collection);
//     }

//     public void Delete(Collection collection)
//     {
//         _context.Collections.Remove(collection);
//     }
// }



using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Repositories;

public class CollectionRepository(AppDbContext dbContext)
    : ICollectionRepository
{
    public async Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        return await dbContext.Collections
            .FirstOrDefaultAsync(
                c => c.Id == id,
                cancellationToken);
    }

    public async Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken)
    {
        dbContext.Collections.Add(collection);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    // public async Task UpdateAsync(
    //     Collection collection,
    //     CancellationToken cancellationToken)
    // {
    //     dbContext.Collections.Update(collection);

    //     await dbContext.SaveChangesAsync(cancellationToken);
    // }

    public async Task UpdateAsync(
    Collection collection,
    CancellationToken cancellationToken)
{
    await dbContext.SaveChangesAsync(cancellationToken);
}

    public async Task DeleteAsync(
        Collection collection,
        CancellationToken cancellationToken)
    {
        dbContext.Collections.Remove(collection);

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
