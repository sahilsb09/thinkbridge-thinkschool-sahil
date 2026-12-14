using Azure.Identity;

namespace QuotesApi.Extensions;

public static class KeyVaultExtensions
{
    // e.g. https://kv-quotes-dev.vault.azure.net/
    public const string VaultUriSetting = "KeyVault:Uri";

    // Adds Azure Key Vault as a configuration source, so secrets are read at
    // startup instead of living in appsettings.json or code.
    //
    // Secret names map to configuration keys with "--" for ":":
    //   secret "ApplicationInsights--ConnectionString"
    //   -> configuration["ApplicationInsights:ConnectionString"]
    //
    // DefaultAzureCredential means no password anywhere: locally it uses
    // your `az login`; in Azure App Service it uses the app's managed identity.
    // The identity needs the "Key Vault Secrets User" role on the vault.
    //
    // Skipped when KeyVault:Uri is not set (tests, CI, offline development).
    public static IConfigurationManager AddQuotesKeyVault(this IConfigurationManager configuration)
    {
        var vaultUri = configuration[VaultUriSetting];

        if (string.IsNullOrWhiteSpace(vaultUri))
            return configuration;

        configuration.AddAzureKeyVault(new Uri(vaultUri), new DefaultAzureCredential());

        return configuration;
    }
}
