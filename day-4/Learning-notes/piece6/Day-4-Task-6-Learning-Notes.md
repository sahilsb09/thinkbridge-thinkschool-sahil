# Day 4 -- Task 6: Connect to Azure Application Insights

## 1. What was the goal?

Local dashboards forget everything on restart. Production telemetry must be
**stored, searchable, and able to alert someone**. That's **Azure
Application Insights**.

Requirements from the task:

-   Create an **App Insights** resource in Azure.
-   Add the Azure Monitor OpenTelemetry package + one setup call.
-   **Connection string from Key Vault** (never hardcoded).
-   Logs + metrics + traces flow to App Insights; query them with **KQL**.
-   First **alert**: average response time of `POST /api/quotes` > 500 ms
    over 5 minutes → email.

Deliverable: App Insights connection setup + the KQL query for the
10 slowest requests in the last hour.

Code lives in `day-4/piece5` (copy of `piece4`). CI now points there.

## 2. Key terms, simply

| Term | Meaning |
|---|---|
| **Application Insights** | Azure's monitoring service: stores telemetry, runs queries, dashboards, alerts |
| **Log Analytics workspace** | The database underneath App Insights, where the data actually lives |
| **Connection string** | Tells the app where to send telemetry (`InstrumentationKey=...;IngestionEndpoint=...`) |
| **Azure Key Vault** | A safe for secrets; the app reads them at startup |
| **DefaultAzureCredential** | How the app proves who it is to Azure: `az login` locally, managed identity in Azure. No password in code |
| **RBAC role** | Permission given to a person or app, e.g. *Key Vault Secrets Officer* |
| **KQL** | Kusto Query Language: how you query App Insights |
| **Alert rule** | A condition checked on a schedule (avg duration > 500 ms over 5 min) |
| **Action group** | Who gets notified when an alert fires (my email) |
| **Security defaults / MFA** | Entra ID protection that requires multi-factor sign-in |

## 3. Where my telemetry lands in App Insights

| My telemetry | App Insights table | Example |
|---|---|---|
| Incoming request spans | `requests` | `POST /api/auth/login`, 606 ms, 200 |
| SQL spans | `dependencies` (type `SQL`) | `SQL: QuotesDb` |
| Custom spans | `dependencies` (type `InProc`) | `verify-password` |
| Serilog log lines | `traces` | *User 1 logged in* |
| Exceptions | `exceptions` | `InvalidOperationException` |
| W3C TraceId | `operation_Id` column | joins all of the above for one request |

**Naming trap:** the KQL `traces` table holds **log lines**, not OTel traces.
OTel traces become `requests` + `dependencies`.

## 4. The task text had two mistakes

| Task says | Reality |
|---|---|
| `Microsoft.Azure.Monitor.OpenTelemetry.AspNetCore` | Package is **`Azure.Monitor.OpenTelemetry.AspNetCore`** |
| `AddAzureMonitor()` | Method is **`AddOpenTelemetry().UseAzureMonitor()`** |

Lesson: check names against NuGet and the docs, not just the task text.

## 5. The code (Part A)

### Packages

-   `Azure.Monitor.OpenTelemetry.AspNetCore` 1.6.0
-   `Azure.Extensions.AspNetCore.Configuration.Secrets` 1.5.2 (Key Vault config)
-   `Azure.Identity` 1.21.0 (`DefaultAzureCredential`)

### Key Vault as a configuration source

```csharp
builder.Configuration.AddQuotesKeyVault();   // first, so everything after can read secrets

var vaultUri = configuration["KeyVault:Uri"];
if (!string.IsNullOrWhiteSpace(vaultUri))
    configuration.AddAzureKeyVault(new Uri(vaultUri), new DefaultAzureCredential());
```

