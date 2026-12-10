# Day 4 -- Task 4: Serilog -- Structured, Correlated Logging

## 1. What was the goal?

Replace .NET's default logger with **Serilog** and follow two rules:

1.  **Structured:** values are separate fields, not baked into text.
2.  **Correlated:** every log line in one request shares the same **TraceId**.

Plus: set **log levels per category** in `appsettings.json`.

| Category | Level | Why |
|---|---|---|
| `Microsoft.AspNetCore` | Warning | Its Information logs are very chatty |
| My code (`QuotesApi`) | Information | I want my own events |
| EF Core SQL | Debug, **development only** | Handy locally; noise and a data risk in production |

Deliverable: the Serilog setup + 5 log lines from one request showing the
shared correlation ID.

Code lives in `day-4/piece3` (copy of `piece2`). CI now points there.

## 2. Result

-   155 tests pass (5 new logging tests). Coverage 96.6%.
-   A real login request produced **16 log lines, all with the same TraceId**,
    and the same ID came back to the caller in the `X-Trace-Id` header.
-   The tests caught **two real bugs** along the way (section 6).

## 3. The key terms, simply

| Term | Meaning |
|---|---|
| **Serilog** | A logging library. It replaces the engine under `ILogger<T>`; my code keeps calling `logger.LogInformation(...)` as before |
| **Sink** | Where logs go: console, file, Application Insights, ... |
| **Enricher** | Adds extra properties to every log line (e.g. TraceId) |
| **LogContext** | A "sticky note" for the current request: a property pushed onto it appears on every line logged until it's removed |
| **Category (SourceContext)** | Who wrote the line, usually the class name, e.g. `QuotesApi.Endpoints.Auth` |
| **Minimum level** | The filter: Warning means only Warning, Error and Critical get through |
| **Bootstrap logger** | A simple logger that exists before the app is built, so startup crashes still get logged |
| **Request logging** | One summary line per request: `HTTP POST /api/auth/login responded 200 in 12 ms` |
| **TraceId** | One ID per request; the glue between all its log lines (and traces later) |

## 4. Rule 1: Structured logging

```csharp
logger.LogInformation("Created quote {QuoteId} for user {UserId}", quote.Id, userId);  // ✅
logger.LogInformation($"Created quote {quote.Id} for user {userId}");                 // ❌
```

**What Serilog stores for the ✅ version:**

```
MessageTemplate: "Created quote {QuoteId} for user {UserId}"
Properties:      QuoteId = 17, UserId = "7"
```

-   I can query `QuoteId == 17`, or count events by template.
-   With `$"..."` the template is already `"Created quote 17 for user 7"`.
    No properties, and every log line is a "different" message.

My code was **already structured**. A test now guards it: it checks that
`QuoteId` and `UserId` arrive as separate properties.

## 5. Rule 2: Correlated logging

```csharp
app.Use(async (context, next) =>
{
    var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;

    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Trace-Id"] = traceId;
        return Task.CompletedTask;
    });

    using (LogContext.PushProperty("TraceId", traceId))
    {
        await next(context);
    }
});
```

How it works:

1.  **`LogContext.PushProperty`** puts `TraceId` on the sticky note.
2.  **`await next(context)`** runs the rest of the request. Every log line
    written in there, by any class, gets the `TraceId`.
3.  **`using`** removes it when the request finishes.
4.  **`Enrich.FromLogContext()`** in the Serilog setup is what makes Serilog
    read the sticky note. Without it, the pushed property is ignored.
5.  **`X-Trace-Id` response header** gives the ID to the caller, so a
    customer can say "my request `aa08…` was slow". That's the Task 3
    "slow at 11:42" scenario, made easy.

**Order matters:** this middleware is registered **first**, so the request
summary line and the error middleware's lines are inside the scope too.

## 6. The two real bugs the tests caught

### Bug 1: the TraceId header vanished on errors

-   **First version:** set `Response.Headers["X-Trace-Id"]` at the start.
-   **Problem:** on a 500, `ExceptionHandlingMiddleware` calls
    `Response.Clear()`, which **wipes all headers**. The customer got no ID
    exactly when they needed it most.
-   **Fix:** set it in `Response.OnStarting(...)`, which runs just before the
    response is sent, after any `Clear()`.
-   **Caught by:** `UnhandledException_ErrorLogCarriesTheRequestTraceId`.

### Bug 2: header and console showed two different IDs

