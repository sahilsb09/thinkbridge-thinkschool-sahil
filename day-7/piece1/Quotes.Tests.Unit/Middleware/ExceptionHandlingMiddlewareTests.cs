using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using QuotesApi.Middleware;

namespace Quotes.Tests.Unit.Middleware;

public sealed class ExceptionHandlingMiddlewareTests
{
    private static ExceptionHandlingMiddleware CreateMiddleware(RequestDelegate next) =>
        new(next, NullLogger<ExceptionHandlingMiddleware>.Instance);

    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/quotes/1";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<string> ReadBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return await new StreamReader(context.Response.Body).ReadToEndAsync();
    }

    [Fact]
    public async Task InvokeAsync_WhenNextSucceeds_LeavesResponseUntouched()
    {
        // Arrange
        var sut = CreateMiddleware(ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status201Created;
            return Task.CompletedTask;
        });
        var context = CreateContext();

        // Act
        await sut.InvokeAsync(context);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status201Created);
    }

    [Fact]
    public async Task InvokeAsync_WhenNextThrows_Returns500ProblemDetails()
    {
        // Arrange
        var sut = CreateMiddleware(_ => throw new InvalidOperationException("boom"));
        var context = CreateContext();

        // Act
        await sut.InvokeAsync(context);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        // Regression: this used to come out as "application/json" because
        // WriteAsJsonAsync replaced the content type set before it.
        context.Response.ContentType.Should().StartWith("application/problem+json");

        using var json = JsonDocument.Parse(await ReadBodyAsync(context));
        json.RootElement.GetProperty("status").GetInt32().Should().Be(500);
        json.RootElement.GetProperty("title").GetString()
            .Should().Be("An unexpected error occurred.");
        json.RootElement.GetProperty("instance").GetString()
            .Should().Be("/api/quotes/1");
    }

    [Fact]
    public async Task InvokeAsync_WhenNextThrows_DoesNotLeakExceptionDetails()
    {
        // Arrange: exception text can hold connection strings, SQL or stack
        // traces. None of it may reach the client.
        const string secret = "Server=prod-db;Password=hunter2";
        var sut = CreateMiddleware(_ => throw new InvalidOperationException(secret));
        var context = CreateContext();

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var body = await ReadBodyAsync(context);
        body.Should().NotContain("hunter2")
            .And.NotContain(nameof(InvalidOperationException))
            .And.NotContain("at QuotesApi");
    }

    [Fact]
    public async Task InvokeAsync_WhenClientCancelsRequest_DoesNotReport500()
    {
        // Arrange: the client hung up; nobody is listening for an error body.
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var context = CreateContext();
        context.RequestAborted = aborted.Token;
        var sut = CreateMiddleware(_ => throw new OperationCanceledException(aborted.Token));

        // Act
        var act = () => sut.InvokeAsync(context);

        // Assert
        await act.Should().NotThrowAsync();
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        (await ReadBodyAsync(context)).Should().BeEmpty();
    }

    [Fact]
    public async Task InvokeAsync_WhenCancellationIsNotFromClient_Returns500()
    {
        // Arrange: e.g. an internal timeout. The client is still waiting,
        // so this is a server error, not a silent cancel.
        var sut = CreateMiddleware(_ => throw new OperationCanceledException());
        var context = CreateContext();

        // Act
        await sut.InvokeAsync(context);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [Fact]
    public async Task InvokeAsync_WhenResponseHasAlreadyStarted_RethrowsOriginalException()
    {
        // Arrange: headers are already sent, so a 500 can no longer be written.
        var context = CreateContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        var original = new InvalidOperationException("failed mid-stream");
        var sut = CreateMiddleware(_ => throw original);

        // Act
        var act = () => sut.InvokeAsync(context);

        // Assert
        (await act.Should().ThrowAsync<InvalidOperationException>())
            .Which.Should().BeSameAs(original);
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }
}
