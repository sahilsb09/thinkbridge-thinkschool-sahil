# Day 5 Task 6: Resilience with Polly

**Outgoing call protected:** Entra ID OpenID metadata and signing keys (JWKS), downloaded by JwtBearer's `EntraJwt` scheme from `login.microsoftonline.com`. This is the only outgoing HTTP call the API makes.
**Library:** `Microsoft.Extensions.Http.Resilience` 10.11.1 (Polly v8 underneath)
**Tests:** 195 passing (190 existing + 5 resilience tests)

## 1. HttpClient + resilience handler (`QuotesApi/Extensions/ResilienceExtensions.cs`)

```csharp
services.AddOptions<HttpResilienceOptions>()
    .BindConfiguration(HttpResilienceOptions.SectionName);

services.AddHttpClient("entra-metadata", client =>
    {
        // The pipeline's total timeout is the real limit.
        client.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    .AddResilienceHandler("default", (builder, context) =>
    {
        var options = context.ServiceProvider
            .GetRequiredService<IOptions<HttpResilienceOptions>>().Value;
        var logger = context.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("QuotesApi.Resilience");

        builder
            // 1. Total timeout: the whole call, all retries included (10 s).
            .AddTimeout(new TimeoutStrategyOptions
            {
                Name = "total-timeout",
                Timeout = options.TotalTimeout,
                OnTimeout = args =>
                {
                    logger.LogError("{Client}: gave up after the total timeout of {TimeoutMs} ms",
                        "entra-metadata", args.Timeout.TotalMilliseconds);
                    return default;
                }
            })
            // 2. Retry: 3 retries, exponential backoff with jitter; every retry logged.
            .AddRetry(new HttpRetryStrategyOptions
            {
                Name = "retry",
                MaxRetryAttempts = options.MaxRetryAttempts,     // 3
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = options.RetryBaseDelay,                  // 1 s
                OnRetry = args =>
                {
                    logger.LogWarning(
                        "{Client}: retry {RetryNumber} of {MaxRetries} after {Outcome}; waiting {DelayMs:F0} ms",
                        "entra-metadata", args.AttemptNumber + 1, options.MaxRetryAttempts,
                        Describe(args.Outcome), args.RetryDelay.TotalMilliseconds);
                    return default;
                }
            })
            // 3. Circuit breaker: opens at 50% failures over 30 s.
            .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                Name = "circuit-breaker",
                FailureRatio = options.FailureRatio,             // 0.5
                SamplingDuration = options.SamplingDuration,     // 30 s
                MinimumThroughput = options.MinimumThroughput,   // 5
                BreakDuration = options.BreakDuration,           // 30 s
                OnOpened = args => { logger.LogError("{Client}: circuit OPENED for {BreakSeconds} s after {Outcome}", ...); return default; },
                OnHalfOpened = _ => { logger.LogInformation("{Client}: circuit half-open, trying one call", ...); return default; },
                OnClosed = _ => { logger.LogInformation("{Client}: circuit closed again", ...); return default; }
            })
            // 4. Attempt timeout: one slow attempt is cut off and retried (3 s).
            .AddTimeout(new TimeoutStrategyOptions
            {
                Name = "attempt-timeout",
                Timeout = options.AttemptTimeout
            });
    });
```

**Order:** in Polly, the first strategy added is the **outermost**:

```
total timeout (10 s) ─► retry (3×, exponential + jitter) ─► circuit breaker ─► attempt timeout (3 s) ─► HTTP
```

The task's sketch (`AddRetry().AddCircuitBreaker().AddTimeout()`) would make the timeout the innermost strategy, so it would limit **each attempt** to 10 s, and the total could reach about 40 s plus the waits. Putting the total timeout first makes "10 s total" true.

### Defaults (`QuotesApi/Options/HttpResilienceOptions.cs`)

