# Day 5 -- Task 1: Diagnose a Slow Endpoint Using Traces

## 1. What was the goal?

**Prove the Day 4 observability works.** Not by saying "tracing is set up",
but by using it to find a real performance problem.

1.  Make one endpoint slow **on purpose**.
2.  Run it locally and call it a few times.
3.  Open the trace viewer, **find the slow span**, and explain it.
4.  Fix it, call it again, and confirm in a **new trace** that the problem is gone.
5.  Bonus: a KQL query that finds similar endpoints in App Insights.

Deliverable: before/after trace screenshots + a 100-word diagnosis note + the
fix commit.

Code lives in `day-5/piece1` (copy of `day-4/piece6`).

## 2. Result

| | Before (trace `ce4a07f`) | After (trace `b6c76b4`) |
|---|---|---|
| Total spans | 52 | 3 |
| SQL queries | 51 | 2 |
| Query shape | 50 × `SELECT TOP(1) ... WHERE Id = @id` | 1 × `SELECT ... WHERE Id IN (...)` |
| Request duration | ~290 ms | 38 ms |
| Grows with collection size? | Yes, 1 query per item | No, always 2 |

-   All 187 tests pass, including **one new regression test** that counts
    SQL spans (section 8).
-   Commits: `471a377` introduces the N+1, **`89f61bc` fixes it**, `c5cc166` +
    `a180ef3` add the evidence.
-   Evidence: `day-5/piece1/evidence/diagnosis.md` (note, screenshots, KQL).

## 3. The key terms, simply

| Term | Meaning |
|---|---|
| **Trace** | The timeline of one request, from start to finish |
| **Span** | One piece of work inside a trace (the request, a SQL query, an HTTP call), with a start time and duration |
| **Root span** | The top span: the request itself. Its duration is the request's duration |
| **Child span** | Work done during the parent. Here: each SQL command |
| **Waterfall** | The dashboard view: one bar per span, placed on a time axis |
| **N+1 query** | 1 query for a list, then 1 more query **per item** in the list |
| **Round trip** | Sending one query to the database and waiting for the answer |
| **p95** | 95% of requests were faster than this. Ignores rare outliers, unlike `max`, and isn't dragged up by them, unlike the average |
| **`operation_Id`** | App Insights' name for the trace ID. Links a request to its SQL calls |

## 4. Why N+1 and not `Thread.Sleep(1500)`?

The task allowed either. I picked N+1:

| | `Thread.Sleep(1500)` | N+1 query |
|---|---|---|
| What the trace shows | One long request span, **nothing under it** | One request span with **51 SQL spans** under it |
| Can I diagnose it from the trace? | No: only "something took 1.5 s" | Yes: the repeated spans point straight at the cause |
| Realistic? | No, nobody ships a sleep | Yes, one of the most common EF Core bugs |

**Lesson:** a trace explains time only where there are spans. A sleep makes
no span, so the trace can't tell you *what* was slow, only *that* it was.

## 5. The bug I planted

New endpoint `GET /api/collections/{id}/quotes`. A `Collection` only stores
`QuoteId`s, so "give me the full quotes" is a real need, and writing it with
a loop is exactly how N+1 happens in real code:

```csharp
var collection = await repository.GetByIdAsync(id, ct);          // query #1

var quotes = new List<Quote>();
foreach (var item in collection.Items.OrderBy(i => i.AddedAt).ThenBy(i => i.QuoteId))
{
    var quote = await quoteRepository.GetByIdAsync(item.QuoteId, ct);  // queries #2..#51
    if (quote is not null) quotes.Add(quote);
}
```

-   **`await` inside `foreach`** = each query waits for the previous one to
    finish. 50 items → 51 round trips, one after another.
-   Each query is fast (3–4 ms). The problem is **how many** there are.

### Demo data: 50 quotes in one collection

N+1 is invisible with 2 items. I needed many.

-   **First idea:** create quotes through `POST /api/quotes`.
-   **Problem:** it needs the `quotes.write` scope, and **locally issued
    tokens don't carry it**. Only Entra tokens do.
-   **Fix:** `DevelopmentDemoDataSeeder` writes straight to the database at
    startup: 50 quotes + collection "Day 5 trace demo". Runs **once** (does
    nothing if the collection exists) and **only in Development**, so tests
    (environment "Testing") never see the demo data.
-   It logs `Demo collection 1 ready: GET /api/collections/1/quotes`, so I
    know which ID to call.

## 6. Reading the "before" trace

![Before](../../piece1/evidence/before-trace.png)

What each part told me:

| Where | What I saw | What it means |
|---|---|---|
| Header | `Duration 0.29s`, `Total spans 52`, `Depth 2` | 51 SQL calls for one collection is far too many |
| First SQL span | 6.02 ms | Loads the collection + its items |
| Other 50 SQL spans | 3–5 ms each | One quote each. **No single query is slow** |
| The bars' positions | Each starts just after the previous one ends | **Sequential**: one waits for the other (`await` in a loop) |
| `db.statement` | `SELECT TOP(?) [q].[Id], ...`, the same on every span | Same query repeated with a different ID = **N+1 signature** |

