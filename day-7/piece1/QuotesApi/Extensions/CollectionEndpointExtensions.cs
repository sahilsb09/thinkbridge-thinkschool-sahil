
using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Extensions;

public static class CollectionEndpointExtensions
{
    public static IEndpointRouteBuilder MapCollectionEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/collections");

        // POST /api/collections
        group.MapPost("/", async (
            CreateCollectionRequest request,
            ICollectionRepository repository,
            CancellationToken cancellationToken) =>
        {
            Collection collection;

            try
            {
                collection = new Collection(
                    request.Name,
                    request.OwnerId);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new
                {
                    error = exception.Message
                });
            }

            await repository.AddAsync(
                collection,
                cancellationToken);

            return Results.Created(
                $"/api/collections/{collection.Id}",
                collection);
        });


        // GET /api/collections/{id}
group.MapGet("/{id:int}", async (
    int id,
    ICollectionRepository repository,
    CancellationToken cancellationToken) =>
{
    var collection = await repository.GetByIdAsync(
        id,
        cancellationToken);

    if (collection is null)
        return Results.NotFound("Collection not found.");

    return Results.Ok(collection);
});

// GET /api/collections/{id}/quotes
// Returns the full quotes in a collection, in the order they were added.
// Two queries, whatever the collection size: one for the collection (with
// its items), one for all its quotes (WHERE Id IN (...)).
// Day 5: this used to fetch each quote in a loop (N+1: 51 queries for 50
// items). The trace showed it as 50 identical SQL spans in a row.
group.MapGet("/{id:int}/quotes", async (
    int id,
    ICollectionRepository repository,
    IQuoteRepository quoteRepository,
    CancellationToken cancellationToken) =>
{
    var collection = await repository.GetByIdAsync(
        id,
        cancellationToken);

    if (collection is null)
        return Results.NotFound("Collection not found.");

    var orderedIds = collection.Items
        .OrderBy(i => i.AddedAt)
        .ThenBy(i => i.QuoteId)
        .Select(i => i.QuoteId)
        .ToList();

    var quotesById = (await quoteRepository.GetByIdsAsync(
            orderedIds,
            cancellationToken))
        .ToDictionary(q => q.Id);

    // The database returns rows in its own order; put them back in
    // collection order. Quotes deleted since being added are skipped.
    var quotes = orderedIds
        .Where(quotesById.ContainsKey)
        .Select(quoteId => quotesById[quoteId])
        .ToList();

    return Results.Ok(quotes);
});


//         // POST /api/collections/{id}/items
// group.MapPost("/{id:int}/items", async (
//     int id,
//     AddCollectionItemRequest request,
//     ICollectionRepository repository,
//     IQuoteRepository quoteRepository,
//     CancellationToken cancellationToken) =>
// {
//     var collection = await repository.GetByIdAsync(
//         id, cancellationToken);

//     if (collection is null)
//         return Results.NotFound("Collection not found.");

//     var quote = await quoteRepository.GetByIdAsync(
//         request.QuoteId, cancellationToken);

//     if (quote is null)
//         return Results.NotFound("Quote not found.");

//     // try
//     // {
//     //     // All business rules are checked inside Collection.
//     //     collection.AddItem(request.QuoteId);
//     // }
//     // catch (ArgumentException exception)
//     // {
//     //     return Results.BadRequest(new { error = exception.Message });
//     // }
//     // catch (InvalidOperationException exception)
// {
//     return Results.Problem(
//         title: "Collection invariant violated",
//         detail: exception.Message,
//         statusCode: StatusCodes.Status400BadRequest);
// }

// try
// {
//     collection.AddItem(request.QuoteId);
// }
// catch (ArgumentException exception)
// {
//     return Results.Problem(
//         title: "Invalid collection item",
//         detail: exception.Message,
//         statusCode: StatusCodes.Status400BadRequest);
// }
// catch (InvalidOperationException exception)
// {
//     return Results.Problem(
//         title: "Collection invariant violated",
//         detail: exception.Message,
//         statusCode: StatusCodes.Status400BadRequest);
// }
//     await repository.UpdateAsync(collection, cancellationToken);

//     return Results.Ok(collection);
// });


// POST /api/collections/{id}/items
group.MapPost("/{id:int}/items", async (
    int id,
    AddCollectionItemRequest request,
    ICollectionRepository repository,
    IQuoteRepository quoteRepository,
    CancellationToken cancellationToken) =>
{
    var collection = await repository.GetByIdAsync(
        id, cancellationToken);

    if (collection is null)
        return Results.NotFound("Collection not found.");

    var quote = await quoteRepository.GetByIdAsync(
        request.QuoteId, cancellationToken);

    if (quote is null)
        return Results.NotFound("Quote not found.");

    try
    {
        // Business rules are enforced inside the aggregate root.
        collection.AddItem(request.QuoteId);
    }
    catch (ArgumentException exception)
    {
        return Results.Problem(
            title: "Invalid collection item",
            detail: exception.Message,
            statusCode: StatusCodes.Status400BadRequest);
    }
    catch (InvalidOperationException exception)
    {
        return Results.Problem(
            title: "Collection invariant violated",
            detail: exception.Message,
            statusCode: StatusCodes.Status400BadRequest);
    }

    await repository.UpdateAsync(
        collection,
        cancellationToken);

    return Results.Ok(collection);
});

// DELETE /api/collections/{id}/items/{quoteId}
group.MapDelete("/{id:int}/items/{quoteId:int}", async (
    int id,
    int quoteId,
    ICollectionRepository repository,
    CancellationToken cancellationToken) =>
{
    var collection = await repository.GetByIdAsync(
        id,
        cancellationToken);

    if (collection is null)
        return Results.NotFound("Collection not found.");

    try
    {
        // Remove through the aggregate root.
        collection.RemoveItem(quoteId);
    }
    catch (InvalidOperationException exception)
    {
        return Results.NotFound(new
        {
            error = exception.Message
        });
    }

    await repository.UpdateAsync(
        collection,
        cancellationToken);

    return Results.NoContent();
});

        return app;
    }
}