| Setting | Value | Task default |
|---|---|---|
| `MaxRetryAttempts` | 3 | 3 retries ✅ |
| `RetryBaseDelay` | 1 s, exponential + jitter (~1 s, 2 s, 4 s) | exponential, jittered ✅ |
| `FailureRatio` / `SamplingDuration` | 0.5 / 30 s | 50% over 30 s ✅ |
| `MinimumThroughput` | 5 | (the library default of 100 would never be reached by this rarely-called client) |
| `BreakDuration` | 30 s | |
| `TotalTimeout` | 10 s | 10 s total ✅ |
| `AttemptTimeout` | 3 s | (extra: per attempt) |

### Wiring: JwtBearer uses the client (`AuthenticationExtensions.cs`)

```csharp
public static IServiceCollection AddJwtAuthentication(this IServiceCollection services)
{
    // The EntraJwt scheme downloads Entra's signing keys through this
    // resilient client, so the two are always registered together.
    services.AddEntraMetadataHttpClient();
    ...
    services.AddOptions<JwtBearerOptions>(AuthSchemeSelector.EntraJwtScheme)
        .Configure<IOptions<EntraOptions>, IHttpClientFactory>((options, entraOptions, httpClientFactory) =>
        {
            options.Backchannel = httpClientFactory.CreateClient("entra-metadata");
            options.Authority = entraOptions.Value.Authority;
            ...
        });
}
```

Without `Backchannel`, JwtBearer creates its own plain `HttpClient`, with no retry, no circuit breaker and a 60 s timeout.

## 2. The test: force a transient failure (`Quotes.Tests.Unit/Resilience/EntraMetadataResilienceTests.cs`)

The tests build the app's **real** registrations (`AddQuotesOptions`, `AddJwtAuthentication`). Only the network is replaced, by a fake handler that counts attempts:

```csharp
[Fact]
public async Task TransientFailures_AreRetriedAndEachRetryIsLogged()
{
    // Two 503s, then success.
    var network = new FakeNetwork((_, call) =>
        call <= 2 ? Status(HttpStatusCode.ServiceUnavailable) : Json("{}"));
    using var provider = BuildProvider(network);

    var response = await CreateClient(provider).GetAsync(MetadataUrl);

    PrintLogs(provider);
    response.StatusCode.Should().Be(HttpStatusCode.OK);
    network.Calls.Should().Be(3, "1 first attempt + 2 retries");

    var retries = RetryLogs(provider);
    retries.Should().HaveCount(2);
    retries.Should().AllSatisfy(r => r.Level.Should().Be(LogLevel.Warning));
    retries[0].Message.Should().Contain("retry 1 of 3").And.Contain("503 ServiceUnavailable");
    retries[1].Message.Should().Contain("retry 2 of 3").And.Contain("503 ServiceUnavailable");
}

// BuildProvider (excerpt): the app's registrations, network faked
services.AddLogging(logging => logging.AddFakeLogging());
services.AddQuotesOptions(configuration);
services.AddJwtAuthentication();
services.AddHttpClient("entra-metadata")
    .ConfigurePrimaryHttpMessageHandler(() => network);
```

| Test | Forced failure | Result |
|---|---|---|
| `TransientFailures_AreRetriedAndEachRetryIsLogged` | 503, 503, 200 | 200 after 3 attempts; 2 retry warnings |
| `JwtBearer_DownloadsEntraMetadataThroughTheResilientClient` | first metadata download 503 | The real `EntraJwt` `ConfigurationManager` gets the metadata after a logged retry |
| `PersistentFailure_IsReturnedNotSwallowed_AfterThreeLoggedRetries` | 503 always | 4 attempts, 3 retry warnings, the caller still gets 503 |
| `CircuitBreaker_OpensAfterRepeatedFailures_AndThenFailsFastWithoutCallingEntra` | 503 always | The 5th failure opens the circuit (Error log); the next calls throw `BrokenCircuitException` with no network call |
| `TotalTimeout_StopsAHangingCall_AndIsLogged` | no answer | Stopped by the total timeout (300 ms in the test), Error log |

