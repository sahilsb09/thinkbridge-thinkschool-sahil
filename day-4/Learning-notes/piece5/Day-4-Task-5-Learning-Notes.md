# Day 4 -- Task 5: OpenTelemetry Tracing

## 1. What was the goal?

Make the API **produce real traces** and view them in a dashboard.

-   Packages: `OpenTelemetry.Extensions.Hosting`,
    `OpenTelemetry.Instrumentation.AspNetCore`,
    `OpenTelemetry.Instrumentation.EntityFrameworkCore`,
    `OpenTelemetry.Instrumentation.Http`.
-   Every request becomes a trace, with **nested spans** for each EF query
    and each outbound HTTP call.
-   Send traces with **OTLP** to a local **Jaeger** or **Aspire dashboard**.
-   The OTel TraceId must be **the same one Serilog logs** (Task 4).
-   Add a **custom span** for non-trivial work that automatic
    instrumentation can't see.

Deliverable: the OTel setup + a screenshot of a trace with nested spans.

Code lives in `day-4/piece4` (copy of `piece3`). CI now points there.

## 2. Result

A real login request, seen in the Aspire dashboard:

```
POST /api/auth/login              499 ms
├── QuotesDb (SELECT Users)         6 ms    ← automatic (EF Core)
├── verify-password               439 ms    ← my custom span
└── QuotesDb (INSERT RefreshTokens) 18 ms   ← automatic (EF Core)
```

![Login trace in the Aspire dashboard](../../piece4/docs/screenshots/Aspire-Trace-login.png)

-   **88% of login time is password checking.** The trace answered "why is
    this request slow?" in one look.
-   The `X-Trace-Id` header, all 16 log lines and the trace share one ID:
    `b22ba50597d83385c11de012c7db4d9d`.
-   159 tests pass (4 new). Line coverage 96.6%.

## 3. The key terms, simply

| Term | Meaning |
|---|---|
| **OpenTelemetry (OTel)** | The free, standard library for traces, metrics and logs |
| **Trace** | One request's whole journey; a tree of spans |
| **Span** | One unit of work with a start and end time (a box in the tree) |
| **Activity** | .NET's name for a span. `Activity.Current` = the span running now |
| **ActivitySource** | The factory for my own spans: `source.StartActivity("name")` |
| **Tag (attribute)** | A key-value on a span, like `user.id = 1` |
| **Event** | A named moment inside a span, like a log line attached to it |
| **Instrumentation** | A package that creates spans automatically for a library |
| **Exporter** | Sends finished spans somewhere (OTLP, console, in-memory for tests) |
| **OTLP** | OpenTelemetry Protocol: the standard format every viewer accepts. Port 4317 (gRPC) |
| **Resource / service name** | Who produced the spans (`QuotesApi`); what the viewer groups by |
| **Aspire dashboard / Jaeger** | Local web UIs that receive OTLP and show traces |

## 4. How a trace gets built (no magic)

1.  A request arrives. **ASP.NET Core instrumentation** starts a **server
    span** `POST /api/auth/login`. It becomes `Activity.Current`.
2.  EF Core runs a query. **EF instrumentation** starts a **client span**.
    Its parent is whatever `Activity.Current` is: the request span. That's
    the nesting.
3.  My code calls `StartActivity("verify-password")`. It also becomes a
    child of the current span.
4.  Each span **ends** (`using` disposes it) and goes to the **exporter**.
5.  The exporter sends it over **OTLP** to the dashboard, which rebuilds the
    tree from `TraceId` + `ParentSpanId`.

**Nesting comes for free** from `Activity.Current`. I never pass span
objects around.

## 5. The setup

```csharp
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("QuotesApi"))
    .WithTracing(tracing =>
    {
        tracing
            .AddSource("QuotesApi")                    // my custom spans
            .AddAspNetCoreInstrumentation()            // span per request
            .AddEntityFrameworkCoreInstrumentation()   // span per SQL command
            .AddHttpClientInstrumentation();           // span per outgoing call

        if (!string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            tracing.AddOtlpExporter();
    });
```

Lives in `Extensions/TelemetryExtensions.cs`; `Program.cs` calls
`builder.Services.AddQuotesTelemetry(builder.Configuration)`.

## 6. Custom spans

```csharp
public static readonly ActivitySource Source = new("QuotesApi");

using var activity = QuotesTelemetry.Source.StartActivity("verify-password");
activity?.SetTag("user.id", user.Id);

var valid = BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);

activity?.SetTag("auth.password_valid", valid);
```

### Which work deserves a custom span?

Ask: **"Would this show up as an unexplained gap in the trace?"**

| My span | Why |
|---|---|
| `verify-password` | BCrypt is deliberately slow **CPU** work. No library span covers it. In Task 4 the login took 1.6 s but the SQL only ~70 ms; this span explains the rest |
| `rotate-refresh-token` | The SQL spans show *what queries ran*; this span shows *the decision* (Active / Reused / Expired), plus a `refresh-token-reuse-detected` **event** |

