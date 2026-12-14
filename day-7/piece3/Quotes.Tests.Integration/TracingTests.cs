using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Trace;
using Quotes.Tests.Integration.Infrastructure;
using QuotesApi;
using QuotesApi.Telemetry;
using Serilog.Core;

namespace Quotes.Tests.Integration;

// Checks the OpenTelemetry setup end to end against real SQL Server:
// one request = one trace, with nested EF Core spans and the custom spans,
// and the same TraceId as the logs and the X-Trace-Id header.
[Collection(SqlServerCollection.Name)]
public sealed class TracingTests(SqlServerContainerFixture sqlServer)
{
    private const string Email = "alice@example.com";
    private const string Password = "Correct-Horse-1";
    private const string EfCoreSource = "OpenTelemetry.Instrumentation.EntityFrameworkCore";

    // Spans are exported when they end. The request's root span ends after
    // the response is sent, so give it a moment to arrive.
    private static async Task<Activity> WaitForSpanAsync(
        List<Activity> spans, Func<Activity, bool> predicate)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            lock (spans)
            {
                var match = spans.FirstOrDefault(predicate);
                if (match is not null)
                    return match;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("Expected span was not exported.");
    }

    private static List<Activity> Snapshot(List<Activity> spans)
    {
        lock (spans)
            return spans.ToList();
    }

