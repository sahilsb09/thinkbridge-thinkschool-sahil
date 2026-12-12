# Day 4 Task 6: App Insights alert and KQL evidence

Resources (resource group `rg-quotes-dev`, Central India): Application Insights `appi-quotes-dev`,
Key Vault `kv-quotes-sahil01` (holds `ApplicationInsights--ConnectionString`), action group
`ag-quotes-email`, log search alert rule `Slow POST`.

Telemetry for the queries below came from a local run of `day-4/piece6` on 2026-12-12 at about 05:51 UTC,
started with `KeyVault__Uri` so the app reads the connection string from Key Vault and exports to
App Insights: 5 logins, 5 quote reads and 5 quote creates (which return 403: login tokens have no
`quotes.write` scope).

## 1. Alert: average `POST /api/quotes` latency > 500 ms over 5 minutes, email someone

| Requirement | Setting in the rule |
|---|---|
| Endpoint filter | `requests \| where name startswith "POST /api/quotes"`. App Insights records the route as `POST /api/quotes/` (trailing `/`), so `==` would never match |
| Metric | Measure `duration`, aggregation **Average** |
| Window | Aggregation granularity **5 minutes**, evaluated every **5 minutes** |
| Threshold | **Greater than 500** (ms) |
| Notification | Action group **`ag-quotes-email`** with 1 **Email** receiver (enabled) |
| State | Enabled, severity 2 (Warning), created 2026-12-10 |

![Alert condition](alert-condition.png)

![Alert actions](alert-action.png)

Exported with `az monitor scheduled-query show` ([`alert-rule.json`](alert-rule.json); the
subscription ID and the creator's email address are redacted):

```json
"query": "requests\r\n| where name startswith \"POST /api/quotes\"",
"metricMeasureColumn": "duration",
"timeAggregation": "Average",
"operator": "GreaterThan",
"threshold": 500.0,
"windowSize": "0:05:00",
"evaluationFrequency": "0:05:00",
"actionGroups": [".../actiongroups/ag-quotes-email"],
"enabled": true
```

Action group ([`action-group.json`](action-group.json), address left out):
`ag-quotes-email`, enabled, email receiver `Email0` with status **Enabled**.

**Action group test:** the portal's *Test action group* returned "There was a problem completing
this test", with the email status *Unknown*. The test page notes that "Emails must be verified before
the action group can send notifications", so the likely cause is an unverified address. I have
not yet received a test email, so delivery is **not confirmed**.

### What the alert sees right now

```kql
requests
| where timestamp > ago(1h)
| where name startswith "POST /api/quotes"
| summarize requests = count(), avgDuration = avg(duration) by bin(timestamp, 5m)
```

| timestamp (UTC) | requests | avgDuration |
|---|---|---|
| 2026-12-12 05:50 | 7 | 61.7 ms |

![Alert check](kql-alert-check.png)

The average is far below 500 ms, so the alert correctly did not fire. These requests are
fast because they are rejected (401/403) before any database work.

## 2. KQL: the 10 slowest requests in the last hour

```kql
requests
| where timestamp > ago(1h)
| top 10 by duration desc
| project timestamp, name, resultCode, duration, operation_Id
```

| timestamp (UTC) | name | resultCode | duration (ms) | operation_Id |
|---|---|---|---|---|
| 05:50:58.027 | POST /api/auth/login | 200 | 1664.0 | aeb839c858560a821e34885d40de517b |
| 05:51:00.820 | POST /api/auth/login | 200 | 578.9 | f7dfa21427c7bb7646e040a465a86bcb |
| 05:51:13.919 | POST /api/auth/login | 200 | 457.2 | a9e2fc3ebe90020e997eefa8f949d1d3 |
| 05:50:57.742 | POST /api/quotes/ | 401 | 244.3 | 150194056955d02eb6d5e7e595cffad3 |
| 05:50:59.824 | GET /api/quotes/ | 200 | 211.3 | 1591b8d74c0ca39cb4ed92a0b985be84 |
| 05:51:00.048 | POST /api/quotes/ | 403 | 144.1 | f165f8eb00775565e7d063a613ac2170 |
| 05:51:00.739 | GET /api/quotes/ | 200 | 58.9 | 2c783266109c324687cba147bee12b02 |
| 05:51:01.400 | GET /api/quotes/ | 200 | 57.3 | d97f8e4d430d117e239662daf6004943 |
| 05:51:14.738 | GET /api/quotes/ | 200 | 45.2 | 2098b7c452e692eb82673fe3de4ef36d |
| 05:51:15.834 | GET /api/quotes/ | 200 | 42.0 | 9a64a4d51f04eca00717bbbe47dd81a4 |

![Slowest 10](Kql-slowest-10.png)

Logins are the slowest (BCrypt). The first login after startup took 1664 ms, and later ones
took 450–580 ms. The first request of each kind is slower: the connection pool and EF Core are warming up.

## 3. Optional: correlation for one request

The slowest login above, `operation_Id` **`"aeb839c858560a821e34885d40de517b"`**:

```kql
union requests, dependencies, traces
| where operation_Id == "aeb839c858560a821e34885d40de517b"
| project timestamp, itemType, name, message, duration
| order by timestamp asc
```

| timestamp (UTC) | itemType | name | duration (ms) |
|---|---|---|---|
| 05:50:58.027 | request | POST /api/auth/login | 1664.0 |
| 05:50:58.465 | dependency | SQL: QuotesDb | 48.8 |
| 05:50:58.633 | dependency | verify-password | 555.7 |
| 05:50:59.542 | dependency | SQL: QuotesDb | 30.8 |

![Correlation](kql-correlation-check.png)

The request, both SQL calls and the custom `verify-password` span share one `operation_Id`
(the W3C trace ID). Each SQL query appears **once**, which confirms the fix that turns off EF Core
tracing when Azure Monitor is active.

### Open issue: request-time log lines did not reach App Insights

No `trace` rows (log lines) appear for this request. Checking the `traces` table directly:

```kql
traces
| where timestamp > ago(2h)
| project timestamp, message, operation_Id, severityLevel
| take 20
```

![Traces check](kql-traces-check.png)

Only 4 rows arrived, all from startup (`Now listening on`, `Application started`, `Hosting
environment`, `Content root path`). None of the log lines written *during* requests arrived, such as
`User 1 logged in` or `HTTP POST /api/auth/login responded 200`. So Serilog → OpenTelemetry →
Azure Monitor works for startup logs but not for request logs in this run. The integration test
`LogEvents_ReachOpenTelemetryLogging_WithPropertiesAsAttributes` proves the in-process forwarding,
and the code has no sampling setting or log filter that would explain the difference. **Cause not
confirmed yet.** I am investigating it separately and not guessing here.
