namespace QuotesApi.Options;

// Settings for the resilience pipeline on outgoing HTTP calls (section
// "HttpResilience"). The defaults are the values used in production; there is
// nothing in appsettings.json. Tests override them (e.g. tiny retry delays)
// so they run in milliseconds instead of seconds.
public sealed class HttpResilienceOptions
{
    public const string SectionName = "HttpResilience";

    // Retry: 3 retries (4 attempts in total), exponential backoff with jitter.
    // Base delay 1 s gives roughly 1 s, 2 s, 4 s, each randomly spread.
    public int MaxRetryAttempts { get; set; } = 3;
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    // Circuit breaker: opens when at least half of the calls fail within
    // 30 seconds, but only once there were at least MinimumThroughput calls
    // in that window (the library default of 100 would never be reached by
    // a client that is called a few times a day).
    public double FailureRatio { get; set; } = 0.5;
    public TimeSpan SamplingDuration { get; set; } = TimeSpan.FromSeconds(30);
    public int MinimumThroughput { get; set; } = 5;
    public TimeSpan BreakDuration { get; set; } = TimeSpan.FromSeconds(30);

    // Timeouts: the whole call including every retry and wait, and each
    // single attempt.
    public TimeSpan TotalTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(3);
}
