using Microsoft.Extensions.Configuration;
using QuotesApi.Extensions;

namespace Quotes.Tests.Unit.Configuration;

public sealed class AppInsightsConnectionStringTests
{
    private const string FromKeyVault = "InstrumentationKey=from-key-vault";
    private const string FromAppService = "InstrumentationKey=from-app-service";

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value))
            .Build();

    [Fact]
    public void WhenNothingIsConfigured_ReturnsNull()
    {
        // Tests and CI: Azure Monitor must stay off.
        TelemetryExtensions.GetAppInsightsConnectionString(Config()).Should().BeNull();
    }

    [Fact]
    public void ReadsTheKeyVaultSecret()
    {
        // Secret "ApplicationInsights--ConnectionString" arrives as this key.
        var config = Config(("ApplicationInsights:ConnectionString", FromKeyVault));

        TelemetryExtensions.GetAppInsightsConnectionString(config).Should().Be(FromKeyVault);
    }

    [Fact]
    public void FallsBackToTheAppServiceEnvironmentVariable()
    {
        var config = Config(("APPLICATIONINSIGHTS_CONNECTION_STRING", FromAppService));

        TelemetryExtensions.GetAppInsightsConnectionString(config).Should().Be(FromAppService);
    }

    [Fact]
    public void WhenBothAreSet_KeyVaultWins()
    {
        var config = Config(
            ("ApplicationInsights:ConnectionString", FromKeyVault),
            ("APPLICATIONINSIGHTS_CONNECTION_STRING", FromAppService));

        TelemetryExtensions.GetAppInsightsConnectionString(config).Should().Be(FromKeyVault);
    }
}
