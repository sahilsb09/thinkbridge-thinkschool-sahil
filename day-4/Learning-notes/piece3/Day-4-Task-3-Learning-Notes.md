# Day 4 -- Task 3: Logs, Metrics, Traces -- What Each Is For

## 1. What was the goal?

Understand the **three pillars of observability** and pick the **right one
for the question you're asking**.

-   **Logs**: what happened in a specific request?
-   **Metrics**: how many, how fast, what's the p99?
-   **Traces**: where in this request did the time or error go?
-   All three are tied together by a **correlation ID (trace ID)**.

This task is a concept task plus a quiz. No code to write.

## 2. What is observability?

Being able to understand what's happening **inside a running app** from the
data it sends out, without attaching a debugger to production.

That data comes in three kinds, each good at different questions.

## 3. Pillar 1: Logs (the app's diary)

A **log** is one line written when something happens.

```
10:42:01 Warning  Cannot delete quote 42: not found
```

| Good for | Bad for |
|---|---|
| "What happened during **this specific** request?" | "How often does this happen?" (counting millions of lines is slow and expensive) |

### Structured logging

My QuotesApi already does this:

```csharp
logger.LogWarning("Cannot delete quote {QuoteId}: not found", id);   // ✅ structured
logger.LogWarning($"Cannot delete quote {id}: not found");           // ❌ plain text
```

-   **Structured:** `QuoteId = 42` is stored as its **own field**. I can
    search `QuoteId == 42` exactly.
-   **Interpolated (`$"..."`):** one blob of text. I'm stuck with text search.
-   **Rule:** in `ILogger` calls, use `{Placeholders}`, never `$"..."`.

### High cardinality

A field with **many possible values** (user ID, quote ID, request ID).
Logs handle this well. Metrics don't.

## 4. Pillar 2: Metrics (the dashboard numbers)

A **metric** is a number measured over time.

```
requests per minute:  120, 135, 128, 410 ← spike!
```

| Good for | Bad for |
|---|---|
| "How many? How fast? Is it getting worse?" | "What was **this one user** doing?" (individual requests are lost) |

**Cheap** because they're **pre-aggregated**: the app keeps "500 requests
this minute", not 500 separate records.

### The three metric types

| Type | What it is | Like... | Example |
|---|---|---|---|
| **Counter** | Only goes up | Car odometer | Total logins, total 500 errors |
| **Gauge** | Goes up and down | Fuel gauge | Memory in use, active connections |
| **Histogram** | Measurements grouped into ranges | Grade distribution | Request durations, which give p50/p99 |

### p50 / p99

-   **p99 = 300 ms**: 99% of requests finished in 300 ms or less; the
    slowest 1% took longer.
-   **p50**: the median, the typical request.
-   **Why not the average?** Averages hide slow requests. 99 requests at
    10 ms and one at 5 s averages about 60 ms, which looks fine, but one
    user waited 5 seconds.

### Why not put user IDs on metrics?

Each new value of an attribute creates a **new time series** to store.
A `user_id` attribute with 1 million users means 1 million series. That's
what "metrics are bad at high cardinality" means. Put user IDs in **logs**
and **traces** instead.

## 5. Pillar 3: Traces (one request's full journey)

A **trace** follows **one request** through every step, with timings.

```
Trace abc123: GET /api/quotes/42                     total 2,300 ms
├── Authentication (JWT check)                            5 ms
├── QuoteRepository.GetByIdAsync                      2,250 ms  ← problem
│   └── SQL: SELECT ... FROM Quotes WHERE Id = 42     2,240 ms
└── Write JSON response                                   3 ms
```

| Good for | Bad for |
|---|---|
| "Why is **this** request slow?" / "Where did the error **start**?" | "How many requests were slow this week?" (a metrics question) |

-   **Span:** one box in the tree, one unit of work with a start and end time.
-   **Spans nest:** the SQL query sits inside the repository call, which
    sits inside the request.
-   **Distributed trace:** the same idea across **several services**
    (API → auth service → database → queue).

## 6. The glue: correlation ID (trace ID)

Each request gets **one ID** (e.g. `abc123`) that's attached to everything:

