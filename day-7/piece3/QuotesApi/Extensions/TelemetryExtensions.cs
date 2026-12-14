using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Telemetry;

namespace QuotesApi.Extensions;

public static class TelemetryExtensions
{
    // Standard OpenTelemetry setting for where to send traces,
    // e.g. http://localhost:4317 (the Aspire dashboard or Jaeger).
    public const string OtlpEndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    // Application Insights connection string. Comes from Key Vault
    // (secret "ApplicationInsights--ConnectionString"), never from code or
    // appsettings.json. The second name is the one Azure App Service sets.
    public const string AppInsightsConnectionStringSetting = "ApplicationInsights:ConnectionString";
    public const string AppInsightsEnvironmentVariable = "APPLICATIONINSIGHTS_CONNECTION_STRING";

    public static IServiceCollection AddQuotesTelemetry(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var otlpEndpoint = configuration[OtlpEndpointSetting];
        var appInsightsConnectionString = GetAppInsightsConnectionString(configuration);
        var useAzureMonitor = !string.IsNullOrWhiteSpace(appInsightsConnectionString);

        var openTelemetry = services.AddOpenTelemetry()
            // The service name shown in Jaeger / the Aspire dashboard, and
            // as cloud_RoleName in Application Insights.
            .ConfigureResource(resource => resource.AddService(QuotesTelemetry.ServiceName))
            .WithTracing(tracing =>
            {
                tracing
                    // Custom spans (verify-password, rotate-refresh-token).
                    // Without AddSource, StartActivity returns null.
                    .AddSource(QuotesTelemetry.SourceName)
                    // One span per incoming HTTP request: the root of each trace.
                    .AddAspNetCoreInstrumentation()
                    // One child span per outgoing HTTP call (e.g. Entra key download).
                    .AddHttpClientInstrumentation();

                // One child span per SQL command, from exactly one source.
                // UseAzureMonitor() has SQL Client instrumentation built in
                // (and no switch to turn it off). Adding EF Core's as well
                // recorded every query twice in App Insights' dependencies
                // table. So: Azure Monitor -> its SQL Client spans;
                // otherwise (local dashboard, tests) -> EF Core spans.
                if (!useAzureMonitor)
                    tracing.AddEntityFrameworkCoreInstrumentation();

                // Only export when a collector is configured. Tests and CI
                // have none; an always-on exporter would keep retrying
                // localhost:4317 in the background.
                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                    tracing.AddOtlpExporter();
            });

        // Azure Monitor: sends traces (requests + dependencies), logs and
        // metrics to Application Insights. Same rule as OTLP: only when
        // configured, so tests and CI never try to reach Azure.
        if (useAzureMonitor)
        {
            openTelemetry.UseAzureMonitor(options =>
                options.ConnectionString = appInsightsConnectionString);
        }

        return services;
    }

    public static string? GetAppInsightsConnectionString(IConfiguration configuration) =>
        configuration[AppInsightsConnectionStringSetting] is { Length: > 0 } fromKeyVault
            ? fromKeyVault
            : configuration[AppInsightsEnvironmentVariable];
}
