using Microsoft.Extensions.Options;

namespace QuotesApi.Options;

// The rules from Task 2's AuthOptionsValidator, now run by the options system
// itself: on startup (ValidateOnStart) and every time the options are rebuilt
// after a configuration change. Reports every problem at once instead of
// stopping at the first.
public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    // HS256 needs a key of at least 256 bits.
    public const int MinimumSigningKeyBytes = 32;

    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            failures.Add("Jwt:SigningKey is required. Set it with " +
                "'dotnet user-secrets set Jwt:SigningKey <base64-key>' locally, " +
                "or in Key Vault in Azure.");
        }
        else if (!TryDecode(options.SigningKey, out var keyBytes))
        {
            failures.Add("Jwt:SigningKey must be a valid Base64-encoded signing key.");
        }
        else if (keyBytes.Length < MinimumSigningKeyBytes)
        {
            failures.Add(
                $"Jwt:SigningKey must decode to at least {MinimumSigningKeyBytes} bytes for HS256.");
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
            failures.Add("Jwt:Issuer is required.");

        if (string.IsNullOrWhiteSpace(options.Audience))
            failures.Add("Jwt:Audience is required.");

        if (options.AccessTokenLifetime <= TimeSpan.Zero)
            failures.Add("Jwt:AccessTokenLifetime must be greater than zero, e.g. \"00:15:00\".");

        if (options.RefreshTokenLifetime <= TimeSpan.Zero)
            failures.Add("Jwt:RefreshTokenLifetime must be greater than zero, e.g. \"7.00:00:00\".");

        if (options.AccessTokenLifetime > TimeSpan.Zero
            && options.RefreshTokenLifetime > TimeSpan.Zero
            && options.RefreshTokenLifetime <= options.AccessTokenLifetime)
        {
            failures.Add("Jwt:RefreshTokenLifetime must be longer than Jwt:AccessTokenLifetime.");
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }

    private static bool TryDecode(string value, out byte[] bytes)
    {
        try
        {
            bytes = Convert.FromBase64String(value);
            return true;
        }
        catch (FormatException)
        {
            bytes = [];
            return false;
        }
    }
}
