# Day 5 Task 5: First KQL in Application Insights

**App:** `quotes-api` (Azure Container Apps, deployed in Task 4 with `azd up`)
**Live URL:** https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io/
**Application Insights:** `appi-jjxtbxlsys4ei` in `rg-thinkschool-quotes` (created by azd)
**Date:** 2026-12-11

## 1. How telemetry reaches App Insights (nothing new had to be added)

| Piece | Where |
|---|---|
| App Insights resource | Created by `azd up` (Task 4, `infra/resources.bicep`, monitoring module) |
| Connection string → app | `resources.bicep` sets `APPLICATIONINSIGHTS_CONNECTION_STRING` on the Container App |
| App sends telemetry | `TelemetryExtensions.cs`: when that variable is set, `UseAzureMonitor()` is turned on (Day 4 code) |

Checked on the deployed app (names only, no values):

```
az containerapp show -n quotes-api -g rg-thinkschool-quotes --query "properties.template.containers[0].env[].{name:name, secretRef:secretRef}" -o table

Name                                   SecretRef
-------------------------------------  -----------
APPLICATIONINSIGHTS_CONNECTION_STRING
AZURE_CLIENT_ID
PORT
ConnectionStrings__QuotesDb            db-conn
Jwt__SigningKey                        jwt-key
```

## 2. Traffic

6 endpoints × 10 rounds = 60 requests, from 16:49:44 to 16:50:46 IST:

| Path | Status | curl time |
|---|---|---|
| `/health` | 200 | **54.86 s the first time (cold start)**, then ~0.07 s |
| `/health/live` | 200 | ~0.06 s |
| `/api/quotes?page=1&size=10` | 200 | 0.58 s the first time, then ~0.07 s |
| `/api/quotes/999` | 404 | ~0.07 s |
| `/api/quotes?page=0&size=10` | 400 | ~0.07 s |
| `/api/collections/1/quotes` | 404 | ~0.07 s |

## 3. The KQL query and result

```kusto
requests
| where timestamp > ago(30m)
| summarize count(), p50=percentile(duration, 50), p99=percentile(duration, 99) by name
| order by p99 desc
```

![KQL result](kql-result.png)

| name | count_ | p50 (ms) | p99 (ms) |
|---|---|---|---|
| GET /api/quotes/ | 15 | 5.31 | 514.74 |
| GET /health | 24 | 4.15 | 216.94 |
| GET /api/collections/{id:int}/quotes | 10 | 5.21 | 149.47 |
| GET /health/live | 21 | 0.54 | 87.99 |
| GET /api/quotes/{id:int} | 11 | 4.98 | 37.70 |

## 4. Saved as a function

Saved in App Insights Logs as **`EndpointLatency`** (Save → Save as function). Running just `EndpointLatency` returns the same table. The query text is also in the repo: `infra/kql/endpoint-latency.kql`.

![EndpointLatency function](kql-function.png)

## 5. Observation

**Surprise: the cold start is invisible in App Insights.** My first `GET /health` took **54.9 s** from curl (the app had scaled to zero, so Azure had to start a replica and resume the paused serverless database), but App Insights recorded its `duration` as only **~217 ms** (p99 of `/health`). App Insights measures time *inside* the app, from when Kestrel receives the request, so the ~54 s the user actually waited isn't in `requests.duration` at all. The slowest p99 in the table is `GET /api/quotes/` (**515 ms**), the first real SQL query after startup, while its p50 is only 5 ms.

Also noticed:
- `/health` (24) and `/health/live` (21) have more calls than the 10 I sent: Azure Container Apps' **health probes** call them as well. A second query a few minutes later showed 31 and 28, with no traffic from me.
- `GET /api/quotes/` shows **15**, not 20. A follow-up check (`sum(itemCount)` by `name, resultCode`) showed 8 × 200 and 7 × 400 rows, each with `itemCount` 1, so App Insights didn't compensate for the missing requests. After the 55 s cold start, the other 59 requests arrived within a few seconds, so the likely cause is the Azure Monitor exporter limiting traces per second during the burst. **Not confirmed:** `count()` can undercount bursty traffic, so I wouldn't use it for exact request totals.
