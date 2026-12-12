
using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Services;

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
// The work happens in CollectionService, which gets IClock from DI.
group.MapPost("/{id:int}/items", async (
    int id,
    AddCollectionItemRequest request,
    CollectionService collectionService,
    CancellationToken cancellationToken) =>
{
    var result = await collectionService.AddItemAsync(
        id,
        request.QuoteId,
        cancellationToken);

    return result.Status switch
    {
        AddCollectionItemStatus.CollectionNotFound =>
            Results.NotFound("Collection not found."),

        AddCollectionItemStatus.QuoteNotFound =>
            Results.NotFound("Quote not found."),

        AddCollectionItemStatus.InvalidItem => Results.Problem(
            title: "Invalid collection item",
            detail: result.Error,
            statusCode: StatusCodes.Status400BadRequest),

        AddCollectionItemStatus.InvariantViolated => Results.Problem(
            title: "Collection invariant violated",
            detail: result.Error,
            statusCode: StatusCodes.Status400BadRequest),

        _ => Results.Ok(result.Collection)
    };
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
