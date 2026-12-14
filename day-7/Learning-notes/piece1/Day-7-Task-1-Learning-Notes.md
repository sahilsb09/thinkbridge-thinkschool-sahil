# Day 7 -- Task 1: Joins and CTEs at depth

## 1. What was the goal?

Write **one SQL statement** that returns each author with:

-   their **quote count**
-   their **most recent quote**

It has to use a **CTE** (`WITH ... AS (...)`), **not** a correlated subquery
inside the SELECT.

To hand in: the SQL, the top 10 rows, and one line on *why a CTE here over a
correlated subquery*.

Result: the query returns the right rows, all **7 checks pass**, and the
`STATISTICS IO` numbers back up the one-line answer.

Code and evidence: [`day-7/piece1/sql/`](../../piece1/sql/README.md)

## 2. Why this matters, in one line each

-   **Joins** = most slow or wrong reports come from a join done wrong:
    the wrong type, the wrong `ON`, or a filter in the wrong place.
-   **CTE** = gives each step of a query a name, so you can read it, test it and
    reuse it.
-   **Correlated subquery in SELECT** = runs again for every outer row, once per
    column. Cheap on 12 rows, painful on 1 million.

## 3. Setup decisions (and why)

| Decision | Why |
|---|---|
| Copied `day-5/piece6` into `day-7/piece1` | Week 2 starts from the latest code |
| **Did not copy `.azure/`** | It points at the deployed Day-5 Azure resources. `azd up` from day-7 would redeploy over them and migrate the Azure `QuotesDb` |
| Started Docker with `-p day7-piece1` | Compose names volumes after the folder. `day-4/piece1` and `day-5/piece1` already use `piece1_...`, so `-p` gives day-7 its own fresh volume |
| Built a separate database, `QuotesSqlLab` | The API's `Quotes` table has a free-text `Author` (nothing to join to) and no `CreatedAt` (no real "most recent"). A separate database also keeps the API's EF migrations untouched |
| Seeded with SQL, not Postman | Postman writes to the API's `QuotesDb`, not `QuotesSqlLab`. It also can't set `CreatedAt` or create an author with 0 quotes |

**Can the API use this later?** Yes, but not by pointing `ConnectionStrings:QuotesDb`
at `QuotesSqlLab`: EF's startup migrations would collide with the existing
`dbo.Quotes`. There are two ways to do it:

-   **A.** Add an EF migration in day-7 (an `Authors` table and `CreatedAt`),
    then run the same CTE from an endpoint.
-   **B.** Add a second, read-only connection string and query `QuotesSqlLab`
    with ADO.NET or Dapper.

## 4. The schema

```
Authors (Id PK, Name UNIQUE)
   1
   |
   *
Quotes  (Id PK, AuthorId FK -> Authors.Id, Text, CreatedAt)

Index: Quotes (AuthorId, CreatedAt DESC, Id DESC) INCLUDE (Text)
```

The index has the **same order as the query's `PARTITION BY ... ORDER BY`**, so
SQL Server reads rows already grouped and sorted, with no Sort step.
`INCLUDE (Text)` means it never has to go back to the table to get the text.

## 5. The final query, piece by piece

```sql
WITH QuoteCounts AS
(
    SELECT AuthorId, COUNT(*) AS QuoteCount
    FROM dbo.Quotes
    GROUP BY AuthorId
),
LatestQuotes AS
(
    SELECT AuthorId, Text, CreatedAt,
           ROW_NUMBER() OVER (PARTITION BY AuthorId
                              ORDER BY CreatedAt DESC, Id DESC) AS rn
    FROM dbo.Quotes
)
SELECT TOP (10)
       a.Id, a.Name,
       COALESCE(c.QuoteCount, 0) AS QuoteCount,
       l.Text, l.CreatedAt
FROM dbo.Authors a
LEFT JOIN QuoteCounts  c ON c.AuthorId = a.Id
LEFT JOIN LatestQuotes l ON l.AuthorId = a.Id AND l.rn = 1
ORDER BY QuoteCount DESC, a.Name;
```