-   **Task snippet:** push `ctx.TraceIdentifier` (looks like
    `0HNQMHM3T4EN9:00000001`).
-   **Problem:** since Serilog 3.1, `{TraceId}` in an output template is a
    **built-in** that prints the W3C trace ID of the current `Activity`
    (looks like `81a4bec0d1dbc8019c3b6b109b9a0ca7`). It ignores my pushed
    property with the same name. Header: one ID. Console: another.
-   **Why tests first missed it:** they read the pushed property, not the
    built-in one the console prints. I found it by running the real app.
-   **Fix:** use `Activity.Current?.TraceId` for both, with
    `ctx.TraceIdentifier` only as a fallback. Added a test assertion on the
    built-in `LogEvent.TraceId`.
-   **Bonus:** the W3C trace ID is what OpenTelemetry and App Insights use,
    so logs and traces will line up later.
-   **Lesson:** run the real app and look at the output; tests only check
    what you thought to check.

## 7. Serilog setup, piece by piece

```csharp
// Stage 1: bootstrap logger, so a crash during startup is still logged.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    // Stage 2: the real logger.
    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)   // levels from appsettings
        .ReadFrom.Services(services)                     // sinks from DI (tests)
        .Enrich.FromLogContext()                         // reads pushed TraceId
        .WriteTo.Console(outputTemplate: LogTemplates.Console));
    ...
    app.UseSerilogRequestLogging();   // one summary line per request
    ...
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    Log.Fatal(exception, "QuotesApi terminated unexpectedly during startup");
    throw;
}
finally
{
    Log.CloseAndFlush();   // don't lose buffered log lines on exit
}
```

-   **`HostAbortedException`** is how `WebApplicationFactory` stops
    `Program` in tests. It's not a crash, so it's excluded.
-   **`ReadFrom.Services`** let my tests plug in a `CapturingLogSink` that
    keeps log events in memory, without changing `Program.cs` for tests.

**Output template:**

```
[{Timestamp:HH:mm:ss} {Level:u3}] {TraceId} {SourceContext}: {Message:lj}{NewLine}{Exception}
```

`{Message:lj}` prints strings without quotes and objects as JSON.

## 8. Log levels per category

`appsettings.json`:

```json
"Serilog": {
  "MinimumLevel": {
    "Default": "Information",
    "Override": {
      "QuotesApi": "Information",
      "Microsoft.AspNetCore": "Warning",
      "Microsoft.EntityFrameworkCore": "Warning",
      "Microsoft.EntityFrameworkCore.Database.Command": "Warning",
      "System.Net.Http.HttpClient": "Warning"
    }
  }
}
```

`appsettings.Development.json` only overrides one line:

```json
"Microsoft.EntityFrameworkCore.Database.Command": "Debug"
```

-   **Overrides match by prefix:** `Microsoft.AspNetCore` covers
    `Microsoft.AspNetCore.Routing`, `Microsoft.AspNetCore.Hosting`, ...
-   **The most specific rule wins:** `...Database.Command` beats
    `Microsoft.EntityFrameworkCore`.
-   **The old `"Logging"` section is gone.** Serilog ignores it; leaving it
    would mislead whoever reads the file.

### The hidden category problem I fixed

The quote endpoints logged with **`ILogger<Program>`**, so their category
was **`Program`**, not `QuotesApi...`. A `"QuotesApi"` level rule
**never applied** to them.

Fix: named categories, created once per endpoint group:

```csharp
var logger = app.ServiceProvider
    .GetRequiredService<ILoggerFactory>()
    .CreateLogger(LogCategories.QuoteEndpoints);   // "QuotesApi.Endpoints.Quotes"
```

## 9. What I chose to log (and not)

| Event | Log line | Level |
|---|---|---|
| Login OK | `User {UserId} logged in; token family {FamilyId}` | Information |
| Login failed | `Login failed: {Reason}` / `Login failed for user {UserId}: {Reason}` | Warning |
| Refresh OK / rejected | `Refresh token rotated for user {UserId}` / `Refresh token rejected` | Info / Warning |
| Logout | `Logout completed` | Information |
| Quote created | `Created quote {QuoteId} for user {UserId}` | Information |
| Delete forbidden | `User {UserId} is not allowed to delete quote {QuoteId} owned by {OwnerId}` | Warning |

**Never logged:** email, password, tokens. The email is personal data, and a
mistyped password is often the user's real one. A test checks that a failed
login's logs contain neither.