-   Secret **`ApplicationInsights--ConnectionString`** becomes config key
    **`ApplicationInsights:ConnectionString`** (`--` means `:`, because `:`
    isn't allowed in secret names).
-   Skipped when `KeyVault:Uri` isn't set (tests, CI, offline work).

### Azure Monitor

```csharp
if (useAzureMonitor)
    openTelemetry.UseAzureMonitor(o => o.ConnectionString = connectionString);
```

-   Connection string: Key Vault first, then App Service's
    `APPLICATIONINSIGHTS_CONNECTION_STRING`, otherwise **off**.
-   Same pattern as Task 5's OTLP exporter: **only when configured**, so
    tests and CI never try to reach Azure.

## 6. Two real problems found (and proven with tests)

### Problem 1: Serilog would have hidden all logs from App Insights

-   Task 4: Serilog **replaced** .NET's logging providers.
-   Azure Monitor receives logs **through one of those providers**
    (OpenTelemetry's logger).
-   Result: requests and SQL would arrive, but the `traces` table would stay
    **empty**, and the task's own example query
    (`customDimensions.UserId == "abc"`) could never return anything.
-   **Fix:** `AddSerilog(..., writeToProviders: true)`: Serilog also passes
    every event on to the other providers.
-   **Proof:** a test captures OpenTelemetry log records. With
    `writeToProviders: false` it found **nothing**; with `true` it found the
    login line with `UserId` as an attribute and the request's TraceId.

### Problem 2: every SQL query recorded twice

What I saw in App Insights:

| Request | SQL calls | Should be |
|---|---|---|
| `POST /api/auth/login` | **4** | 2 (find user, insert refresh token) |
| `GET /api/quotes/` | **2** | 1 |

-   **Cause:** `UseAzureMonitor()` has **SQL Client instrumentation built
    in** (found its `AddSqlClientInstrumentation` inside the DLL). My EF Core
    instrumentation from Task 5 recorded the same queries again.
-   Azure Monitor has **no switch** to turn its SQL instrumentation off.
-   **Fix:** exactly one source of SQL spans:
    -   Azure Monitor on → its SQL Client spans; EF Core instrumentation skipped.
    -   Azure Monitor off (local dashboard, tests) → EF Core spans as before.
-   **Proof:** test `WithAzureMonitor_EachSqlQueryIsRecordedOnce` turns Azure
    Monitor on with a **fake connection string** (dead local port, offline
    storage and Live Metrics off, so nothing leaves the machine). Old code:
    **4 SQL spans**. Fixed code: **2**.

**Lesson:** a "distro" package turns on more than you see. Check the real
data (here: `dependencies` grouped by `operation_Id`) before trusting it.

## 7. Azure setup (Part B, done in the portal)

1.  **Resource group** `rg-quotes-dev` (Central India): one folder, one-click cleanup.
2.  **Application Insights** `appi-quotes-dev`, workspace-based (creates a
    Log Analytics workspace). **OTLP support: Off**: my app uses the Azure
    Monitor exporter with a connection string, not raw OTLP ingestion.
3.  **Key Vault**: unique name, Standard tier. **Permission model: Azure
    RBAC** (now the default; the old "Access configuration" tab is gone, so
    check *Settings → Access configuration* after creating).
4.  **Role for me:** *Key Vault Secrets Officer*. Even the subscription
    **Owner** can't add or read secrets without a Key Vault **data** role.
5.  **Secret** `ApplicationInsights--ConnectionString` = the connection
    string from App Insights' Overview page.
6.  Run the API locally with `KeyVault__Uri`, make requests, wait 2-5 minutes.

### Running it

```powershell
cd c:\Thinkschool\day-4\piece5
docker compose up -d sqlserver
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_URLS = "http://localhost:5399"
$env:KeyVault__Uri = "https://<vault-name>.vault.azure.net/"
$env:Jwt__Key = [Convert]::ToBase64String((1..32 | ForEach-Object { Get-Random -Maximum 256 }))
$env:SeedUser__Password = "Local-Demo-Pa55word"
dotnet run --project QuotesApi --no-launch-profile
```

## 8. Sign-in problems I hit (and what they meant)

| Message | Meaning | Fix |
|---|---|---|
| `az account show` → **N/A (tenant level account)** | CLI signed in, but no subscription visible | Fresh `az login` after the subscription exists |
| **"You've reached your limit with this sign-in method"** | Too many one-time codes requested | Use password/Authenticator; wait; don't keep requesting codes |
| **`AADSTS530035: Access has been blocked by security defaults`** | MFA not fully set up, so the CLI sign-in was blocked | Set up Microsoft Authenticator at `aka.ms/mfasetup`; `az login --tenant <id>` |
| Portal works but CLI doesn't | Browser session already passed checks; CLI is a **new** sign-in | Device-code login in the same browser |
| "Select a subscription and tenant" | CLI asks which subscription to use | Press Enter for the `*` default |

**Don't** turn off Security defaults to get around MFA: it protects the
subscription (and its bill).

## 9. KQL queries I used

**The exercise: 10 slowest requests in the last hour**

```kql
requests
| where timestamp > ago(1h)
| top 10 by duration desc
| project timestamp, name, resultCode, duration, operation_Id
```

**Request names and average duration** (found the trailing slash)

```kql
requests
| where timestamp > ago(1h)
| summarize count = count(), avgDuration = avg(duration) by name
| order by count desc
```

Result: `POST /api/auth/login` 6 × avg 606 ms; `GET /api/quotes/` 1 × 135 ms.

**SQL calls per request** (found the duplicates)

```kql
dependencies
| where timestamp > ago(1h) and type == "SQL"
| summarize sqlCalls = count() by operation_Id
| join kind=leftouter (requests | where timestamp > ago(1h) | project operation_Id, request = name) on operation_Id
| project request = coalesce(request, "(startup, no request)"), sqlCalls
```

**One request's whole story** (request + SQL + logs, joined by TraceId)

```kql
union requests, dependencies, traces
| where operation_Id == "<operation_Id>"
| project timestamp, itemType, name, message, duration
| order by timestamp asc
```

**Log lines for a user** (the task's example)

```kql
traces
| where timestamp > ago(1h)
| where tostring(customDimensions.UserId) == "1"
| project timestamp, message, operation_Id
```

### KQL basics

| Piece | Means |
|---|---|
| `\|` | pass the result to the next step (like a pipeline) |
| `where` | filter rows |
| `ago(1h)` | now minus one hour |
| `project` | choose columns |
| `top 10 by x desc` | sort by x, keep 10 |
| `summarize ... by` | group and aggregate (count, avg, percentile) |
| `join` / `union` | combine tables |
| `tostring(...)` | `customDimensions` values are dynamic; convert before comparing |

## 10. What I observed in the real data

-   **Request names end with `/`** for the route group: `GET /api/quotes/`.
    So `POST /api/quotes` appears as `POST /api/quotes/`. The alert uses
    `startswith "POST /api/quotes"` to match either.
-   **Custom span `verify-password`** arrives as a dependency of type
    **`InProc`** (in-process work), one per login.
-   **Login averages ~600 ms**, mostly password hashing (Task 5), plus one
    cold start. A login alert at 500 ms would fire; the quotes alert won't.
-   **Data takes 2-5 minutes** to appear. "No results" right after a request
    is normal.

### Open item: `customDimensions.UserId == "1"` returned no rows

The forwarding is proven by a test, but the portal query came back empty.
Diagnose in this order:

1.  `traces | where timestamp > ago(1h) | take 20` → do any log lines exist?
2.  If yes: expand `customDimensions` on a *User 1 logged in* row and check
    the exact key and value; use `tostring(customDimensions.UserId) == "1"`.
3.  If no log lines but `requests` exist: log export isn't reaching Azure;
    check startup output.
4.  If nothing at all: the API wasn't started with `KeyVault__Uri`, or the
    requests are older than the time range.

## 11. The alert

"Average response time of `POST /api/quotes` > 500 ms over 5 minutes → email"

1.  App Insights → **Alerts → + Create → Alert rule**.
2.  Condition: **Custom log search**:
    ```kql
    requests
    | where name startswith "POST /api/quotes"
    ```
    Measure `duration`, aggregation **Average**, granularity **5 minutes**,
    **Greater than 500**, evaluated every **5 minutes**.
3.  Actions: **action group** `ag-quotes-email` with an **Email** notification.
4.  Details: severity **2 - Warning**, name
    `Slow POST /api/quotes (avg > 500 ms, 5 min)`.

**Why only one alert?** "Alerts page only when they need to be acted on;
everything else is a dashboard." Too many alerts → people ignore them.

**Note:** `POST /api/quotes` needs a token with scope `quotes.write`;
`/api/auth/login` tokens don't have it (403). The rule exists, but my own
traffic can't trigger it yet.

## 12. Tests added

| Test | Proves |
|---|---|
| `LogEvents_ReachOpenTelemetryLogging_WithPropertiesAsAttributes` | Serilog forwards logs to OTel with `UserId` + TraceId (fails without `writeToProviders`) |
| `WithAzureMonitor_EachSqlQueryIsRecordedOnce` | 2 SQL spans per login with Azure Monitor on (old code: 4) |
| `WithoutConnectionString_NoAzureMonitorServicesAreRegistered` | Tests/CI never touch Azure |
| `AppInsightsConnectionStringTests` (4 unit tests) | Key Vault wins, App Service variable fallback, null when unset |

166 tests pass. Line coverage 96.4%. The Key Vault call itself needs real
Azure, so those lines are only verified by running against my vault.

**Gotcha:** while my API was running from `piece5`, `dotnet test` failed
with *"file is locked by QuotesApi"*. The running app locks `bin/Debug`.
`dotnet test -c Release` builds into a different folder.

## 13. Cost and cleanup

| Resource | Cost |
|---|---|
| App Insights / Log Analytics | First 5 GB/month free |
| Key Vault | ~$0.03 per 10,000 reads |
| Log search alert | ~$1.50/month |
| Email notifications | Free at small volume |

When done: **Resource groups → rg-quotes-dev → Delete resource group**
removes everything and stops all charges.

## 14. What would break this?

| If someone... | What happens | What catches it |
|---|---|---|
| Puts the connection string in appsettings.json | Secret in git history | Code review; the task rule |
| Sets `writeToProviders: false` | No log lines in App Insights | `LogEvents_ReachOpenTelemetryLogging...` |
| Adds EF Core instrumentation unconditionally | Every SQL query twice | `WithAzureMonitor_EachSqlQueryIsRecordedOnce` |
| Removes the "only when configured" check | Tests/CI try to reach Azure | `WithoutConnectionString_...` |
| Names the secret `ApplicationInsights-ConnectionString` (single dash) | App never finds it; Azure Monitor silently off | Nobody: check startup and the portal |
| Forgets the Key Vault **data** role | `Forbidden` at startup | Startup error |
| Uses the old Key Vault access-policy model | Role assignments ignored | Startup error |
| Alerts on `name == "POST /api/quotes"` | Never matches (`/` at the end) | Nobody: use `startswith` |
| Turns off Security defaults | Subscription open to password-only attacks | Nobody: don't |
| Leaves resources running | Ongoing charges | Delete the resource group |

## 15. Quick questions to test myself

-   **Where does the connection string live?** Key Vault secret
    `ApplicationInsights--ConnectionString`; read via `DefaultAzureCredential`.
-   **Why `--` in the secret name?** `:` isn't allowed; `--` maps to `:`.
-   **Why `writeToProviders: true`?** Serilog replaced the providers Azure
    Monitor uses for logs.
-   **Why were SQL queries doubled?** Azure Monitor's built-in SQL Client
    instrumentation + my EF Core instrumentation.
-   **Which table has log lines?** `traces`. Requests and SQL are in
    `requests` / `dependencies`.
-   **What joins logs to requests?** `operation_Id` = the W3C TraceId =
    `X-Trace-Id` header.
-   **Why does the subscription Owner need another role for Key Vault?**
    Owner manages the vault; reading secrets needs a **data** role.
-   **When should something be an alert vs a dashboard?** Alert only when a
    human must act now.
