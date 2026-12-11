namespace QuotesApi.Options;

// Typed view of the "Jwt" configuration section.
//
// record + init: once the binder has filled it in, nothing can change it, so no
// code can quietly edit configuration at runtime.
// TimeSpan instead of "AccessTokenMinutes": the unit is part of the type.
// In JSON or an environment variable it is written "00:15:00" (15 minutes) or
// "7.00:00:00" (7 days).
//
// SigningKey is a secret: it is never in appsettings.json. It comes from user
// secrets locally, Key Vault (or an App Service Key Vault reference) in Azure.
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    public string SigningKey { get; init; } = string.Empty;

    // C# 14 `field` keyword: the setter tidies the value it stores without a
    // hand-written backing field. A stray space in an environment variable
    // ("QuotesApi ") would otherwise make every token fail issuer validation.
    public string Issuer
    {
        get;
        init => field = value?.Trim() ?? string.Empty;
    } = string.Empty;

    public string Audience
    {
        get;
        init => field = value?.Trim() ?? string.Empty;
    } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; init; }

    public TimeSpan RefreshTokenLifetime { get; init; }

    // Only call after validation: JwtOptionsValidator has already proved the
    // value is Base64 and long enough.
    public byte[] GetSigningKeyBytes() => Convert.FromBase64String(SigningKey);
}
