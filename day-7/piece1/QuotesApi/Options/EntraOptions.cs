namespace QuotesApi.Options;

// Typed view of the "Entra" section. Not secret: the tenant and client IDs
// appear in every Entra token anyway.
public sealed record EntraOptions
{
    public const string SectionName = "Entra";

    public string TenantId { get; init; } = string.Empty;
    public string ClientId { get; init; } = string.Empty;

    public string Authority => $"https://login.microsoftonline.com/{TenantId}/v2.0";
}
