# Day 5 Task 6: Resilience with Polly (learning notes)

## 1. What I built, in one paragraph

My API makes one outgoing HTTP call: JwtBearer downloads Entra ID's OpenID metadata and signing keys (JWKS) from `login.microsoftonline.com` to validate Entra tokens. I registered a named HttpClient, `entra-metadata`, with a Polly resilience pipeline (total timeout → retry with exponential backoff and jitter → circuit breaker → per-attempt timeout), logged every retry, circuit change and timeout, and gave this client to JwtBearer as its `Backchannel`. Five unit tests force failures with a fake network handler and show the retry logs.

## 2. Why resilience?

Network calls fail in two ways:

| Kind | Example | Right reaction |
|---|---|---|
| **Transient** | dropped connection, `503`, `429`, a slow reply | **Retry** after a short wait; it will probably work |
| **Persistent** | the service is down for minutes, `401`, `404` | **Stop calling** (circuit breaker) and fail fast; retrying only adds load |

Without a policy, a hanging call keeps a request thread waiting (default `HttpClient.Timeout` is **100 s**), and one blip becomes a user-facing error.

## 3. The four strategies

| Strategy | What it does | My setting |
|---|---|---|
| **Total timeout** | Upper limit for the whole call, retries and waits included | 10 s |
| **Retry** | Tries again on transient failures (HttpRequestException, 5xx, 408, 429, attempt timeout) | 3 retries, exponential, jitter, base 1 s |
| **Circuit breaker** | After too many failures, stops calling for a while | opens at 50% failures over 30 s (min 5 calls), stays open 30 s |
| **Attempt timeout** | Limit for one attempt, so one slow try doesn't use up the total | 3 s |

### Exponential backoff + jitter
- **Exponential:** waits grow ~1 s, 2 s, 4 s. That gives the service time to recover.
- **Jitter:** each wait is randomised. Without it, 100 instances that failed at the same moment retry at the same moment again (a "thundering herd"). My test logs show it: 14 ms, 6 ms, 16 ms instead of a clean 10, 20, 40.

### Circuit breaker states
```
CLOSED ──(failure ratio ≥ 50% over 30 s, ≥ 5 calls)──► OPEN ──(30 s)──► HALF-OPEN
  ▲                                                                       │
  └────────────── trial call succeeds ◄───────────────────────────────────┤
                  trial call fails ──► OPEN again ◄───────────────────────┘
```
- **Closed:** calls go through; failures are counted.
- **Open:** calls fail immediately with `BrokenCircuitException`; the service isn't called at all.
- **Half-open:** one trial call decides whether to close or open again.

**MinimumThroughput:** the library default is **100** calls per sampling window. Entra metadata is downloaded rarely, so the circuit would *never* open. I set 5. Always check this setting for low-traffic clients.

## 4. Order matters (the most important lesson)

In Polly v8, **the first strategy added is the outermost**.

```
total timeout ─► retry ─► circuit breaker ─► attempt timeout ─► HTTP
```