    private QuotesApiFactory CreateFactory(List<Activity> spans, CapturingLogSink? logs = null) =>
        new(sqlServer.CreateDatabaseConnectionString(),
            configureServices: services =>
            {
                services.ConfigureOpenTelemetryTracerProvider(tracing =>
                    tracing.AddInMemoryExporter(spans));

                if (logs is not null)
                    services.AddSingleton<ILogEventSink>(logs);
            });

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string password = Password) =>
        await client.PostAsJsonAsync("/api/auth/login", new { email = Email, password });

    [Fact]
    public async Task Login_ProducesOneTraceWithNestedSqlAndPasswordSpans()
    {
        // Arrange
        var spans = new List<Activity>();
        await using var factory = CreateFactory(spans);
        var client = factory.CreateClient();
        var user = await TestData.SeedUserAsync(factory, Email, Password);
        lock (spans) spans.Clear(); // ignore spans from seeding

        // Act
        var response = await LoginAsync(client);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var traceId = response.Headers.GetValues(LogTemplates.TraceIdHeader).Single();

        var request = await WaitForSpanAsync(spans, s =>
            s.Kind == ActivityKind.Server && s.TraceId.ToHexString() == traceId);
        request.GetTagItem("http.route").Should().Be("/api/auth/login");

        var trace = Snapshot(spans).Where(s => s.TraceId == request.TraceId).ToList();

        var sqlSpans = trace.Where(s => s.Source.Name == EfCoreSource).ToList();
        sqlSpans.Should().HaveCountGreaterThanOrEqualTo(2,
            "login reads the user and inserts a refresh token");
        sqlSpans.Should().OnlyContain(s => s.ParentSpanId == request.SpanId,
            "each SQL span is nested under the request span");

        var verify = trace.Single(s => s.DisplayName == QuotesTelemetry.Spans.VerifyPassword);
        verify.ParentSpanId.Should().Be(request.SpanId);
        verify.GetTagItem(QuotesTelemetry.Tags.UserId).Should().Be(user.Id);
        verify.GetTagItem(QuotesTelemetry.Tags.PasswordValid).Should().Be(true);
    }

    [Fact]
    public async Task Login_LogsAndTraceShareTheSameTraceId()
    {
        // Arrange
        var spans = new List<Activity>();
        var logs = new CapturingLogSink();
        await using var factory = CreateFactory(spans, logs);
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, Email, Password);

        // Act
        var response = await LoginAsync(client);

        // Assert: header, log line and span all carry one ID.
        var traceId = response.Headers.GetValues(LogTemplates.TraceIdHeader).Single();

        var loggedIn = logs.Events.Single(e => e.MessageTemplate.Text.StartsWith("User {UserId} logged in"));
        loggedIn.PushedTraceId().Should().Be(traceId);

        var verify = await WaitForSpanAsync(spans, s =>
            s.DisplayName == QuotesTelemetry.Spans.VerifyPassword);
        verify.TraceId.ToHexString().Should().Be(traceId);
    }

    [Fact]
    public async Task Login_WithWrongPassword_TagsPasswordInvalidAndRecordsNoCredentials()
    {
        // Arrange
        var spans = new List<Activity>();
        await using var factory = CreateFactory(spans);
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, Email, Password);
        const string wrongPassword = "Wrong-Pa55word-123";

        // Act
        var response = await LoginAsync(client, wrongPassword);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var verify = await WaitForSpanAsync(spans, s =>
            s.DisplayName == QuotesTelemetry.Spans.VerifyPassword);
        verify.GetTagItem(QuotesTelemetry.Tags.PasswordValid).Should().Be(false);

        // Spans are stored and shown like logs: no credentials in any tag.
        await WaitForSpanAsync(spans, s =>
            s.Kind == ActivityKind.Server && s.TraceId == verify.TraceId);
        var allTagValues = string.Join("\n", Snapshot(spans)
            .SelectMany(s => s.TagObjects)
            .Select(tag => tag.Value?.ToString()));
        allTagValues.Should().NotContain(Email).And.NotContain(wrongPassword);
    }

    [Fact]
    public async Task GetCollectionQuotes_UsesTwoSqlQueriesWhateverTheCollectionSize()
    {
        // Regression (Day 5): this endpoint used to fetch each quote in a
        // loop, one query per item (N+1). The trace is the evidence, so the
        // test counts SQL spans in the request's trace.
        // Arrange: 20 quotes, added to the collection in reverse ID order.
        var spans = new List<Activity>();
        await using var factory = CreateFactory(spans);
        var client = factory.CreateClient();
        var user = await TestData.SeedUserAsync(factory, Email, Password);

        var quoteIds = new List<int>();
        for (var i = 1; i <= 20; i++)
            quoteIds.Add((await TestData.SeedQuoteAsync(
                factory, $"Author {i}", $"Quote text {i}", user.Id.ToString())).Id);
        quoteIds.Reverse();

        var collection = await TestData.SeedCollectionAsync(
            factory, "Trace test", user.Id, [.. quoteIds]);
        lock (spans) spans.Clear(); // ignore spans from seeding

        // Act
        var response = await client.GetAsync($"/api/collections/{collection.Id}/quotes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var returnedIds = (await response.Content.ReadFromJsonAsync<List<IdDto>>())!
            .Select(q => q.Id);
        returnedIds.Should().Equal(quoteIds, "quotes come back in collection order");

        var traceId = response.Headers.GetValues(LogTemplates.TraceIdHeader).Single();
        var request = await WaitForSpanAsync(spans, s =>
            s.Kind == ActivityKind.Server && s.TraceId.ToHexString() == traceId);

        var sqlSpans = Snapshot(spans)
            .Where(s => s.TraceId == request.TraceId && s.Source.Name == EfCoreSource)
            .ToList();
        sqlSpans.Should().HaveCount(2,
            "one query loads the collection, one loads all its quotes (not one per item)");
    }

    private sealed record IdDto(int Id);

    [Fact]
    public async Task RefreshWithReusedToken_TagsReusedStatusAndRecordsReuseEvent()
    {
        // Arrange
        var spans = new List<Activity>();
        await using var factory = CreateFactory(spans);
        var client = factory.CreateClient();
        await TestData.SeedUserAsync(factory, Email, Password);
        var tokens = await (await LoginAsync(client)).Content.ReadFromJsonAsync<TokensDto>();
        await client.PostAsJsonAsync("/api/auth/refresh",
            new { refresh_token = tokens!.RefreshToken });

        // Act: replay the already-rotated token.
        var reuse = await client.PostAsJsonAsync("/api/auth/refresh",
            new { refresh_token = tokens.RefreshToken });

        // Assert
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var traceId = reuse.Headers.GetValues(LogTemplates.TraceIdHeader).Single();

        var rotate = await WaitForSpanAsync(spans, s =>
            s.DisplayName == QuotesTelemetry.Spans.RotateRefreshToken
            && s.TraceId.ToHexString() == traceId);
        rotate.GetTagItem(QuotesTelemetry.Tags.RefreshTokenStatus).Should().Be("Reused");
        rotate.Events.Should().Contain(e => e.Name == "refresh-token-reuse-detected");
    }
}