**Don't** wrap things that already have spans (SQL, HTTP), or trivial work
(mapping a DTO). Too many spans make traces noisy and expensive.

### Naming rules I followed

-   **Span names:** short, stable, verb-object: `verify-password`. Never put
    IDs in the name (`verify-password-user-42`), or every span becomes a
    "different" operation in dashboards.
-   **Tag names:** dotted OTel style: `user.id`, `auth.password_valid`.
-   **Names in one place:** `QuotesTelemetry.Spans` / `.Tags` constants.

## 7. Gotchas I hit or avoided

### 1. Missing package in the task's list

`AddOtlpExporter()` lives in **`OpenTelemetry.Exporter.OpenTelemetryProtocol`**.
The task didn't list it; without it the code doesn't compile.

### 2. `AddSource` is required for custom spans

-   The task's snippet has no `.AddSource(...)`.
-   Without it, **nobody listens** to my `ActivitySource`, so
    `StartActivity` returns **`null`** and my span silently never exists.
-   That's also why the code uses `activity?.SetTag(...)`: with no listener,
    `activity` is null and the `?` skips the call safely.

### 3. Exporter only when a viewer exists

Tests and CI have no dashboard. An always-on exporter would keep retrying
`localhost:4317`. So `AddOtlpExporter()` runs only when
`OTEL_EXPORTER_OTLP_ENDPOINT` is set.

### 4. EF Core instrumentation is still beta

`OpenTelemetry.Instrumentation.EntityFrameworkCore` only exists as
`1.21.0-beta.2`. Installed with `--prerelease`. Works fine; worth knowing
it may change.

### 5. Logs and traces correlate only because of Task 4

-   Task 4 switched the log TraceId from `ctx.TraceIdentifier` to
    `Activity.Current.TraceId` (the W3C ID).
-   OTel uses the same W3C ID, so header, logs and trace all match.
-   With `ctx.TraceIdentifier` they would **not** have matched.

### 6. Cold start vs warm

| Request | Total | Not covered by any span |
|---|---|---|
| First login after startup | 2,866 ms | ~1.8 s (JIT, connection pool, startup work) |
| Second login | 499 ms | ~35 ms |

**Never judge speed from the first request.**

### 7. Port already in use

`docker compose up` failed: `Bind for 0.0.0.0:1433 failed: port is already
allocated`. The Task 4 SQL Server container was still running. The API only
needs *a* database on `localhost:1433`, so I reused it.
`docker ps` shows who holds a port.

### 8. Branch coverage dipped (91.4%)

Each `activity?.` adds a "no listener" branch tests never take. That's
expected, not missing tests.

## 8. Privacy in spans

Spans are **stored and shown like logs**, so the same rules apply:

-   ✅ `user.id`, `auth.password_valid`, token **family** ID
-   ❌ email, password, access/refresh tokens
-   EF's `db.statement` shows SQL with `?` placeholders
    (`SELECT TOP(?) ...`), not parameter values.
-   A test checks no span tag contains the email or the wrong password.

## 9. Tests I wrote (in-memory exporter)

`OpenTelemetry.Exporter.InMemory` collects spans in a `List<Activity>`,
plugged in via the test factory:

```csharp
services.ConfigureOpenTelemetryTracerProvider(tracing =>
    tracing.AddInMemoryExporter(spans));
```

| Test | Proves |
|---|---|
| `Login_ProducesOneTraceWithNestedSqlAndPasswordSpans` | Server span for `/api/auth/login`; ≥2 SQL spans and `verify-password` all have it as parent; `user.id` tag set |
| `Login_LogsAndTraceShareTheSameTraceId` | Header = log line TraceId = span TraceId |
| `Login_WithWrongPassword_...RecordsNoCredentials` | `auth.password_valid=false`; no email/password in any tag |
| `RefreshWithReusedToken_...` | `auth.refresh_token.status=Reused` + `refresh-token-reuse-detected` event |

**Timing detail:** the request span ends *after* the response is sent, so
tests wait briefly for it (`WaitForSpanAsync`).

## 10. Running it myself

```powershell
cd c:\Thinkschool\day-4\piece4
docker compose up -d     # SQL Server + Aspire dashboard

$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_URLS = "http://localhost:5299"
$env:OTEL_EXPORTER_OTLP_ENDPOINT = "http://localhost:4317"
$env:Jwt__Key = [Convert]::ToBase64String((1..32 | ForEach-Object { Get-Random -Maximum 256 }))
$env:SeedUser__Password = "Local-Demo-Pa55word"
dotnet run --project QuotesApi --no-launch-profile
```

Second terminal:

```powershell
Invoke-WebRequest -UseBasicParsing -Uri http://localhost:5299/api/auth/login -Method Post `
  -ContentType "application/json" `
  -Body '{"email":"test@example.com","password":"Local-Demo-Pa55word"}'
```