EF Core also logs SQL parameters as `'?'` by default
(`EnableSensitiveDataLogging` is off), so values don't leak through SQL logs.

## 10. The deliverable output

One `POST /api/auth/login`, response header
`X-Trace-Id: aa08338e57f7673aff338b0ac65dfa1b`:

```
[12:49:50 DBG] aa08338e57f7673aff338b0ac65dfa1b Microsoft.EntityFrameworkCore.Database.Command: Executing DbCommand [Parameters=[@ToLower='?' (Size = 4000)], ...]
[12:49:50 INF] aa08338e57f7673aff338b0ac65dfa1b Microsoft.EntityFrameworkCore.Database.Command: Executed DbCommand (40ms) ... SELECT TOP(2) [u].[Id], [u].[Email], [u].[PasswordHash] FROM [Users] AS [u] WHERE LOWER([u].[Email]) = @ToLower
[12:49:51 INF] aa08338e57f7673aff338b0ac65dfa1b Microsoft.EntityFrameworkCore.Database.Command: Executed DbCommand (29ms) ... INSERT INTO [RefreshTokens] ...
[12:49:52 INF] aa08338e57f7673aff338b0ac65dfa1b QuotesApi.Endpoints.Auth: User 1 logged in; token family 1c715b56-39cd-406b-baa9-2c03aaeb0eec
[12:49:52 INF] aa08338e57f7673aff338b0ac65dfa1b Serilog.AspNetCore.RequestLoggingMiddleware: HTTP POST /api/auth/login responded 200 in 1673.1094 ms
```

-   All 16 lines of the request share `aa08338e…`, the same ID as the header.
-   SQL lines appear only because it ran in Development.
-   1.6 s is a cold start (first request + BCrypt), not normal speed.

## 11. Other practical points

1.  **A new package can bring a vulnerability.** `Serilog.Settings.Configuration`
    pulled in `System.Text.Json 11.0.0` (high severity). Fixed by pinning
    `11.0.1`. Use `dotnet nuget why <project> <package>` to see who pulled it in.
2.  **Check if a warning is new or old** before fixing it.
    `Microsoft.Bcl.Cryptography` was already flagged in `piece2` (from the
    JWT package), so it's a separate fix.
3.  **Async middleware:** `await next(context)` inside the `using` keeps the
    property for the whole request. Easier to reason about than the
    `return next()` form.
4.  **Running the API locally** without touching user secrets: pass
    throwaway values as environment variables (`Jwt__Key`,
    `SeedUser__Password`). `__` means `:` in config keys.

## 12. What would break this?

| If someone... | What happens | What catches it |
|---|---|---|
| Uses `$"..."` in a log call | No searchable properties | `CreateQuote_LogsValuesAsSeparateProperties` (for that line); code review for others |
| Removes `Enrich.FromLogContext()` | Pushed TraceId never appears on lines | `CreateQuote_AllLogLinesOfTheRequestShareTheTraceId...` |
| Moves the TraceId middleware after `ExceptionHandlingMiddleware` | Error logs lose the TraceId | `UnhandledException_ErrorLogCarriesTheRequestTraceId` |
| Sets the header directly instead of `OnStarting` | Header disappears on 500s | Same test |
| Goes back to `ctx.TraceIdentifier` | Header and console show different IDs | Built-in `LogEvent.TraceId` assertion |
| Logs `request.Email` or the password | Personal data / secrets in logs | `FailedLogin_DoesNotLogEmailOrPassword` |
| Uses `ILogger<Program>` again | `QuotesApi` level rules don't apply | SourceContext assertion in the properties test |
| Sets `Microsoft.AspNetCore` to Information | Many noisy lines per request | Nobody (watch the console) |
| Sets EF SQL to Debug in `appsettings.json` | SQL logged in production | Nobody: keep it in the Development file only |
| Turns on `EnableSensitiveDataLogging` | SQL parameter values (emails, hashes) in logs | Nobody: never enable outside local debugging |
| Removes `Log.CloseAndFlush()` | Last log lines lost on shutdown/crash | Nobody |

## 13. Quick questions to test myself

-   **Why Serilog if `ILogger` already works?** Serilog is the engine
    underneath; it adds structured sinks, enrichers and config-driven levels.
    My code still uses `ILogger<T>`.
-   **What does `Enrich.FromLogContext()` do?** Makes Serilog read properties
    pushed with `LogContext.PushProperty`.
