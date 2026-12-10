using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Telemetry;

namespace QuotesApi.Extensions;

public static class TelemetryExtensions
{
    // Standard OpenTelemetry setting for where to send traces,
    // e.g. http://localhost:4317 (the Aspire dashboard or Jaeger).
    public const string OtlpEndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public static IServiceCollection AddQuotesTelemetry(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var otlpEndpoint = configuration[OtlpEndpointSetting];

        services.AddOpenTelemetry()
            // The service name shown in Jaeger / the Aspire dashboard.
            .ConfigureResource(resource => resource.AddService(QuotesTelemetry.ServiceName))
            .WithTracing(tracing =>
            {
                tracing
                    // Custom spans (verify-password, rotate-refresh-token).
                    // Without AddSource, StartActivity returns null.
                    .AddSource(QuotesTelemetry.SourceName)
                    // One span per incoming HTTP request: the root of each trace.
                    .AddAspNetCoreInstrumentation()
                    // One child span per SQL command EF Core runs.
                    .AddEntityFrameworkCoreInstrumentation()
                    // One child span per outgoing HTTP call (e.g. Entra key download).
                    .AddHttpClientInstrumentation();

                // Only export when a collector is configured. Tests and CI
                // have none; an always-on exporter would keep retrying
                // localhost:4317 in the background.
                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                    tracing.AddOtlpExporter();
            });

        return services;
    }
}
