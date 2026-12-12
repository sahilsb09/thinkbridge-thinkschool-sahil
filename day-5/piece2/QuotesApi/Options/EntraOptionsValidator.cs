using Microsoft.Extensions.Options;

namespace QuotesApi.Options;

public sealed class EntraOptionsValidator : IValidateOptions<EntraOptions>
{
    public ValidateOptionsResult Validate(string? name, EntraOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.TenantId))
            failures.Add("Entra:TenantId is required.");

        if (string.IsNullOrWhiteSpace(options.ClientId))
            failures.Add("Entra:ClientId is required.");

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
