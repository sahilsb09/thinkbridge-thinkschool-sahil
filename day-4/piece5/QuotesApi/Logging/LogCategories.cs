namespace QuotesApi;

// Log categories for code that has no class of its own to use with
// ILogger<T> (minimal API endpoints live in static classes).
// All start with "QuotesApi" so the "QuotesApi" level in appsettings.json
// applies to them, and each can still be tuned on its own.
public static class LogCategories
{
    public const string QuoteEndpoints = "QuotesApi.Endpoints.Quotes";
    public const string AuthEndpoints = "QuotesApi.Endpoints.Auth";
}