```
Trace:   abc123 → shows the timeline
Logs:    [abc123] Cannot delete quote 42: not found
Metrics: a slow-request sample tagged trace_id=abc123
```

### How a real investigation flows

1.  **Metric:** "p99 latency spiked at 11:40." Something is wrong.
2.  **Trace:** open a slow request from 11:40. **Where** is it slow? The SQL span.
3.  **Logs:** filter by that trace ID. **What exactly** happened? The error
    and its values.

Metrics tell you **that** something is wrong. Traces tell you **where**.
Logs tell you **what**.

## 7. Terms from "What this builds"

| Term | Simple meaning |
|---|---|
| **OpenTelemetry (OTel)** | A free, standard library that collects logs, metrics and traces from your app. Add it once; send the data to almost any backend. |
| **App Insights (Application Insights)** | Azure's monitoring service. One place that stores the data and shows dashboards. |
| **KQL (Kusto Query Language)** | The query language for App Insights data, like SQL for telemetry. Example: `requests \| where duration > 2s` |

## 8. Exercise answer

> A customer reports their API request was slow at 11:42 IST. You need to
> find which database query in their request chain took the longest.
> What do you reach for?

✅ **The distributed trace for that specific request.**

**Why:** the question is about **one specific request** and **where inside
it** the time went. A trace shows every span, including each database
query, with its duration.

| Option | Why not |
|---|---|
| ❌ Metrics dashboard p99 latency chart | Confirms things were slow around 11:42, but it's an aggregate. It can't show **this** request or **which query**. |
| ❌ Log aggregator filtered to that timestamp | Lines from **every** request at 11:42, mixed together, usually without per-query timings. Useful **after** the trace, filtered by its trace ID. |
| ✅ Distributed trace for that request | Shows each span and its duration. The slowest SQL span is the answer. |
| ❌ Container CPU usage chart | A machine-level metric. Tells you if the server was busy, not which query in which request was slow. |

## 9. Rule of thumb

| If the question is... | Use |
|---|---|
| "What happened in **this** request?" | **Logs** |
| "How many, how fast, what's the trend?" | **Metrics** |
| "**Where** in **this** request did the time or error go?" | **Traces** |

## 10. Practice: which pillar?

| Question | Pillar | Why |
|---|---|---|
| How many logins failed in the last hour? | Metrics | Counting, aggregate |
| Why did user 42's delete return 500 at 10:15? | Trace, then logs | One request: find where, then read what |
| Is p99 latency worse since yesterday's deploy? | Metrics | Trend over time |
| Which service in the chain threw the error first? | Traces | Path across services |
| What were the exact values in the failing request? | Logs | Details of one event |
| Is memory slowly growing over the week? | Metrics (gauge) | Number over time |
| How many quotes are created per minute? | Metrics (counter) | Rate |

## 11. What would break observability?

| If someone... | What happens |
|---|---|
| Uses `$"..."` in log calls | Logs become plain text; you can't filter by `QuoteId` |
| Logs passwords, tokens or full request bodies | Secrets end up in the log store, readable by anyone with access |
| Adds `user_id` as a metric attribute | Millions of time series; cost explodes, queries slow down |
| Doesn't put the trace ID on log lines | Can't jump from a slow trace to its logs |
| Only uses averages, not p99 | Slow requests for some users stay hidden |
| Logs every successful request at Information level | Huge, expensive log volume that buries the useful lines |
| Samples 100% of traces in a busy system | High cost; sample a percentage and keep all errors |
| Relies on logs to count errors | Slow, expensive queries; use a counter metric instead |

## 12. Quick questions to test myself

-   **Why are metrics cheap?** They're pre-aggregated: totals, not events.
-   **Why are logs bad at "how often"?** You'd have to count every line.
-   **What's a span?** One unit of work in a trace, with a start and end time.
-   **What joins logs, metrics and traces?** The trace ID (correlation ID).
-   **Why p99 instead of average?** The average hides the slow tail.
-   **Structured vs interpolated logging?** `{QuoteId}` makes a searchable
    field; `$"{id}"` makes plain text.
