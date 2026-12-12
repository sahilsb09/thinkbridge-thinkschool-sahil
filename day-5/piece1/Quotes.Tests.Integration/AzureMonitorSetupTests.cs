using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi;

namespace Quotes.Tests.Integration;

// Application Insights itself can't run in a test, but the two things that
// decide whether data reaches it can:
//   1. Serilog must pass log events on to OpenTelemetry's logging provider
//      (that's the path Azure Monitor uses), with properties intact.
//   2. Without a connection string, nothing Azure is registered.
[Collection(SqlServerCollection.Name)]
public sealed class AzureMonitorSetupTests(SqlServerContainerFixture sqlServer)
{
    [Fact]
    public async Task LogEvents_ReachOpenTelemetryLogging_WithPropertiesAsAttributes()
    {
        // Arrange: stand-in for Azure Monitor's log exporter.
        var records = new List<LogRecord>();
        await using var factory = new QuotesApiFactory(
            sqlServer.CreateDatabaseConnectionString(),
            configureServices: services => services
                .AddOpenTelemetry()
                .WithLogging(logging => logging.AddInMemoryExporter(records)));
        var client = factory.CreateClient();
        var user = await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });

        // Assert: in App Insights this record lands in the "traces" table,
        // with UserId under customDimensions and the TraceId as operation_Id.
        var traceId = response.Headers.GetValues(LogTemplates.TraceIdHeader).Single();

        LogRecord loggedIn;
        lock (records)
            loggedIn = records.Single(r => r.Body?.StartsWith("User {UserId} logged in") == true
                || r.FormattedMessage?.StartsWith($"User {user.Id} logged in") == true);

        var attributes = loggedIn.Attributes!.ToDictionary(a => a.Key, a => a.Value);
        attributes.Should().ContainKey("UserId");
        attributes["UserId"]?.ToString().Should().Be(user.Id.ToString());
        loggedIn.TraceId.ToHexString().Should().Be(traceId,
            "App Insights joins logs to requests through this ID (operation_Id)");
    }

    [Fact]
    public async Task WithAzureMonitor_EachSqlQueryIsRecordedOnce()
    {
        // Arrange: Azure Monitor switched on with a fake connection string
        // pointing at a closed local port, so nothing leaves the machine.
        // Offline storage and Live Metrics are off so the test leaves no
        // files behind and opens no extra connections.
        const string fakeConnectionString =
            "InstrumentationKey=00000000-0000-0000-0000-000000000000;" +
            "IngestionEndpoint=http://127.0.0.1:9/";
        var spans = new List<System.Diagnostics.Activity>();
        await using var factory = new QuotesApiFactory(
            sqlServer.CreateDatabaseConnectionString(),
            settings: new Dictionary<string, string>
            {
                ["ApplicationInsights:ConnectionString"] = fakeConnectionString
            },
            configureServices: services =>
            {
                services.Configure<Azure.Monitor.OpenTelemetry.AspNetCore.AzureMonitorOptions>(options =>
                {
                    options.DisableOfflineStorage = true;
                    options.EnableLiveMetrics = false;
                    // Azure Monitor samples by default (a few traces per second).
                    // Startup's migration queries can use up that budget and the
                    // login trace is then dropped, so record everything here.
                    options.TracesPerSecond = null;
                    options.SamplingRatio = 1.0F;
                });
                services.ConfigureOpenTelemetryTracerProvider(tracing =>
                    tracing.AddInMemoryExporter(spans));
            });
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, "alice@example.com", "Correct-Horse-1");

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });

        // Assert: login runs 2 queries (find user, insert refresh token).
        // Before the fix, EF Core and Azure Monitor's SQL Client
        // instrumentation both recorded them: 4 SQL spans.
        var traceId = response.Headers.GetValues(LogTemplates.TraceIdHeader).Single();
        await Task.Delay(500); // let the request span and its children end

        List<System.Diagnostics.Activity> sqlSpans;
        lock (spans)
            sqlSpans = spans
                .Where(s => s.TraceId.ToHexString() == traceId
                    && s.Kind == System.Diagnostics.ActivityKind.Client
                    && (s.GetTagItem("db.system") ?? s.GetTagItem("db.system.name")) is not null)
                .ToList();

        sqlSpans.Should().HaveCount(2, "each SQL query must be recorded exactly once");
    }

    [Fact]
    public async Task WithoutConnectionString_NoAzureMonitorServicesAreRegistered()
    {
        // Arrange: the default test setup, like CI: no Key Vault, no
        // Application Insights connection string.
        IServiceCollection? registered = null;
        await using var factory = new QuotesApiFactory(
            sqlServer.CreateDatabaseConnectionString(),
            configureServices: services => registered = services);

        // Act
        _ = factory.Services;

        // Assert
        registered.Should().NotBeNull();
        registered!.Should().NotContain(descriptor =>
            (descriptor.ServiceType.Namespace ?? "").StartsWith("Azure.Monitor")
            || (descriptor.ImplementationType != null
                && (descriptor.ImplementationType.Namespace ?? "").StartsWith("Azure.Monitor")));
    }
}
