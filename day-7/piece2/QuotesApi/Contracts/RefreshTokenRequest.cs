using System.Text.Json.Serialization;

namespace QuotesApi.Contracts;

public sealed class RefreshTokenRequest
{
    [JsonPropertyName("refresh_token")]
    public string RefreshToken { get; set; } = string.Empty;
}