**The staircase shape is the giveaway.** Overlapping bars = parallel work.
A staircase of identical short bars = a loop of round trips.

51 × ~3.5 ms ≈ 180 ms of SQL. The rest of the 290 ms is the gaps between
round trips and building the response.

## 7. The fix

**The idea:** "give me quote 1... wait... give me quote 2... wait..." becomes
"give me quotes 1 to 50", with one wait.

### New repository method

```csharp
public async Task<IReadOnlyList<Quote>> GetByIdsAsync(
    IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
{
    if (ids.Count == 0)
        return [];                              // no query at all

    return await dbContext.Quotes
        .AsNoTracking()
        .Where(q => ids.Contains(q.Id))         // EF → WHERE Id IN (...)
        .ToListAsync(cancellationToken);
}
```

`ids.Contains(q.Id)` is the key line: EF Core translates a C# `Contains` on
a list into a single SQL `IN (...)`. The real SQL from the Development log:

```sql
SELECT [q].[Id], [q].[Author], [q].[OwnerId], [q].[Text]
FROM [Quotes] AS [q]
WHERE [q].[Id] IN (@ids1, @ids2, @ids3, ..., @ids50)
```

One SQL parameter per ID. Fine for 50; SQL Server allows at most 2,100
parameters per command, which matters only for very large ID lists.

### The endpoint

```csharp
var orderedIds = collection.Items
    .OrderBy(i => i.AddedAt).ThenBy(i => i.QuoteId)
    .Select(i => i.QuoteId)
    .ToList();

var quotesById = (await quoteRepository.GetByIdsAsync(orderedIds, ct))
    .ToDictionary(q => q.Id);                   // query #2: all quotes at once

var quotes = orderedIds
    .Where(quotesById.ContainsKey)              // skip quotes deleted since
    .Select(quoteId => quotesById[quoteId])
    .ToList();                                  // back in collection order
```

-   **Why the dictionary?** SQL `IN (...)` returns rows in whatever order the
    database likes. The old loop returned collection order; the fix must too.
    Re-ordering in memory costs no database calls.
-   **Why `ThenBy(QuoteId)`?** Seeded items were added within the same
    instant, so `AddedAt` ties. The tiebreaker makes the order deterministic.
-   **Changing an interface breaks its fakes.** `FakeQuoteRepository`, plus
    the throwing fakes in `ErrorHandlingTests` and `LoggingTests`, all
    needed `GetByIdsAsync` or the build fails.

### Reading the "after" trace

![After](../../piece1/evidence/after-trace.png)

-   `Total spans 3`, `Duration 38ms`.
-   SQL span 1 (8 ms): collection + items. SQL span 2 (14 ms): all 50 quotes.
-   The batched query is **slower than any single old query** (14 ms vs
    3–4 ms) because it returns 50 rows. That's fine: one 14 ms query replaces
    fifty 3–4 ms queries and the waits between them. Total SQL: ~180 ms → ~22 ms.

## 8. The regression test

`TracingTests.GetCollectionQuotes_UsesTwoSqlQueriesWhateverTheCollectionSize`:

1.  Seed 20 quotes and a collection holding them in **reverse** ID order.
2.  Call the endpoint.
3.  Assert the quotes come back in **collection order** (not ID order).
4.  Find the request span by the `X-Trace-Id` header and count the EF Core
    spans in its trace. Assert **exactly 2**.

It's the same check I did by eye in the dashboard ("Total spans"), made
automatic. If someone puts the loop back, it fails with 21 instead of 2.

**Lesson:** a screenshot proves the fix once; a test proves it on every build.

## 9. Bonus: KQL in Application Insights

How the spans land in App Insights:

| Span | Table | Useful columns |
|---|---|---|
| The request | `requests` | `name`, `duration` (ms), `operation_Id`, `cloud_RoleName` |
| Each SQL call | `dependencies` | `type`, `duration`, `data` (SQL text), `operation_Id` |

`operation_Id` is the trace ID: a request and its SQL calls share it.

Three queries (full text in `evidence/diagnosis.md`):

1.  **Slow endpoints (symptom):** `requests`, `summarize p95 by name`,
    `where p95 > 500`.
    -   **Limit:** my N+1 endpoint (290 ms) **wouldn't show up**. N+1 hides
        while data is small and appears in production when data grows.
2.  **Too many SQL calls per request (cause):** count `dependencies` per
    `operation_Id`, join to `requests`, `summarize avg/max by endpoint`,
    `where max_sql_calls > 10`. Catches N+1 **even while the endpoint is
    still fast**.
3.  **Same statement repeated in one request (fingerprint):** group
    `dependencies` by `operation_Id` + `data`, `where repeats >= 5`. Works
    only if the SQL text is recorded in `data`.

Before relying on them:
-   Check the SQL dependency type name:
    `dependencies | summarize count() by type`. I assumed `"SQL"`.
-   App Insights only has data if the API ran with its connection string.
    Locally the API sent traces to the Aspire dashboard only, so these
    queries are written but **not yet run against real data**.

## 10. What would break this?

