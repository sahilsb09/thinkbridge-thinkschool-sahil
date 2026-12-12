using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

// Development only. Seeds one collection holding 50 quotes, so
// GET /api/collections/{id}/quotes has enough rows to show its query pattern
// in a trace. Runs once: if the demo collection exists, it does nothing.
public static class DevelopmentDemoDataSeeder
{
    public const string DemoCollectionName = "Day 5 trace demo";
    public const int DemoQuoteCount = 50; // the Collection aggregate's maximum

    public static async Task<int> SeedAsync(
        AppDbContext dbContext,
        int ownerId,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.Collections
            .Where(c => c.Name == DemoCollectionName)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is int existingId)
            return existingId;

        var quotes = Enumerable.Range(1, DemoQuoteCount)
            .Select(i => new Quote
            {
                Author = $"Demo Author {i}",
                Text = $"Demo quote number {i}, seeded for the Day 5 trace exercise.",
                OwnerId = ownerId.ToString()
            })
            .ToList();

        dbContext.Quotes.AddRange(quotes);
        await dbContext.SaveChangesAsync(cancellationToken);

        var collection = new Collection(DemoCollectionName, ownerId);
        foreach (var quote in quotes)
            collection.AddItem(quote.Id);

        dbContext.Collections.Add(collection);
        await dbContext.SaveChangesAsync(cancellationToken);

        return collection.Id;
    }
}
