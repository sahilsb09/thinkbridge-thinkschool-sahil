
using Microsoft.AspNetCore.Mvc;
using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Extensions;

public static class QuoteEndpointExtensions
{
    public static IEndpointRouteBuilder MapQuoteEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/quotes");

        // GET /api/quotes?page=1&size=10
        group.MapGet("/", async (
            int page,
            int size,
            IQuoteRepository repository,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            if (page < 1 || size < 1 || size > 100)
            {
                var errors = new Dictionary<string, string[]>
                {
                    ["page"] = page < 1
                        ? ["Page must be at least 1."]
                        : [],
                    ["size"] = size < 1 || size > 100
                        ? ["Size must be between 1 and 100."]
                        : []
                };

                return Results.ValidationProblem(
                    errors,
                    title: "Invalid pagination parameters.");
            }

            logger.LogInformation(
                "Retrieving quotes. Page: {Page}, Size: {Size}",
                page, size);

            var quotes = await repository.GetPagedAsync(
                page, size, cancellationToken);

            return Results.Ok(quotes);
        });

        // POST /api/quotes
        group.MapPost("/", async (
            CreateQuoteRequest request,
            IQuoteRepository repository,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            var result = Quote.Create(request.Author, request.Text);

            if (!result.IsSuccess)
            {
                var errors = result.Errors
                    .GroupBy(error => error.Field)
                    .ToDictionary(
                        group => group.Key,
                        group => group.Select(error => error.Message).ToArray());

                return Results.ValidationProblem(
                    errors,
                    title: "Quote validation failed.");
            }

            var created = await repository.AddAsync(
                result.Quote!, cancellationToken);

            logger.LogInformation(
                "Created quote {QuoteId} by {Author}",
                created.Id, created.Author);

            return Results.Created(
                $"/api/quotes/{created.Id}", created);
        });

        // GET /api/quotes/{id}
        group.MapGet("/{id:int}", async (
            int id,
            IQuoteRepository repository,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            var quote = await repository.GetByIdAsync(
                id, cancellationToken);

            if (quote is null)
            {
                logger.LogWarning(
                    "Quote {QuoteId} was not found", id);

                return Results.NotFound();
            }

            return Results.Ok(quote);
        });

        // DELETE /api/quotes/{id}
        group.MapDelete("/{id:int}", async (
            int id,
            IQuoteRepository repository,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            var deleted = await repository.DeleteAsync(
                id, cancellationToken);

            if (!deleted)
            {
                logger.LogWarning(
                    "Cannot delete quote {QuoteId}: not found", id);

                return Results.NotFound();
            }

            logger.LogInformation(
                "Deleted quote {QuoteId}", id);

            return Results.NoContent();
        });

        return app;
    }
}
