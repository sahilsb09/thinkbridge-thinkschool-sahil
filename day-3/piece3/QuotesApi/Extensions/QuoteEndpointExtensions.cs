
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuotesApi.Authorization;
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
            HttpContext httpContext,
            IQuoteRepository repository,
            ILogger<Program> logger,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User
                .FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrWhiteSpace(userId))
                return Results.Unauthorized();

            var validationResults = new List<ValidationResult>();

            Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                validationResults,
                validateAllProperties: true);

            var errors = validationResults
                .SelectMany(result => result.MemberNames.Select(member =>
                    new { Member = member, Error = result.ErrorMessage! }))
                .GroupBy(item => item.Member)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(item => item.Error).ToArray());

            if (string.IsNullOrWhiteSpace(request.Author))
                errors["Author"] = ["Author cannot be empty or whitespace."];

            if (string.IsNullOrWhiteSpace(request.Text))
                errors["Text"] = ["Quote text cannot be empty or whitespace."];

            if (errors.Count > 0)
                return Results.ValidationProblem(
                    errors,
                    title: "Quote validation failed.");

            var quote = new Quote
            {
                Author = request.Author.Trim(),
                Text = request.Text.Trim(),
                OwnerId = userId
            };

            var created = await repository.AddAsync(
                quote, cancellationToken);

            logger.LogInformation(
                "Created quote {QuoteId} by {Author}",
                created.Id, created.Author);

            return Results.Ok(created);
        }).RequireAuthorization(AuthorizationPolicies.CanEditQuotes);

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
            HttpContext httpContext,
            IAuthorizationService authorizationService,
            IQuoteRepository repository,
            ILogger<Program> logger,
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
                return Results.Forbid();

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
        }).RequireAuthorization();

        return app;
    }
}