| Piece | What it does | Why it's there |
|---|---|---|
| `QuoteCounts` CTE | One row per author with their count | Job 1, done with a plain `GROUP BY` |
| `LatestQuotes` CTE | Numbers each author's quotes 1, 2, 3... newest first | Job 2. `rn = 1` is the newest |
| `PARTITION BY AuthorId` | Restarts the numbering for each author | Without it, `rn = 1` would be the single newest quote in the whole table |
| `ORDER BY CreatedAt DESC, Id DESC` | Newest first; on a timestamp tie, the higher Id wins | Without the tiebreak, a tie can return a different row on each run |
| `FROM Authors` (left side) | Authors drive the result | Every author must appear, even with 0 quotes |
| `LEFT JOIN` | Keeps authors who have no match | INNER JOIN would drop them |
| `AND l.rn = 1` **in ON** | Joins only the newest quote | In `WHERE` it would drop the 0-quote author (see 6.2) |
| `COALESCE(c.QuoteCount, 0)` | Turns NULL into 0 | An author with no quotes has no row in `QuoteCounts` |
| `ORDER BY QuoteCount DESC, a.Name` | Most quotes first, then A-Z | The name makes the order stable when counts tie |

## 6. What I learned (practical points)

### 6.1 The three joins

| Join | Returns | In this data |
|---|---|---|
| `INNER JOIN` | Only rows that match on both sides | Liam Novak (0 quotes) **disappears** |
| `LEFT JOIN` | Every row from the left, plus matches or NULLs | Liam stays, with NULL text |
| `CROSS JOIN` | Every combination; no `ON` | 12 x 12 = 144 rows |

An **accidental cross join** (a missing or wrong `ON` condition) is the classic
"report suddenly has millions of rows" bug.

### 6.2 The LEFT JOIN trap: ON vs WHERE

```sql
-- Right: the filter is part of the join; authors with no match are kept
LEFT JOIN LatestQuotes l ON l.AuthorId = a.Id AND l.rn = 1

-- Wrong: the filter runs AFTER the join; l.rn is NULL for Liam -> removed
LEFT JOIN LatestQuotes l ON l.AuthorId = a.Id
WHERE l.rn = 1
```

The wrong version **quietly turns the LEFT JOIN into an INNER JOIN**.
It returned **11 rows instead of 12**, and check 7 proves it.

**Rule:** a condition on the **right-hand** table of a LEFT JOIN goes in `ON`.
In `WHERE`, it throws away exactly the rows the LEFT JOIN was there to keep.

### 6.3 CTEs

1.  **A CTE is a named result that lasts one statement.** It's not a table and
    it's not stored. It disappears after the query.
2.  **Several CTEs can be chained with commas**: `WITH A AS (...), B AS (...)`.
    Give each one a single job.
3.  **A CTE can be run on its own** (copy its inner SELECT), which makes it easy
    to test one step at a time.
4.  **A recursive CTE** refers to itself: an anchor part `UNION ALL` a recursive
    part, plus a **stop condition**. It's used for hierarchies and date or number
    series. Without a stop, it fails at `MAXRECURSION` (default 100).

```sql
WITH Months AS (
    SELECT CAST('2026-01-01' AS date) AS MonthStart    -- anchor
    UNION ALL
    SELECT DATEADD(MONTH, 1, MonthStart) FROM Months   -- recursive part
    WHERE MonthStart < '2026-12-01'                     -- stop
)
SELECT m.MonthStart, COUNT(q.Id) AS QuotesThatMonth
FROM Months m
LEFT JOIN dbo.Quotes q
       ON q.CreatedAt >= m.MonthStart
      AND q.CreatedAt <  DATEADD(MONTH, 1, m.MonthStart)
GROUP BY m.MonthStart;
```

This shows all 12 months, **including months with 0 quotes**. That's the
LEFT JOIN at work again.

### 6.4 Window functions

1.  **`ROW_NUMBER() OVER (PARTITION BY x ORDER BY y)`** numbers rows inside
    each group. `rn = 1` gives "the top row per group". This is the standard
    pattern for "latest X per Y".
2.  **`COUNT(*) OVER (PARTITION BY x)`** puts the group's count on every row,
    without collapsing the rows the way `GROUP BY` does.
