namespace QuotesApi.Options;

// Startup checks for the auth configuration.
// Kept apart from AddJwtAuthentication so the rules can be unit tested
// without building a web host: each check is a plain method call.
// Every failure throws, so a misconfigured app refuses to start instead of
// running with a weak or missing signing key.
public static class AuthOptionsValidator
{
    // HS256 needs a key of at least 256 bits.
    public const int MinimumSigningKeyBytes = 32;

    // Validates the Jwt section and returns the decoded signing key.
    public static byte[] ValidateJwt(JwtOptions? options)
    {
        if (options is null)
            throw new InvalidOperationException("Jwt configuration is required.");

        if (string.IsNullOrWhiteSpace(options.Key))
            throw new InvalidOperationException("Jwt:Key configuration is required.");

        byte[] signingKeyBytes;

        try
        {
            signingKeyBytes = Convert.FromBase64String(options.Key);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException(
                "Jwt:Key must be a valid Base64-encoded signing key.");
        }

        if (signingKeyBytes.Length < MinimumSigningKeyBytes)
        {
            throw new InvalidOperationException(
                $"Jwt:Key must decode to at least {MinimumSigningKeyBytes} bytes for HS256.");
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
            throw new InvalidOperationException("Jwt:Issuer configuration is required.");

        if (string.IsNullOrWhiteSpace(options.Audience))
            throw new InvalidOperationException("Jwt:Audience configuration is required.");

        if (options.AccessTokenMinutes <= 0)
            throw new InvalidOperationException("Jwt:AccessTokenMinutes must be greater than zero.");

        return signingKeyBytes;
    }

    public static void ValidateEntra(EntraOptions? options)
    {
        if (options is null)
            throw new InvalidOperationException("Entra configuration is required.");

        if (string.IsNullOrWhiteSpace(options.TenantId))
            throw new InvalidOperationException("Entra:TenantId configuration is required.");

        if (string.IsNullOrWhiteSpace(options.ClientId))
            throw new InvalidOperationException("Entra:ClientId configuration is required.");
    }
}