-   **Why is the correlation middleware first?** So every later middleware's
    log lines (request summary, errors) are inside the TraceId scope.
-   **Why the W3C trace ID instead of `ctx.TraceIdentifier`?** Serilog's
    `{TraceId}` prints the Activity's ID; using the same one everywhere keeps
    header, logs and (later) traces in agreement.
-   **Why a bootstrap logger?** To log crashes that happen before the real
    logger is built.
-   **Where do log levels live and how are they matched?** `Serilog:MinimumLevel`
    in appsettings; overrides match category prefixes, most specific wins.

## 14. Producing the exercise output myself (step by step)

### 1. Start the local SQL Server

```powershell
cd c:\Thinkschool\day-4\piece3
docker compose up -d
```

### 2. Start the API in Development (terminal 1)

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_URLS = "http://localhost:5199"
$env:Jwt__Key = [Convert]::ToBase64String((1..32 | ForEach-Object { Get-Random -Maximum 256 }))
$env:SeedUser__Password = "Local-Demo-Pa55word"
dotnet run --project QuotesApi --no-launch-profile
```

-   **Development** turns on the SQL logs (EF at Debug) and runs the seeder,
    which creates `test@example.com`.
-   **Environment variables** override config for this run only, so user
    secrets stay untouched. `__` (double underscore) means `:`, so
    `Jwt__Key` sets `Jwt:Key`.
-   **The random key** is 32 bytes, Base64-encoded: exactly what
    `AuthOptionsValidator` requires (Task 2).
-   Wait for `Now listening on: http://localhost:5199`. Keep this terminal open.

### 3. Send one request (terminal 2)

```powershell
$r = Invoke-WebRequest -UseBasicParsing -Uri http://localhost:5199/api/auth/login -Method Post `
     -ContentType "application/json" `
     -Body '{"email":"test@example.com","password":"Local-Demo-Pa55word"}'
"Status: $($r.StatusCode)"
"X-Trace-Id: $($r.Headers['X-Trace-Id'])"
```

### 4. Match the ID

In terminal 1, every line of that request starts with the same ID as
`X-Trace-Id`. Pick 5: SQL executing, SQL SELECT executed, SQL INSERT
executed, `User 1 logged in`, `HTTP POST ... responded 200`.

### 5. Clean up

-   Terminal 1: **Ctrl+C**
-   Then: `docker compose stop` (keeps the data) or `docker compose down -v`
    (deletes the database too).

## 15. Gotchas from running it

### `Invoke-WebRequest` security prompt

Windows PowerShell 5.1 asked:

```
Security Warning: Script Execution Risk ... Use the -UseBasicParsing switch
```

-   **Why:** without `-UseBasicParsing`, PowerShell 5.1 parses responses with
    the old Internet Explorer engine, which can run scripts inside a page.
-   **Answering N was right.** Never say Yes to running scripts from a
    response you didn't need parsed.
-   **Fix:** add `-UseBasicParsing`. It reads the response as plain text,
    which is all an API call needs. (PowerShell 7 always behaves this way.)
-   **"Cannot index into a null array"** afterwards was only a knock-on
    error: the request was cancelled, so `$r` was empty.

### Other things that can go wrong

| What you see | Cause | Fix |
|---|---|---|
| `Unable to connect to the remote server` | API not running | Check terminal 1 for `Now listening on` |
| `(401) Unauthorized` | The seed user exists with an older password | `docker compose down -v`, `docker compose up -d`, start the API again |
| Status 200 but empty `X-Trace-Id` | Running an older piece without the TraceId code | Run from `day-4\piece3` |
| No SQL lines in the log | Not running in Development | Set `ASPNETCORE_ENVIRONMENT=Development` |
| API exits with `Jwt:Key ...` error | Key missing or too short | Set `Jwt__Key` as in step 2 |
| `port is already allocated` from Docker | Another SQL Server uses 1433 | Stop the other container, or change the port mapping |

### Lessons

1.  **Run the real app, not just the tests.** The header-vs-console TraceId
    mismatch (section 6, bug 2) only showed up when I looked at real output.
2.  **First requests are slow.** 1.6 s on the first login is a cold start
    (JIT, connection pool, BCrypt). Don't judge speed by the first call.
3.  **Security prompts are worth reading.** The safe answer and the right
    flag (`-UseBasicParsing`) are usually in the message itself.
