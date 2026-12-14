using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using QuotesApi.Models;

namespace Quotes.Tests.Integration.Infrastructure;

// Writes rows straight into the factory's database through a DI scope.
public static class TestData
{
    public static async Task<User> SeedUserAsync(
        QuotesApiFactory factory, string email, string password)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Low work factor keeps tests fast; Verify accepts any cost.
        var user = new User
        {
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, workFactor: 4)
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public static async Task<Quote> SeedQuoteAsync(
        QuotesApiFactory factory, string author, string text, string ownerId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var quote = new Quote { Author = author, Text = text, OwnerId = ownerId };

        db.Quotes.Add(quote);
        await db.SaveChangesAsync();
        return quote;
    }

    public static async Task<Collection> SeedCollectionAsync(
        QuotesApiFactory factory, string name, int ownerId, params int[] quoteIds)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var collection = new Collection(name, ownerId);
        foreach (var quoteId in quoteIds)
            collection.AddItem(quoteId);

        db.Collections.Add(collection);
        await db.SaveChangesAsync();
        return collection;
    }
}