3.  **Measure before trusting it.** My first version used `COUNT(*) OVER` in a
    single CTE. The answer was correct, but SQL Server built a **Worktable**
    (a temporary copy of the rows) to do the count: **111 extra page reads** on
    only 33 rows. Moving the count to its own `GROUP BY` CTE took the Worktable
    to **0**.

### 6.5 Reading `SET STATISTICS IO ON`

| Version | Quotes scan count | Quotes logical reads | Worktable reads |
|---|---:|---:|---:|
| One CTE (`COUNT(*) OVER`) | 1 | 3 | 111 |
| **Two CTEs (final)** | **13** | **60** | **0** |
| Correlated subqueries | 36 | 72 | 0 |

-   **Scan count** = how many times SQL Server started reading the table.
    An index seek counts too.
-   **Logical reads** = 8 KB pages read from memory. This is the main cost number.
-   **Correlated = 36**: 12 authors x 3 subqueries. **The query text forces
    this**, because each column needs its own lookup per author.
-   **Two CTEs = 13**: 1 scan for the counts, plus 1 seek per author for the
    latest quote. **The optimizer chose this**, because 12 tiny seeks were
    cheap. On a big table it can choose one scan instead.
-   **I predicted about 2 scans and got 13.** Lesson: the plan is the
    optimizer's choice, so measure instead of guessing.
-   On 33 rows everything is instant. The numbers show the **shape** of each
    plan, not a real speed difference.

### 6.6 Seed data that tests something

The seed data was **designed to catch bugs**, not just fill the tables:

| Row(s) | Bug it catches |
|---|---|
| Liam Novak, 0 quotes | INNER JOIN, or `rn = 1` in WHERE |
| Ada's newest quote inserted first (lowest Id) | Ordering by `Id` instead of `CreatedAt` |
| Diya's two quotes with the same `CreatedAt` | A missing tiebreak (the result changes between runs) |
| Bilal and Chen both have 5 | A missing second sort key (order not stable) |

### 6.7 Small SQL Server gotchas I hit

1.  **`DBCC CHECKIDENT (..., RESEED, 0)` on a brand-new table makes the first
    Id 0, not 1.** SQL Server only adds the increment after a row has existed.
    My first run showed AuthorIds `0..11`. Fix: reseed only if
    `sys.identity_columns.last_value IS NOT NULL`.
2.  **`INSERT ... SELECT ... ORDER BY`** is the reliable way to control which
    row gets which identity value.
3.  **`sqlcmd -C`** is needed to trust the container's self-signed certificate;
    without it, the connection fails.
4.  **PowerShell 5.1 pipes text to native programs as ASCII.** Keep `.sql`
    files plain ASCII; an em dash turns into `?`.
5.  **`sqlcmd -b`** stops on the first error. Without it, a failing script can
    look like it succeeded.

## 7. Commands used

The commands are run from `C:\Thinkschool`.

```powershell
# Start this task's own SQL Server (separate project = separate volume)
docker compose -p day7-piece1 -f day-7\piece1\docker-compose.yml up -d sqlserver

# Shortcut: pipe a .sql file into sqlcmd inside the container
function Invoke-LabSql($file) { Get-Content $file | docker compose -p day7-piece1 -f day-7\piece1\docker-compose.yml exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Local_Dev_Only_Pa55" -C -b -W -s "|" }

Invoke-LabSql day-7\piece1\sql\01-schema.sql            # database, tables, index
Invoke-LabSql day-7\piece1\sql\02-seed.sql              # 12 authors, 33 quotes
Invoke-LabSql day-7\piece1\sql\03-author-quote-summary.sql | Out-File -Encoding utf8 day-7\piece1\sql\result-top10.txt
Invoke-LabSql day-7\piece1\sql\04-checks.sql            # 7 x PASS
Invoke-LabSql day-7\piece1\sql\05-compare-correlated.sql  # STATISTICS IO
```