Then open **http://localhost:18888 → Traces → `POST /api/auth/login`**.

-   Dashboard UI: port **18888**. OTLP receiver: host port **4317** →
    container port 18889.
-   The dashboard keeps traces **in memory**: restart = traces gone.
-   `DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS=true` is for local use only.

## 11. What would break this?

| If someone... | What happens | What catches it |
|---|---|---|
| Removes `.AddSource("QuotesApi")` | Custom spans vanish (`StartActivity` returns null) | `Login_ProducesOneTrace...` |
| Renames the `ActivitySource` but not `AddSource` | Same: no listener for the new name | Same test |
| Removes `AddEntityFrameworkCoreInstrumentation()` | No SQL spans; trace shows a gap | Same test (≥2 SQL spans) |
| Reverts the log TraceId to `ctx.TraceIdentifier` | Logs and traces stop matching | `Login_LogsAndTraceShareTheSameTraceId` |
| Tags a span with the email or token | Personal data / secrets in the trace store | `..._RecordsNoCredentials` |
| Puts IDs in span names | Every span a "different" operation; dashboards useless | Code review |
| Forgets `using` on `StartActivity` | Span never ends; never exported | `Login_ProducesOneTrace...` |
| Makes the exporter always on | CI/tests retry `localhost:4317` forever in background | Nobody (keep the config check) |
| Sets `OTEL_EXPORTER_OTLP_ENDPOINT` to a wrong port | Traces silently go nowhere | Nobody: check the dashboard |
| Traces 100% of requests in a busy production system | High storage cost | Nobody: add sampling in production |
| Enables `EnableSensitiveDataLogging` / SQL parameter capture | Parameter values in spans | Nobody: never in production |

## 12. Logs vs traces in my app now

| Question | Tool |
|---|---|
| Why was request `b22ba505…` slow? | **Trace**: `verify-password` took 88% |
| What exactly happened in that request? | **Logs** filtered by `b22ba505…` (16 lines) |
| How many logins failed today? | **Metrics** (not built yet; a counter would answer it) |

## 13. Submitting the screenshot as a GitHub link

### Where it lives

```
day-4/piece4/docs/screenshots/Aspire-Trace-login.png
```

-   Next to the code it documents, in a `docs/screenshots` folder.
-   **No spaces** in the file name; spaces become `%20` in links.

### Steps

1.  Save the screenshot into that folder (Win + Shift + S → Paint →
    Ctrl + V → Save as PNG).
2.  **Look at it before committing.** The repo is public: no other tabs,
    emails, tokens or personal details in the picture.
3.  Commit and push only the image:
    ```powershell
    git add day-4/piece4/docs/screenshots/Aspire-Trace-login.png
    git status
    git commit -m "Day 4 Task 5: add Aspire dashboard trace screenshot"
    git push origin master
    ```
4.  Get it onto `main` with a PR (master → main, green check, merge).
5.  Submit the link to `main`:
    ```
    https://github.com/sahilsb09/thinkbridge-thinkschool-sahil/blob/main/day-4/piece4/docs/screenshots/Aspire-Trace-login.png
    ```
6.  Test it in a private/incognito window: if it opens without logging in,
    the reviewer can see it.

### Link types

| Link | Use |
|---|---|
| `.../blob/master/...` | Works right after the push |
| `.../blob/main/...` | Best for submission: the reviewed, protected branch |
| `...png?raw=true` | Shows the bare image; for places that embed images |
| `![text](docs/screenshots/Aspire-Trace-login.png)` | Shows the image inside a README or notes file in the repo |

### Gotchas

-   **GitHub paths are case-sensitive.** Windows treats `Aspire-Trace-login.png`
    and `aspire-trace-login.png` as the same file; GitHub doesn't. A link
    with the wrong case gives **404**. Copy the name exactly, or use
    lowercase names from the start.
-   **Relative links in Markdown** are relative to the file they're in.
    From these notes (`day-4/Learning-notes/piece5/`) the image is
    `../../piece4/docs/screenshots/Aspire-Trace-login.png`.
-   **A screenshot is evidence, not a source of truth.** The dashboard keeps
    traces in memory; once it restarts, the screenshot is the only record.

## 14. Quick questions to test myself

-   **What makes EF spans nest under the request span?** `Activity.Current`:
    a new span's parent is whatever span is current when it starts.
-   **Why `activity?.`?** With no listener, `StartActivity` returns null.
-   **Why add `AddSource`?** It's what makes OTel listen to my
    `ActivitySource`.
-   **What does OTLP do?** Carries spans to any viewer in a standard format.
-   **Why a custom span for BCrypt?** CPU work has no automatic span; without
    it, 440 ms of the request is an unexplained gap.
-   **Why are logs and traces linked?** Both use the W3C TraceId from
    `Activity.Current` (the Task 4 fix).
-   **What must never go in span tags?** Emails, passwords, tokens.