| If someone... | What happens | What catches it |
|---|---|---|
| Puts `GetByIdAsync` back in a loop | 1 query per item again | The regression test (21 spans instead of 2) |
| Adds a query per item elsewhere in the endpoint (e.g. author lookup) | N+1 comes back in a new form | Same test (span count goes up) |
| Drops the dictionary re-ordering | Quotes come back in database order | The order assertion in the same test |
| Removes `AddEntityFrameworkCoreInstrumentation()` locally | No SQL spans: dashboard shows only the request | `TracingTests` (no EF Core spans found) |
| Unsets `OTEL_EXPORTER_OTLP_ENDPOINT` | API runs fine, dashboard stays empty | Nobody: check the dashboard after starting |
| Passes 10,000+ IDs to `GetByIdsAsync` | SQL Server's 2,100 parameter limit can be hit | Nobody today: a collection caps at 50 items |
| Judges speed by the first request | Blames the code for a cold start | Nobody: use p95 and warm requests |

## 11. Quick questions to test myself

-   **Why did no single SQL span look slow?** Each was 3–4 ms. The cost was
    51 of them in sequence. N+1 is a "how many" problem, not a "how slow" one.
-   **How do I spot N+1 in a waterfall?** A staircase of identical short
    child spans, one after another, with the same `db.statement`.
-   **Why is the batched query slower than one old query, and still better?**
    It returns 50 rows instead of 1. But one round trip replaces 50.
-   **Why re-order after `IN (...)`?** SQL doesn't promise row order without
    `ORDER BY`; the API promised collection order.
-   **Why p95 instead of average in KQL?** One cold-start outlier can drag
    the average a lot; p95 shows what most users actually get.
-   **Why can't query 1 (slow endpoints) find this bug?** At 50 items the
    endpoint is under the threshold. Counting SQL calls per request (query 2)
    finds the cause before it becomes slow.
-   **What does an empty gap in a trace mean?** Time spent on work with no
    span (here: opening a new database connection).

## 12. Producing the evidence myself (step by step)

### 1. Start SQL Server and the Aspire dashboard

```powershell
cd c:\Thinkschool\day-5\piece1
docker compose up -d
```

Wait ~15–20 s for SQL Server: `docker logs piece1-sqlserver-1` should show
`Recovery is complete`.

### 2. Start the API with trace export

```powershell
$env:OTEL_EXPORTER_OTLP_ENDPOINT = "http://localhost:4317"
dotnet run --project QuotesApi --launch-profile http
```

-   The `http` profile sets Development (seeder + SQL logs) and port 5115.
-   Connection string and seed password come from user secrets.
-   Wait for `Demo collection 1 ready` and `Now listening on: http://localhost:5115`.

### 3. Call the endpoint a few times

```powershell
1..5 | ForEach-Object {
    $r = Invoke-WebRequest -UseBasicParsing http://localhost:5115/api/collections/1/quotes
    "$($r.StatusCode)  X-Trace-Id: $($r.Headers['X-Trace-Id'])"
}
```

### 4. Find the trace

-   Open **http://localhost:18888** → **Traces** → filter `collections`.
-   The **Spans** column tells before from after (52 vs 3).
-   Click a row → waterfall. Click a SQL span → `db.statement` on the right.
-   Match the first 7 characters of `X-Trace-Id` to the trace ID shown.

### 5. Clean up

-   API terminal: **Ctrl+C**.
-   `docker compose down`. **This erases the dashboard's traces**: take the
    screenshots first. The database stays in the Docker volume.

## 13. Gotchas from running it

| What I saw | Cause | Fix |
|---|---|---|
| API crashed at startup: `pre-login handshake ... forcibly closed` | SQL Server container was up but not ready to accept logins yet | Wait for `Recovery is complete` in its logs, then start the API |
| An "after" trace took **0.22 s** with an empty gap before the SQL spans | First request after ~14 idle minutes: a new DB connection had to be opened (not traced by EF) | Call again: warm requests took 25–45 ms |
| First request after starting the API took 1.2 s | Cold start: JIT + first connection | Never judge speed by the first call |
| `Before-trace.png` image would break on GitHub | Windows ignores filename case, GitHub doesn't; the link said `before-trace.png` | `git mv Before-trace.png before-trace.png` (a plain rename on Windows didn't change the case) |
| `dotnet test` fails to build while the API runs | The running API locks `QuotesApi.dll` | Stop the API first |
| `robocopy` "failed" with exit code 1 | For robocopy, 1 means "files copied" | Exit codes 0–7 are success |

### Lessons

1.  **A trace shows *where* time goes, logs only say *how much*.** The
    request log said "290 ms"; the trace showed 51 round trips.
2.  **Spans only explain what is instrumented.** A sleep or a connection open
    shows up as an unexplained gap. Gaps are clues too.
3.  **N+1 hides in small data.** Test with realistic sizes, and monitor query
    *counts*, not just durations.
4.  **Lock fixes in with a test.** Counting spans in an integration test turns
    "I looked at the dashboard" into a check that runs on every build.
5.  **Stage files by path, not `git add .`**, when the working tree has
    unrelated files. And once a commit is pushed, fix it with a new commit,
    not `--amend`.
