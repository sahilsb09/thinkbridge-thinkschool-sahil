namespace Quotes.Tests.Integration.Infrastructure;

// Shapes the tests read responses into. Kept separate from the app's
// types so a renamed JSON property breaks the tests, as it would a client.
public sealed record QuoteDto(int Id, string Author, string Text, string OwnerId);

public sealed record CollectionItemDto(int QuoteId, DateTime AddedAt);

public sealed record CollectionDto(int Id, string Name, int OwnerId, List<CollectionItemDto> Items);

public sealed record TokensDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("access_token")] string AccessToken,
    [property: System.Text.Json.Serialization.JsonPropertyName("refresh_token")] string RefreshToken,
    [property: System.Text.Json.Serialization.JsonPropertyName("expires_in")] int ExpiresIn);
