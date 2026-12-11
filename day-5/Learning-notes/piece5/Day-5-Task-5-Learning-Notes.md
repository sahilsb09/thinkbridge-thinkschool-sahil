# Day 5 Task 5: Verify in App Insights with your first KQL

> Learning and interview-revision notes.
> Evidence: `day-5/piece5/evidence/kql.md`

---

## 1. Goal and result

**Goal:** prove that the OpenTelemetry data the app has produced since Day 4 really arrives in Azure, and read it with KQL.

**Result:**
- Generated 60 requests against the deployed Container App.
- `requests` in App Insights showed all 5 endpoints with real numbers.
- The query was saved as the function **`EndpointLatency`**.
- Main observation: **a 54.9 s cold start (measured by curl) showed up as only ~217 ms in App Insights.**

No code changed. Everything needed was already in place from Day 4 (telemetry code) and Task 4 (azd's Bicep).

## 2. Key terms

| Term | Meaning |
|---|---|
| **Application Insights** | Azure's APM (application performance monitoring) service. Stores requests, dependencies, logs, exceptions and metrics |
| **Log Analytics workspace** | The database behind a modern ("workspace-based") App Insights resource. The same data appears under different table names |
| **KQL** | Kusto Query Language. Read-only; a table, then a pipeline of operators joined with `\|` |
| **`requests` table** | One row per incoming HTTP request (an OpenTelemetry *server span*) |
| **`dependencies` table** | One row per outgoing call: SQL, HTTP (*client spans*) |
| **`duration`** | Server-side time in **milliseconds**, from when the app receives the request until it responds |
| **p50 / p99** | Percentiles. p50 = median (what most users feel); p99 = the slowest 1% (the "tail") |
| **Function** | A saved query with a name; call it like a table: `EndpointLatency` |
| **`itemCount`** | How many real requests a row represents. Above 1 when sampling dropped similar rows |

## 3. How the data gets there

```
QuotesApi (Container App)
  └── OpenTelemetry (AddAspNetCoreInstrumentation, SQL Client)
        └── UseAzureMonitor()   ← turned on only if APPLICATIONINSIGHTS_CONNECTION_STRING is set
              └── HTTPS → App Insights ingestion → Log Analytics workspace (2–5 min delay)
```

| Piece | Where it comes from |
|---|---|
| `appi-...` resource | azd's generated Bicep (monitoring module) |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | azd's Bicep sets it on the Container App |
| `UseAzureMonitor()` | `TelemetryExtensions.cs` (Day 4) |

The connection string only allows **sending** telemetry, not reading it. That's why azd stores it as a plain value and not as a secret. It still doesn't belong in source code.

## 4. The query, line by line

```kusto
requests                                   // table: one row per HTTP request
| where timestamp > ago(30m)               // filter: last 30 minutes (filter early = faster)
| summarize count(),                       // aggregate per group:
            p50=percentile(duration, 50),  //   median duration
            p99=percentile(duration, 99)   //   99th-percentile duration
            by name                        // group by route template, e.g. "GET /api/quotes/{id:int}"
| order by p99 desc                        // slowest tail first
```

- `name` is the **route template**, not the actual URL, so `/api/quotes/1` and `/api/quotes/999` land in the same group. That's what makes grouping useful.
- `/api/quotes?page=1` and `?page=0` are both `GET /api/quotes/`. The query string isn't part of `name`.
- `count()` produces a column called `count_`, because KQL adds `_` to auto-generated names.

## 5. The result and what it means

| name | count | p50 | p99 | Why |
|---|---|---|---|---|
| GET /api/quotes/ | 15 | 5.3 ms | 515 ms | First SQL query after startup: connection open + EF Core query compile |
| GET /health | 24 | 4.1 ms | 217 ms | DB health check; first call during warm-up |
| GET /api/collections/{id}/quotes | 10 | 5.2 ms | 149 ms | Task 1 endpoint; first call warms its query |
| GET /health/live | 21 | 0.54 ms | 88 ms | No checks, no DB, so the fastest p50 |
| GET /api/quotes/{id:int} | 11 | 5.0 ms | 38 ms | Simple lookup by primary key |

### Observation 1: cold starts are invisible in `requests.duration`
- curl: first `/health` = **54.86 s**. App Insights: p99 of `/health` = **217 ms**.
- Why: with min replicas = 0, the request waits at Azure's ingress while a replica starts, the serverless database resumes and migrations run. The app's clock (and so `duration`) only starts when Kestrel receives the request.
- Consequence: **a dashboard built only on `requests.duration` can look healthy while real users wait a minute.** To see cold starts, look at the client side (browser telemetry, availability tests), or at the Container Apps system logs (replica start events).

### Observation 2: probes inflate `/health` counts
- We sent 10 of each; App Insights showed 24 and 21, rising to 31 and 28 a few minutes later.
- Container Apps calls the readiness probe (`/health`) and the liveness/startup probes (`/health/live`) every few seconds **while a replica runs**.
- In real dashboards, filter them out: `| where name !startswith "GET /health"`.

### Observation 3: `count()` may undercount bursts (not fully confirmed)
- `GET /api/quotes/` showed 15 rows, but 20 were sent; every row had `itemCount = 1`.
- After the cold start, 59 requests arrived within a few seconds. The likely cause is the Azure Monitor exporter limiting traces per second. With **fixed-rate sampling**, `sum(itemCount)` would correct the count; here it didn't.
- Lesson: check sampling settings before treating `count()` as an exact total.

## 6. Saving a query as a function

- Logs → **Save → Save as function** → name `EndpointLatency`.
- Then `EndpointLatency` works like a table: `EndpointLatency | where p99 > 100`.
- Functions are stored in the workspace, so every query against it can use them.
- The same query is in the repo (`infra/kql/endpoint-latency.kql`), so it's version-controlled and reviewable.
- Functions can take parameters, e.g. `(window:timespan)` → `EndpointLatency(1h)`.

## 7. App Insights view vs workspace view (interview favourite)

| App Insights (classic names) | Log Analytics workspace |
|---|---|
| `requests` | `AppRequests` |
| `dependencies` | `AppDependencies` |
| `traces` | `AppTraces` |
| `exceptions` | `AppExceptions` |
| `timestamp` | `TimeGenerated` |
| `duration` | `DurationMs` |
| `name` | `Name` |
| `resultCode` | `ResultCode` |
| `operation_Id` | `OperationId` |

The same query in the workspace:
```kusto
AppRequests
| where TimeGenerated > ago(30m)
| summarize count(), p50=percentile(DurationMs, 50), p99=percentile(DurationMs, 99) by Name
| order by p99 desc
```

## 8. KQL cheat sheet

| Operator | Example | SQL equivalent |
|---|---|---|
| `where` | `where resultCode == "500"` | `WHERE` |
| `project` | `project timestamp, name, duration` | `SELECT cols` |
| `extend` | `extend seconds = duration / 1000` | computed column |
| `summarize ... by` | `summarize count() by name` | `GROUP BY` |
| `order by` / `top` | `top 10 by duration desc` | `ORDER BY` / `TOP` |
| `join` | `requests \| join kind=inner dependencies on operation_Id` | `JOIN` |
| `bin()` | `summarize count() by bin(timestamp, 5m)` | time buckets |
| `render` | `render timechart` | (chart) |
| `ago()` | `ago(30m)`, `ago(1d)` | `DATEADD` |
| `percentile()` | `percentile(duration, 95)` | `PERCENTILE_CONT` |
| `dcount()` | `dcount(user_Id)` | `COUNT(DISTINCT)` |

### Useful follow-up queries

Error rate per endpoint:
```kusto
requests
| where timestamp > ago(1h)
| summarize total = count(), failed = countif(success == false) by name
| extend errorRate = round(100.0 * failed / total, 1)
| order by errorRate desc
```

Latency over time (spot spikes):
```kusto
requests
| where timestamp > ago(1h)
| summarize p95 = percentile(duration, 95) by bin(timestamp, 5m), name
| render timechart
```

SQL calls per request (the Task 1 N+1 check):
```kusto
requests
| where timestamp > ago(1h)
| join kind=inner (dependencies | where type == "SQL") on operation_Id
| summarize sqlCalls = count() by operation_Id, name
| summarize avgSqlCalls = avg(sqlCalls), maxSqlCalls = max(sqlCalls) by name
```

Exclude probe traffic:
```kusto
requests
| where timestamp > ago(30m) and name !startswith "GET /health"
| summarize count(), p99 = percentile(duration, 99) by name
```

## 9. Interview questions

**Q1. Why p99 and not average?**
The average hides the tail. 99 fast requests and 1 slow one give a "good" average, but 1 in 100 users still waits. p50 shows the typical experience; p95/p99 show the worst cases users regularly hit.

**Q2. What's the difference between `requests` and `dependencies`?**
`requests` = calls **into** your app (server spans). `dependencies` = calls your app makes **out** (SQL, HTTP). They're linked by `operation_Id`, which is the trace ID.

**Q3. Why might `count()` not match the real number of requests?**
Sampling. With fixed-rate sampling each kept row has `itemCount` > 1, so use `sum(itemCount)`. Rate-limited sampling, export failures or the ingestion delay can also make counts look low.

**Q4. Why is there a delay before data appears?**
The exporter sends in batches, and App Insights ingestion takes ~2–5 minutes before data can be queried.

**Q5. Can App Insights show a cold start?**
Not in `requests.duration`, which starts when the app receives the request. Use client-side or availability tests, or the platform logs.

**Q6. What's a KQL function, and why save one?**
A named, reusable query. It makes standard checks consistent across a team, keeps queries short, and can take parameters.

**Q7. What's the difference between classic and workspace-based App Insights?**
Workspace-based (now the default) stores data in a Log Analytics workspace (`AppRequests` and so on). The App Insights Logs blade still lets you use the classic names (`requests`) for compatibility.

## 10. Gotchas from this task

| Gotcha | Fix |
|---|---|
| PowerShell pasted into the Logs editor → `syntax error at '='` | PowerShell goes in the terminal; KQL goes in the portal |
| Empty result right after the traffic | Wait 2–5 minutes for ingestion |
| A first request that takes ~55 s | Cold start (scale to zero + paused serverless DB). Use `--max-time` in curl loops |
| `/health` counts higher than the traffic sent | Container Apps probes; filter them out |
| Wide columns cut off in screenshots | Zoom out (Ctrl + -), hide columns, or use `summarize` |

## 11. Cost and cleanup

- Queries are free; this telemetry volume is well inside the 5 GB/month free allowance.
- The **Container Registry (~$5/month)** is the only real cost. After the mentor's review: `azd down --purge` from `day-5\piece4`.
- The `thinkschool-rg` resource group (Task 3 environment) is used by the Task 4 app. Delete it after `azd down`, once Day 5 is finished.
