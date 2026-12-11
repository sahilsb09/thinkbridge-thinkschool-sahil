
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using QuotesApi.Authorization;
using QuotesApi.Contracts;
using QuotesApi.Models;
using QuotesApi.Options;
using QuotesApi.Repositories;
using QuotesApi.Validation;

namespace QuotesApi.Extensions;

public static class QuoteEndpointExtensions
{
    public static IEndpointRouteBuilder MapQuoteEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/quotes");

        // A named category instead of ILogger<Program>: "Program" sits outside
        // the QuotesApi namespace, so a level set for "QuotesApi" in
        // appsettings.json would never apply to these lines.
        var logger = app.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(LogCategories.QuoteEndpoints);

        // GET /api/quotes?page=1&size=10
        // IOptionsSnapshot: the page-size limit is read once per request, so a
        // new Paging:MaxPageSize in appsettings.json applies from the next
        // request without a restart.
        group.MapGet("/", async (
            int page,
            int size,
            IQuoteRepository repository,
            IOptionsSnapshot<PagingOptions> paging,
            CancellationToken cancellationToken) =>
        {
            var maxPageSize = paging.Value.MaxPageSize;

            if (page < 1 || size < 1 || size > maxPageSize)
            {
                var errors = new Dictionary<string, string[]>
                {
                    ["page"] = page < 1
                        ? ["Page must be at least 1."]
                        : [],
                    ["size"] = size < 1 || size > maxPageSize
                        ? [$"Size must be between 1 and {maxPageSize}."]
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
            HttpContext httpContext,
            IQuoteRepository repository,
            CreateQuoteRequestValidator validator,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User
                .FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrWhiteSpace(userId))
                return Results.Unauthorized();

            var errors = validator.Validate(request);

            if (errors.Count > 0)
                return Results.ValidationProblem(
                    errors,
                    title: "Quote validation failed.");

            var result = Quote.Create(request.Author, request.Text, userId);

            if (!result.IsSuccess)
                return Results.ValidationProblem(
                    new Dictionary<string, string[]>
                    {
                        ["Quote"] = result.Errors.ToArray()
                    },
                    title: "Quote validation failed.");

            var quote = result.Value!;

            var created = await repository.AddAsync(
                quote, cancellationToken);

            logger.LogInformation(
                "Created quote {QuoteId} for user {UserId}",
                created.Id, userId);

            return Results.Ok(created);
        }).RequireAuthorization("can-edit-quotes");

        // GET /api/quotes/{id}
        group.MapGet("/{id:int}", async (
            int id,
            IQuoteRepository repository,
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
            HttpContext httpContext,
            IAuthorizationService authorizationService,
            IQuoteRepository repository,
            CancellationToken cancellationToken) =>
        {
            var quote = await repository.GetByIdAsync(
                id, cancellationToken);

            if (quote is null)
            {
                logger.LogWarning(
                    "Cannot delete quote {QuoteId}: not found", id);

                return Results.NotFound();
            }

            var authorizationResult = await authorizationService.AuthorizeAsync(
                httpContext.User, quote, new QuoteOwnerRequirement());

            if (!authorizationResult.Succeeded)
            {
                logger.LogWarning(
                    "User {UserId} is not allowed to delete quote {QuoteId} owned by {OwnerId}",
                    httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value,
                    id,
                    quote.OwnerId);

                return Results.Forbid();
            }

            var deleted = await repository.DeleteAsync(
                id, cancellationToken);

            if (!deleted)
            {
                logger.LogWarning(
                    "Cannot delete quote {QuoteId}: not found", id);

                return Results.NotFound();
            }

            logger.LogInformation(
                "Deleted quote {QuoteId} for user {UserId}",
                id,
                httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value);

            return Results.NoContent();
        }).RequireAuthorization();

        return app;
    }
}
