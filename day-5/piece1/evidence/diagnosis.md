# Day 5 Task 1: Diagnosing a slow endpoint with traces

## Diagnosis note

This trace showed the slow span was `GET /api/collections/{id}/quotes` (290 ms, 52 spans). Under it were 51 sequential SQL spans: one loading the collection, then 50 identical `SELECT TOP(1) … WHERE Id = @id` queries of 3–4 ms each. No single query was slow; the cost came from the number of round trips. The cause was an N+1: the endpoint called `GetByIdAsync` for each item inside a `foreach`, so latency grew linearly with collection size. I'd fix it by collecting the quote IDs and loading them in one `WHERE Id IN (...)` query, then restoring collection order in memory. After the fix, the trace shows 3 spans and 38 ms.

## Evidence

### Before: trace `ce4a07f`

![Before: 52 spans, 51 sequential SQL queries](before-trace.png)

### After: trace `b6c76b4`

![After: 3 spans, 2 SQL queries](after-trace.png)

### Before vs after

| | Before (`ce4a07f`) | After (`b6c76b4`) |
|---|---|---|
| Total spans | 52 | 3 |
| SQL queries | 51 | 2 |
| Query shape | 50 × `SELECT TOP(1) ... WHERE Id = @id` | 1 × `SELECT ... WHERE Id IN (...)` |
| Request duration | ~290 ms | 38 ms |
| Scales with collection size | Linearly (1 query per item) | Constant (2 queries) |

Measured locally: SQL Server in Docker, a collection of 50 quotes, warm connection. The first request after the API had been idle took longer (about 0.22 s), because it had to open a new database connection. That time appears in the trace as a gap with no span.

## Fix

- `IQuoteRepository.GetByIdsAsync`: one query for many IDs (`WHERE Id IN (...)`).
- `GET /api/collections/{id}/quotes` calls it once, then puts the quotes back in collection order in memory.
- Regression test `TracingTests.GetCollectionQuotes_UsesTwoSqlQueriesWhateverTheCollectionSize` fails if the endpoint returns to one query per item.

## Bonus: KQL to find similar problems in Application Insights

Each request span becomes a row in `requests`; each SQL span becomes a row in `dependencies`. They share `operation_Id`, the trace ID.

### 1. Slow endpoints (the symptom)

```kusto
requests
| where timestamp > ago(24h)
| where cloud_RoleName == "QuotesApi"
| summarize
    calls = count(),
    p50_ms = percentile(duration, 50),
    p95_ms = percentile(duration, 95),
    max_ms = max(duration)
  by name
| where p95_ms > 500
| order by p95_ms desc
```

Uses p95 rather than the average, so a few cold-start requests don't hide or fake a problem. Limitation: an N+1 endpoint stays under the threshold while its data is small (this one took 290 ms at 50 items), so it may not show up here.

### 2. Endpoints with too many SQL calls per request (the cause)

```kusto
let window = ago(24h);
requests
| where timestamp > window
| where cloud_RoleName == "QuotesApi"
| project operation_Id, endpoint = name, request_ms = duration
| join kind=inner (
    dependencies
    | where timestamp > window
    | where type == "SQL"
    | summarize sql_calls = count(), sql_ms = sum(duration) by operation_Id
  ) on operation_Id
| summarize
    requests = count(),
    avg_sql_calls = avg(sql_calls),
    max_sql_calls = max(sql_calls),
    p95_request_ms = percentile(request_ms, 95)
  by endpoint
| where max_sql_calls > 10
| order by max_sql_calls desc
```

Before the fix this endpoint would show about 51 SQL calls per request; after the fix, 2 (below the threshold).

### 3. The same SQL statement repeated in one request (the N+1 fingerprint)

```kusto
dependencies
| where timestamp > ago(24h)
| where type == "SQL"
| summarize repeats = count() by operation_Id, statement = data
| where repeats >= 5
| join kind=inner (requests | project operation_Id, endpoint = name) on operation_Id
| summarize traces = dcount(operation_Id), max_repeats = max(repeats) by endpoint, statement
| order by max_repeats desc
```

Works only if the SQL text is recorded in `data`.

Notes:
- Check the SQL dependency type name first with `dependencies | summarize count() by type`, and adjust `type == "SQL"` if it differs.
- The API sends to Application Insights only when its connection string is configured. Running locally against the Aspire dashboard alone sends nothing there.
