
using System.Diagnostics;
using System.Security.Claims;
using QuotesApi;
using QuotesApi.Authorization;
using QuotesApi.Extensions;
using QuotesApi.Data;
using QuotesApi.Middleware;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using QuotesApi.Options;
using Serilog;
using Serilog.Context;

// Stage 1: a bootstrap logger, so a crash during startup (bad config,
// database down) is still written somewhere before the real logger exists.
using var bootstrapLogger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Secrets (e.g. the Application Insights connection string) come from
    // Azure Key Vault when KeyVault:Uri is set. Added first, so everything
    // below can read them like normal configuration.
    builder.Configuration.AddQuotesKeyVault();

    // Stage 2: the real logger. Serilog replaces the default .NET logging
    // providers; every ILogger<T> in the app now writes through Serilog.
    builder.Services.AddSerilog((services, logger) => logger
            // Log levels per category come from the "Serilog" section of
            // appsettings.json (and appsettings.Development.json).
            .ReadFrom.Configuration(builder.Configuration)
            // Picks up sinks registered in DI (tests register a capturing sink).
            .ReadFrom.Services(services)
            // Adds properties pushed with LogContext.PushProperty, e.g. TraceId.
            .Enrich.FromLogContext()
            .WriteTo.Console(outputTemplate: LogTemplates.Console),
        // Also pass every log event on to the other registered logging
        // providers. Azure Monitor receives logs through OpenTelemetry's
        // logging provider; without this, Serilog would swallow them and the
        // App Insights "traces" table would stay empty.
        writeToProviders: true,
        preserveStaticLogger: true);

    // OpenTelemetry: a span per request, per SQL command, per outgoing HTTP
    // call, plus the app's custom spans. Exported to OTLP (local dashboard)
    // and/or Azure Monitor (Application Insights) when configured. Its
    // TraceId is the same W3C ID the logs carry, so logs and traces correlate.
    builder.Services.AddQuotesTelemetry(builder.Configuration);

    // Typed, validated configuration sections (Jwt, Entra, Paging, SeedUser).
    builder.Services.AddQuotesOptions(builder.Configuration);

    builder.Services.AddInfrastructure(builder.Configuration);

    // Health checks, used by the container platform (Azure Container Apps
    // probes) and by people (curl /health). The database check opens a
    // connection to QuotesDb; it does not run a query on any table.
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<AppDbContext>("database");

    // Also registers the resilient "entra-metadata" HttpClient (retry,
    // circuit breaker, timeouts) that the Entra scheme uses to download
    // Entra ID's metadata and signing keys.
    builder.Services.AddJwtAuthentication();

    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("can-edit-quotes", policy =>
            policy.RequireClaim("scope", "quotes.write"));
    });

    builder.Services.AddScoped<IAuthorizationHandler, QuoteOwnerAuthorizationHandler>();

    var app = builder.Build();

    // Run every ValidateOnStart() check now. The host would also run them in
    // app.Run(), but that is after the database migrations below: a missing
    // Jwt:SigningKey should stop the app before it touches the database.
    app.Services.GetRequiredService<IStartupValidator>().Validate();

    // Correlation: every log line written while this request runs carries
    // the same TraceId. Registered first, so the request log and the error
    // middleware's log lines are inside the scope too.
    //
    // Which ID: the W3C trace ID of the request's Activity, with
    // ctx.TraceIdentifier only as a fallback. Serilog 3.1+ treats {TraceId}
    // in an output template as a built-in that prints Activity.Current's
    // trace ID, so pushing ctx.TraceIdentifier ("0HN...:00000001") would make
    // the header and the console lines show two different IDs. The W3C ID is
    // also what OpenTelemetry and Application Insights use.
    app.Use(async (context, next) =>
    {
        var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;

        // Returned to the caller, so a customer can quote it in a bug report.
        // Added in OnStarting (just before the response is sent), not now:
        // ExceptionHandlingMiddleware calls Response.Clear() on errors, which
        // wipes headers set earlier, and error responses need the ID most.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[LogTemplates.TraceIdHeader] = traceId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("TraceId", traceId))
        {
            await next(context);
        }
    });

    // One summary line per request ("HTTP GET /api/quotes/1 responded 200 in
    // 12.3 ms") instead of ASP.NET Core's many Information-level lines.
    app.UseSerilogRequestLogging(options =>
    {
        options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();
        options.EnrichDiagnosticContext = (diagnostics, httpContext) =>
        {
            var userId = httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is not null)
                diagnostics.Set("UserId", userId);
        };
    });

    app.UseMiddleware<ExceptionHandlingMiddleware>();

    app.UseAuthentication();
    app.UseAuthorization();

    await app.Services.ApplyMigrationsAsync(
        app.Lifetime.ApplicationStopping);

    if (app.Environment.IsDevelopment())
    {
        await using var scope = app.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        var seedUser = scope.ServiceProvider
            .GetRequiredService<IOptions<SeedUserOptions>>().Value;

        await DevelopmentUserSeeder.SeedAsync(
            dbContext,
            seedUser,
            app.Lifetime.ApplicationStopping);

        // Day 5: a collection of 50 quotes for the trace exercise.
        var testUserId = dbContext.Users
            .Where(u => u.Email == "test@example.com")
            .Select(u => u.Id)
            .First();

        var demoCollectionId = await DevelopmentDemoDataSeeder.SeedAsync(
            dbContext,
            testUserId,
            app.Lifetime.ApplicationStopping);

        app.Logger.LogInformation(
            "Demo collection {CollectionId} ready: GET /api/collections/{CollectionId}/quotes",
            demoCollectionId, demoCollectionId);
    }
    else
    {
        // Day 5 Task 7: outside Development, the same test user is seeded
        // only when SeedUser:Password is set (a Container App secret), so the
        // smoke test can log in to the deployed API. Without the secret,
        // production has no users and nothing changes.
        await using var scope = app.Services.CreateAsyncScope();
        var seedUser = scope.ServiceProvider
            .GetRequiredService<IOptions<SeedUserOptions>>().Value;

        if (!string.IsNullOrWhiteSpace(seedUser.Password))
        {
            await DevelopmentUserSeeder.SeedAsync(
                scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                seedUser,
                app.Lifetime.ApplicationStopping);

            app.Logger.LogInformation("Smoke-test user seeded (SeedUser:Password is set)");
        }
    }

    // /health: the app AND its database. 200 "Healthy" or 503 "Unhealthy".
    // Use it to confirm the real app is running and connected.
    app.MapHealthChecks("/health");

    // /health/live: runs no checks (Predicate false), so it only answers
    // "the process is up and serving requests". For liveness probes: a
    // database outage must not make the platform restart a working container.
    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = _ => false
    });

    app.MapQuoteEndpoints();

    app.MapCollectionEndpoints();

    app.MapAuthEndpoints();

    app.Run();
}
// HostAbortedException is how WebApplicationFactory stops Program after it
// has built the host for a test; it is not a crash.
catch (Exception exception) when (exception is not HostAbortedException)
{
    bootstrapLogger.Fatal(exception, "QuotesApi terminated unexpectedly during startup");
    throw;
}

// Exposes Program to WebApplicationFactory<Program> in the test projects.
public partial class Program;
