using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace Quotes.Tests.Integration.Infrastructure;

// Keeps every Serilog event in memory so tests can check what was logged.
// Registered as an ILogEventSink; Program.cs picks it up through
// ReadFrom.Services(services).
public sealed class CapturingLogSink : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public IReadOnlyList<LogEvent> Events => _events.ToArray();

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);

    // Serilog writes the request summary after the response is sent, so a
    // test may need to wait a moment for it to arrive.
    public async Task<IReadOnlyList<LogEvent>> WaitForAsync(
        Func<LogEvent, bool> predicate, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));

        while (DateTime.UtcNow < deadline)
        {
            var matches = Events.Where(predicate).ToList();
            if (matches.Count > 0)
                return matches;

            await Task.Delay(25);
        }

        return [];
    }
}

public static class LogEventExtensions
{
    // A scalar property's raw value, e.g. QuoteId.
    public static object? Property(this LogEvent logEvent, string name) =>
        logEvent.Properties.TryGetValue(name, out var value) && value is ScalarValue scalar
            ? scalar.Value
            : null;

    public static string? PushedTraceId(this LogEvent logEvent) =>
        logEvent.Property("TraceId") as string;
}
