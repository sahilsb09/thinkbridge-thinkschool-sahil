using QuotesApi.Abstractions;

namespace Quotes.Tests.Integration.Infrastructure;

// Starts at the real current time so tokens issued by the app are still
// valid for the JWT middleware, which checks expiry against real time.
// Tests move it forward with Advance() to exercise expiry rules.
public sealed class FakeClock(DateTimeOffset start) : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = start;

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}
