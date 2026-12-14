using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi;
using QuotesApi.Models;
using QuotesApi.Repositories;
using Serilog.Core;
using Serilog.Events;

namespace Quotes.Tests.Integration;

// Guards the two logging rules:
//   1. Structured: values are separate properties, not baked into text.
//   2. Correlated: every line from one request carries the same TraceId,
//      and the caller gets that TraceId back in the X-Trace-Id header.
[Collection(SqlServerCollection.Name)]
public sealed class LoggingTests(SqlServerContainerFixture sqlServer)
{
    private const string RequestCompletedTemplate =
        "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";

    private QuotesApiFactory CreateFactory(
        CapturingLogSink sink, Action<IServiceCollection>? configureServices = null) =>
        new(sqlServer.CreateDatabaseConnectionString(),
            configureServices: services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                configureServices?.Invoke(services);
            });

    private static string TraceIdHeader(HttpResponseMessage response) =>
        response.Headers.GetValues(LogTemplates.TraceIdHeader).Single();

    [Fact]
    public async Task OverlappingHosts_KeepRequestLogsSeparate()
    {
        var firstSink = new CapturingLogSink();
        var secondSink = new CapturingLogSink();
        await using var first = CreateFactory(firstSink);
        var client = first.CreateClient();
        await TestData.SeedUserAsync(first, "alice@example.com", "Correct-Horse-1");
        await using var second = CreateFactory(secondSink);
        _ = second.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "alice@example.com", password = "Correct-Horse-1" });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var traceId = TraceIdHeader(response);
        var requestLog = await firstSink.WaitForAsync(e =>
            e.MessageTemplate.Text == RequestCompletedTemplate && e.PushedTraceId() == traceId);
        requestLog.Should().ContainSingle();
        firstSink.Events.Should().ContainSingle(e =>
            e.MessageTemplate.Text.StartsWith("User {UserId} logged in")
            && e.PushedTraceId() == traceId);
        secondSink.Events.Should().NotContain(e => e.PushedTraceId() == traceId);
    }

    [Fact]
    public async Task CreateQuote_AllLogLinesOfTheRequestShareTheTraceIdFromTheResponseHeader()
    {
        // Arrange
        var sink = new CapturingLogSink();
        await using var factory = CreateFactory(sink);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            TestAuth.Bearer(TestAuth.CreateAccessToken(factory, "7", "quotes.write"));

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes",
            new { author = "Seneca", text = "Luck is what happens when preparation meets opportunity." });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var traceId = TraceIdHeader(response);
        traceId.Should().NotBeNullOrWhiteSpace();

        var requestLog = await sink.WaitForAsync(e =>
            e.PushedTraceId() == traceId && e.MessageTemplate.Text == RequestCompletedTemplate);
        requestLog.Should().ContainSingle("the request summary line carries the TraceId");

        var created = sink.Events.Single(e =>
            e.MessageTemplate.Text == "Created quote {QuoteId} for user {UserId}");
        created.PushedTraceId().Should().Be(traceId,
            "app log lines written during the request carry the same TraceId");

        // Regression: {TraceId} in the console template prints Serilog's
        // built-in LogEvent.TraceId (from Activity.Current), not the pushed
        // property. Both must equal the header, or the console shows an ID
        // the customer never saw.
        created.TraceId.Should().NotBeNull();
        created.TraceId!.Value.ToHexString().Should().Be(traceId);
        requestLog.Single().TraceId!.Value.ToHexString().Should().Be(traceId);
    }

    [Fact]
    public async Task TwoRequests_GetDifferentTraceIds()
    {
        // Arrange
        var sink = new CapturingLogSink();
        await using var factory = CreateFactory(sink);
        var client = factory.CreateClient();

        // Act
        var first = await client.GetAsync("/api/quotes/1");
        var second = await client.GetAsync("/api/quotes/1");

        // Assert
        TraceIdHeader(first).Should().NotBe(TraceIdHeader(second));
    }

    [Fact]
    public async Task CreateQuote_LogsValuesAsSeparateProperties()
    {
        // Arrange
        var sink = new CapturingLogSink();
        await using var factory = CreateFactory(sink);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            TestAuth.Bearer(TestAuth.CreateAccessToken(factory, "7", "quotes.write"));

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes",
            new { author = "Seneca", text = "We suffer more in imagination than in reality." });
        var quote = await response.Content.ReadFromJsonAsync<QuoteDto>();

        // Assert: the template keeps placeholders, and the values are
        // queryable properties. With $"..." the template would already
        // contain the numbers and there would be no QuoteId property.
        var created = sink.Events.Single(e =>
            e.MessageTemplate.Text == "Created quote {QuoteId} for user {UserId}");
        created.Property("QuoteId").Should().Be(quote!.Id);
        created.Property("UserId").Should().Be("7");
        created.Properties["SourceContext"].ToString().Trim('"')
            .Should().Be(LogCategories.QuoteEndpoints);
    }

    [Fact]
    public async Task UnhandledException_ErrorLogCarriesTheRequestTraceId()
    {
        // Arrange: the error log is the line you need most during an
        // incident, so it must be inside the TraceId scope too.
        var sink = new CapturingLogSink();
        await using var factory = CreateFactory(sink, services =>
        {
            services.RemoveAll<IQuoteRepository>();
            services.AddScoped<IQuoteRepository, ThrowingQuoteRepository>();
        });
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/quotes/1");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        var error = sink.Events.Single(e => e.Level == LogEventLevel.Error
            && e.MessageTemplate.Text.StartsWith("Unhandled exception"));
        error.PushedTraceId().Should().Be(TraceIdHeader(response));
    }

    [Fact]
    public async Task FailedLogin_DoesNotLogEmailOrPassword()
    {
        // Arrange
        const string email = "alice@example.com";
        const string wrongPassword = "Wrong-Pa55word-123";
        var sink = new CapturingLogSink();
        await using var factory = CreateFactory(sink);
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, email, "Correct-Horse-1");

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email, password = wrongPassword });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var failed = sink.Events.Single(e => e.MessageTemplate.Text.StartsWith("Login failed"));
        failed.Property("Reason").Should().Be("WrongPassword");

        var everything = string.Join("\n", sink.Events.Select(e =>
            e.RenderMessage() + " " + string.Join(" ", e.Properties.Values)));
        everything.Should().NotContain(email).And.NotContain(wrongPassword);
    }

    private sealed class ThrowingQuoteRepository : IQuoteRepository
    {
        public Task<IReadOnlyList<Quote>> GetPagedAsync(int page, int size, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Database unavailable");

        public Task<Quote?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Database unavailable");

        public Task<IReadOnlyList<Quote>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Database unavailable");

        public Task<Quote> AddAsync(Quote quote, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Database unavailable");

        public Task<bool> DeleteAsync(int id, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Database unavailable");
    }
}
