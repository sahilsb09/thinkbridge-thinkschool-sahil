# Day 4 Task 5: Serilog and OpenTelemetry share one trace ID

One request, `POST /api/auth/login`, sent on 2026-12-12 at 09:53:06 (local run: SQL Server and
the Aspire dashboard in Docker, API from `day-4/piece5`).

**Trace ID: `fa225ef22d5c1ab0a81548d5731fb734`**

## 1. The trace in Aspire

![Aspire trace](aspire-trace.png)

- Address bar: `localhost:18888/traces/detail/fa225ef22d5c1ab0a81548d5731fb734`
- `verify-password` span details: `TraceId fa225ef22d5c1ab0a81548d5731fb734`
- Span tree, all children of the request span:

```text
POST /api/auth/login                   ~2.16 s
├── DATA mssql QuotesDb (SELECT Users)  0.13 s    EF Core instrumentation
├── verify-password                     0.94 s    custom span (user.id = 1, auth.password_valid = true)
└── DATA mssql QuotesDb (INSERT RefreshTokens)  30.74 ms
```

## 2. The Serilog events from the same request

Full log: [`serilog-console.log`](serilog-console.log). Screenshot: [`serilog-match.png`](serilog-match.png).
Serilog's console template is `[{Timestamp} {Level}] {TraceId} {SourceContext}: {Message}`,
so the third field of each line is the trace ID:

```text
[09:53:07 INF] fa225ef22d5c1ab0a81548d5731fb734 Microsoft.EntityFrameworkCore.Database.Command: Executed DbCommand (93ms) ... SELECT TOP(2) [u].[Id], [u].[Email], [u].[PasswordHash] FROM [Users] ...
[09:53:08 INF] fa225ef22d5c1ab0a81548d5731fb734 Microsoft.EntityFrameworkCore.Database.Command: Executed DbCommand (27ms) ... INSERT INTO [RefreshTokens] ...
[09:53:09 INF] fa225ef22d5c1ab0a81548d5731fb734 QuotesApi.Endpoints.Auth: User 1 logged in; token family e982823f-0d1c-40e4-b36c-b29ed117eb7d
[09:53:09 INF] fa225ef22d5c1ab0a81548d5731fb734 Serilog.AspNetCore.RequestLoggingMiddleware: HTTP POST /api/auth/login responded 200 in 2060.3381 ms
```

All 16 Serilog lines of this request carry the same ID. Lines written at startup (migrations,
`Now listening on`) have no trace ID, because no request was running.

## 3. Why they match

```csharp
// Program.cs
var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
using (LogContext.PushProperty("TraceId", traceId)) { await next(context); }
```

ASP.NET Core starts an `Activity` for each request. OpenTelemetry exports that Activity as the
request span, and Serilog's `{TraceId}` is taken from the same `Activity.Current.TraceId`
(the W3C trace ID). With `context.TraceIdentifier` (`0HN...:00000001`) the two would not match.
The integration test `Login_LogsAndTraceShareTheSameTraceId` checks this on every build.

## Observations

- **The timings agree.** Serilog reports 2060 ms, and the Aspire request span is about 2.16 s. The span ends slightly later,
  after the response is sent.
- **`verify-password` (BCrypt) is 0.94 s of the request**, the largest part. This is the first
  login after startup, so the first SQL query (0.13 s) also includes connection setup.
- **Each event appears twice in the console.** The `dbug:`/`info:` lines without a trace ID are
  .NET's default console logger. It receives the same events because `AddSerilog(..., writeToProviders: true)`
  forwards them to the other logging providers, which is needed so that Azure Monitor gets logs. The
  `[HH:mm:ss LVL] <trace id>` lines are Serilog's. Removing the default console provider would
  remove the duplicates.