| If you... | Then... |
|---|---|
| add the timeout **last** (as in the task's sketch) | it is per attempt: 10 s × 4 attempts + waits ≈ 47 s total, not 10 s |
| put the circuit breaker **outside** the retry | it sees only one result per call, so 4 failed attempts count as 1 failure |
| put the circuit breaker **inside** the retry (mine) | every attempt counts, and once it opens, the remaining retries fail fast |
| put the attempt timeout **innermost** (mine) | a hanging attempt is cut off at 3 s and retried |

This is the same order as Microsoft's `AddStandardResilienceHandler()`, which I could have used instead. I built it by hand to show each strategy and add logging to each.

## 5. Wiring it into JwtBearer: `Backchannel`

```csharp
options.Backchannel = httpClientFactory.CreateClient("entra-metadata");
```
- JwtBearer uses `Backchannel` for its metadata and JWKS downloads. If it's not set, JwtBearer creates its **own plain HttpClient**, without retries or a circuit breaker.
- It must be set **before** JwtBearer's post-configure step creates the `ConfigurationManager`. Setting it in `Configure(...)` does that.
- JwtBearer keeps that HttpClient for the app's lifetime, so IHttpClientFactory's handler rotation (which normally picks up DNS changes) doesn't apply. Hence `SocketsHttpHandler { PooledConnectionLifetime = 5 min }`.
- `client.Timeout = InfiniteTimeSpan`, so only the pipeline's timeouts apply.

## 6. "Never silently swallow failures"

| Situation | What happens | Log |
|---|---|---|
| Retry | the next attempt runs | **Warning** `retry N of 3 after 503 ...; waiting X ms` |
| All retries fail | the last 503 is **returned** to the caller | 3 retry warnings |
| Circuit opens | `BrokenCircuitException` thrown | **Error** `circuit OPENED for 30 s` |
| Total timeout | `TimeoutRejectedException` thrown | **Error** `gave up after the total timeout` |

The pipeline makes failures *survivable*, not *invisible*.

## 7. How I tested it

- **Real registrations, fake network:** the tests call the app's own `AddJwtAuthentication()` and only replace the **primary handler** with `FakeNetwork`, which returns scripted responses and counts calls. The resilience handler stays on top, so the real pipeline is tested.
- **Counting calls proves behaviour:** 503, 503, 200 → `Calls == 3`. An open circuit → `Calls` stays at 5.
- **FakeLogger** (`Microsoft.Extensions.Diagnostics.Testing`): `AddFakeLogging()` captures log records, so the tests assert the retry **logs** too, not just the result.
- **Fast tests:** delays come from configuration (`HttpResilience:RetryBaseDelay = 10 ms`), so the tests take milliseconds; production keeps 1 s. Making the policy configurable made it testable.
- **End to end:** one test resolves the real `EntraJwt` `JwtBearerOptions` and calls `ConfigurationManager.GetConfigurationAsync()`, proving JwtBearer actually uses the resilient client.

## 8. The mistake I hit: 13 failing tests

At first I registered the HttpClient in `Program.cs` and used it in `AddJwtAuthentication()`. The integration test host calls `AddJwtAuthentication()` **without** `Program.cs`, so the `entra-metadata` client and `IHttpClientFactory` were missing → 13 failures.

**Fix:** `AddJwtAuthentication()` registers the client itself. **Lesson:** an extension method should register everything it depends on, so every caller gets a working setup. But register a resilience handler **only once**: adding it twice would put two pipelines on one client (double retries).

## 9. Interview questions

1. **Which failures should be retried?** Transient ones: network errors, 5xx, 408, 429, timeouts. Not 400/401/404, which will fail the same way again.
2. **Is it safe to retry a POST?** Only if it's idempotent (or uses an idempotency key). Otherwise a retry can create a duplicate order. GET is safe; that's why retrying the Entra metadata download is fine.
3. **Why jitter?** To spread retries from many clients over time so they don't hit the recovering service together.
4. **Retry vs circuit breaker?** Retry handles short blips; the circuit breaker handles longer outages by stopping calls, protecting both the caller (fail fast) and the service (no extra load).
5. **Why respect `Retry-After` on 429?** The server says exactly when to come back. Microsoft's `HttpRetryStrategyOptions` uses it by default (`ShouldRetryAfterHeader`).
6. **Total vs attempt timeout?** Total caps what the user waits; attempt cuts off one hanging try so a retry can still succeed within the total.
7. **Why IHttpClientFactory instead of `new HttpClient()`?** Pooled handlers (no socket exhaustion), DNS refresh via handler rotation, and a place to attach handlers like the resilience pipeline.
8. **Retries in several layers?** Dangerous: 3 retries in each of 3 layers = up to 64 calls to the bottom service. Retry in one layer only.
9. **Polly v7 vs v8?** v8 uses `ResiliencePipeline` and strategy options instead of `Policy.Handle<>().WaitAndRetryAsync()` and `PolicyWrap`. `Microsoft.Extensions.Http.Resilience` is the .NET-recommended way, built on v8, with telemetry built in.

## 10. Gotchas

- Strategy order: first added = outermost.
- `MinimumThroughput` default (100) can stop a circuit from ever opening.
- `HttpClient.Timeout` (100 s) still applies unless set to infinite.
- `AttemptNumber` in `OnRetry` is 0-based; I log `+ 1`.
- A `BrokenCircuitException` isn't retried by the default rule; it fails fast, as it should.
- Don't call `AddResilienceHandler` twice on the same client.