Retry delays are shortened to ~10 ms through configuration (`HttpResilience:RetryBaseDelay`), so the tests run in milliseconds. Production keeps the 1 s default.

## 3. Retry logs

```
dotnet test day-5\piece6\Quotes.Tests.Unit --filter "FullyQualifiedName~EntraMetadataResilienceTests" --logger "console;verbosity=detailed"

  Passed ...EntraMetadataResilienceTests.TransientFailures_AreRetriedAndEachRetryIsLogged [36 ms]
  Standard Output Messages:
 [Warning] QuotesApi.Resilience: entra-metadata: retry 1 of 3 after 503 ServiceUnavailable; waiting 3 ms
 [Warning] QuotesApi.Resilience: entra-metadata: retry 2 of 3 after 503 ServiceUnavailable; waiting 11 ms

  Passed ...EntraMetadataResilienceTests.JwtBearer_DownloadsEntraMetadataThroughTheResilientClient [175 ms]
  Standard Output Messages:
 [Warning] QuotesApi.Resilience: entra-metadata: retry 1 of 3 after 503 ServiceUnavailable; waiting 6 ms

  Passed ...EntraMetadataResilienceTests.PersistentFailure_IsReturnedNotSwallowed_AfterThreeLoggedRetries [77 ms]
  Standard Output Messages:
 [Warning] QuotesApi.Resilience: entra-metadata: retry 1 of 3 after 503 ServiceUnavailable; waiting 14 ms
 [Warning] QuotesApi.Resilience: entra-metadata: retry 2 of 3 after 503 ServiceUnavailable; waiting 6 ms
 [Warning] QuotesApi.Resilience: entra-metadata: retry 3 of 3 after 503 ServiceUnavailable; waiting 16 ms

  Passed ...EntraMetadataResilienceTests.CircuitBreaker_OpensAfterRepeatedFailures_AndThenFailsFastWithoutCallingEntra [597 ms]
  Standard Output Messages:
 [Warning] QuotesApi.Resilience: entra-metadata: retry 1 of 3 after 503 ServiceUnavailable; waiting 8 ms
 [Warning] QuotesApi.Resilience: entra-metadata: retry 2 of 3 after 503 ServiceUnavailable; waiting 18 ms
 [Warning] QuotesApi.Resilience: entra-metadata: retry 3 of 3 after 503 ServiceUnavailable; waiting 11 ms
 [Error] QuotesApi.Resilience: entra-metadata: circuit OPENED for 30 s after 503 ServiceUnavailable
 [Warning] QuotesApi.Resilience: entra-metadata: retry 1 of 3 after 503 ServiceUnavailable; waiting 12 ms

  Passed ...EntraMetadataResilienceTests.TotalTimeout_StopsAHangingCall_AndIsLogged [345 ms]
  Standard Output Messages:
 [Error] QuotesApi.Resilience: entra-metadata: gave up after the total timeout of 300 ms

Test summary: total: 5, failed: 0, succeeded: 5, skipped: 0, duration: 3.9s
```

**Reading the logs:**
- **Jitter is visible:** the waits aren't a clean 10 → 20 → 40 ms (e.g. 14, 6, 16 ms). Polly's jittered backoff spreads them randomly around the exponential curve, so many instances don't retry at the same moment.
- **Circuit breaker:** the first call made 4 failed attempts (3 retries). On the second call, the 5th failure opened the circuit (minimum 5 calls, 100% failing). Its retry then hit the open circuit and failed fast with `BrokenCircuitException`, with no further network call.
- **Nothing is swallowed:** after the last retry the 503 is returned to the caller (JwtBearer then rejects the token and logs it). An open circuit or a timeout is thrown as an exception, and logged as an Error.

## 4. CI

`.github/workflows/ci.yml` now builds and tests `day-5/piece6`, because this task changes app code.