| Flag | Meaning |
|---|---|
| `-p day7-piece1` | Compose project name, so day-7 gets its own container and volume |
| `exec -T` | Run inside the container, without an interactive terminal (needed for piped input) |
| `-S localhost -U sa -P ...` | Server, user, password (local-only password) |
| `-C` | Trust the self-signed certificate |
| `-b` | Stop on error |
| `-W -s "\|"` | Trim spaces, separate columns with `\|` |

## 8. What would break this?

| If someone... | What happens | How to fix / avoid |
|---|---|---|
| Changes `LEFT JOIN` to `INNER JOIN` | Authors with 0 quotes vanish (12 rows become 11) | Keep LEFT; check 1 and check 2 catch it |
| Moves `rn = 1` from `ON` to `WHERE` | Same as above, but harder to spot | Keep it in `ON`; check 7 shows the difference |
| Removes `PARTITION BY AuthorId` | `rn = 1` is the newest quote in the whole table, so only 1 author gets a quote | Keep the partition |
| Removes `Id DESC` from the ORDER BY | Diya's result can change between runs | Always add a unique tiebreak column |
| Removes `COALESCE(..., 0)` | Liam's count shows NULL, not 0 | Keep COALESCE |
| Removes `a.Name` from the final ORDER BY | Authors with equal counts come back in random order | Always end ORDER BY with a unique or stable key |
| Drops the index | Correct results, but a Sort and a full scan on big tables | Keep the index that matches the partition and order |
| Puts `COUNT(*) OVER` back in one CTE | Same result, Worktable reads return | Keep the count in its own `GROUP BY` CTE |
| Starts compose without `-p day7-piece1` | Uses the old `piece1_...` volume from Day 4/5 | Always pass `-p day7-piece1` |
| Points the API's `QuotesDb` at `QuotesSqlLab` | EF migrations fail: "There is already an object named 'Quotes'" | Use an EF migration (A) or a second connection (B) |
| Copies `.azure/` into day-7 and runs `azd up` | Redeploys over the live Day-5 app | Never copy `.azure/` |
| Adds non-ASCII characters to a `.sql` file | Characters turn into `?` when piped from PowerShell 5.1 | Keep the files ASCII, or use `-i` with a copied file |

## 9. How to check it still works

1.  `docker compose -p day7-piece1 -f day-7\piece1\docker-compose.yml ps`
    shows `sqlserver` running.
2.  Run `01`, then `02`: the output shows `Authors 12 | Quotes 33`.
3.  Run `03`: 10 rows, Ada Brooks (6) down to Jonas Berg (1), with AuthorIds 1-10.
4.  Run `04`: all **7 rows say PASS**.
5.  Run `05`: section A has **Worktable 0** and fewer Quotes reads than section B.

## 10. Quick questions to test myself

-   **Why a CTE over a correlated subquery here?** The CTEs define the count and
    the latest quote once, as sets, and join them, so the optimizer chooses how
    to read Quotes (13 reads). Correlated subqueries force one lookup per column
    per author (36 reads), and they're harder to read and test.
-   **Why LEFT JOIN and not INNER?** So authors with 0 quotes still appear.
-   **Why is `rn = 1` in ON and not WHERE?** WHERE runs after the join and
    removes the NULL rows. That turns the LEFT JOIN into an INNER JOIN.
-   **What does `PARTITION BY` do?** It restarts the window function for each
    group (here, each author).
-   **`ROW_NUMBER` vs `RANK`?** `ROW_NUMBER` always gives unique numbers 1, 2, 3.
    `RANK` gives tied rows the same number (1, 1, 3), so `rn = 1` could match
    two quotes.
-   **Why `Id DESC` after `CreatedAt DESC`?** It's the tiebreak: two quotes can
    share a timestamp, and the result must be the same on every run.
-   **What makes a CTE recursive?** It refers to itself: an anchor part
    `UNION ALL` a recursive part, plus a stop condition.
-   **Is a CTE faster than a subquery?** Not automatically. SQL Server expands a
    CTE into the query, much like a view. The gain comes from **what you ask
    for**: set-based steps instead of per-row lookups. Measure with
    `STATISTICS IO`.
-   **What is a Worktable in STATISTICS IO?** A temporary internal table that
    SQL Server builds during the query, here to compute `COUNT(*) OVER`. It's
    hidden cost to watch for.
