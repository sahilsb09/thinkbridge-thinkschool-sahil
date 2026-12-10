using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Authorization;

public static class AuthorizationPolicies
{
    public const string CanEditQuotes = "can-edit-quotes";
    public const string CanEditCollections = "can-edit-collections";

    public const string QuotesWriteScope = "quotes.write";
    public const string CollectionsWriteScope = "collections.write";

    // Registers every policy the API uses, so Program.cs and the test hosts
    // share one definition instead of duplicating policy strings.
    public static IServiceCollection AddQuotesAuthorization(
        this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(CanEditQuotes, policy =>
                policy.RequireClaim("scope", QuotesWriteScope));

            options.AddPolicy(CanEditCollections, policy =>
                policy.RequireClaim("scope", CollectionsWriteScope));
        });

        services.AddScoped<IAuthorizationHandler, QuoteOwnerAuthorizationHandler>();

        return services;
    }
}
