# Day 7 Task 1: Joins and CTEs

For each author, one SQL statement returns their quote count and their most recent quote. It uses a CTE, not a correlated subquery in the SELECT.

## Setup

The query runs against `QuotesSqlLab`, a separate database in this piece's local SQL Server container. It has two tables:

- `Authors(Id, Name)`
- `Quotes(Id, AuthorId → Authors.Id, Text, CreatedAt)`

There is an index on `Quotes(AuthorId, CreatedAt DESC, Id DESC) INCLUDE (Text)`.

The API's `QuotesDb` and its EF migrations are not touched. That schema stores the author as free text and has no timestamp, so it has nothing to join on and no way to define "most recent".

| File | Purpose |
|---|---|
| [01-schema.sql](01-schema.sql) | Creates `QuotesSqlLab`, both tables and the index. Can be rerun. |
| [02-seed.sql](02-seed.sql) | Loads 12 fictional authors and 33 quotes, including edge cases (see below). |
| [03-author-quote-summary.sql](03-author-quote-summary.sql) | The deliverable query. |
| [04-checks.sql](04-checks.sql) | Seven checks that the result is correct. |
| [05-compare-correlated.sql](05-compare-correlated.sql) | The same result written with correlated subqueries, with `STATISTICS IO` for comparison. |

The seed data includes these edge cases:

- One author has no quotes. A LEFT JOIN keeps them; an INNER JOIN would drop them.
- Some authors tie on quote count. They are ordered by name.
- One author's newest quote was inserted first. The query has to use `CreatedAt`, not `Id`.
- Two quotes share a timestamp. `Id DESC` decides which one counts as the latest.

## The SQL

```sql
WITH QuoteCounts AS
(
    SELECT  q.AuthorId,
            COUNT(*) AS QuoteCount
    FROM dbo.Quotes AS q
    GROUP BY q.AuthorId
),
LatestQuotes AS
(
    SELECT  q.AuthorId,
            q.Text,
            q.CreatedAt,
            ROW_NUMBER() OVER (PARTITION BY q.AuthorId
                               ORDER BY q.CreatedAt DESC, q.Id DESC) AS rn
    FROM dbo.Quotes AS q
)
SELECT TOP (10)
        a.Id                      AS AuthorId,
        a.Name                    AS Author,
        COALESCE(c.QuoteCount, 0) AS QuoteCount,
        l.Text                    AS MostRecentQuote,
        l.CreatedAt               AS MostRecentAt
FROM dbo.Authors AS a
LEFT JOIN QuoteCounts AS c
       ON c.AuthorId = a.Id
LEFT JOIN LatestQuotes AS l
       ON l.AuthorId = a.Id
      AND l.rn = 1
ORDER BY QuoteCount DESC, a.Name;
```

Notes:

- There are two CTEs, each with one job. `QuoteCounts` counts each author's quotes, and `LatestQuotes` ranks each author's quotes newest first. Both read `Quotes` in the order of the `(AuthorId, CreatedAt DESC, Id DESC)` index, so neither needs a sort.
- An earlier version used one CTE with `COUNT(*) OVER (PARTITION BY AuthorId)`. It gave the same result, but SQL Server stored the rows in a temporary work table to count them. That cost 111 extra page reads on 33 rows, so the count moved to a plain `GROUP BY`.
- `LEFT JOIN` keeps authors who have no quotes. They show a count of 0 and a NULL quote.
- `l.rn = 1` is in the `ON` clause on purpose. In `WHERE`, it would remove the authors with no quotes and turn the LEFT JOIN into an INNER JOIN. Check 7 in `04-checks.sql` shows this: the wrong version returns 11 rows instead of 12.
- `Id DESC` breaks ties when two quotes have the same timestamp, so the result is the same on every run.

## Result (top 10)

Output of `03-author-quote-summary.sql`, also saved as [result-top10.txt](result-top10.txt):

| AuthorId | Author | QuoteCount | MostRecentQuote | MostRecentAt |
|---:|---|---:|---|---|
| 1 | Ada Brooks | 6 | Ship the small thing today; polish it tomorrow. | 2026-12-12 09:00:00 |
| 2 | Bilal Khan | 5 | Deploy on a Tuesday, not a Friday. | 2026-12-08 12:00:00 |
| 3 | Chen Wei | 5 | Name the join before you write it. | 2026-12-11 15:20:00 |
| 4 | Diya Patel | 4 | When timestamps tie, decide who wins on purpose. | 2026-12-10 08:00:00 |
| 5 | Elena Rossi | 3 | Filter early, join late. | 2026-11-19 09:30:00 |
| 6 | Farid Haddad | 3 | Least privilege is a habit, not a setting. | 2026-12-03 10:15:00 |
| 7 | Grace Okafor | 2 | Leave the code a little clearer than you found it. | 2026-11-27 15:45:00 |
| 8 | Hiro Tanaka | 2 | Timeouts are features. | 2026-09-12 13:30:00 |
| 9 | Isla Murphy | 1 | Document the why; the code already shows the what. | 2026-10-10 10:10:00 |
| 10 | Jonas Berg | 1 | Backups you have not restored are only hopes. | 2026-08-01 08:30:00 |

`(10 rows affected)`

Two rows fall outside the top 10:

- Kavya Rao has 1 quote.
- Liam Novak has 0 quotes and appears as `0 | NULL | NULL`. Check 2 below confirms the query keeps him.

## Checks

Output of `04-checks.sql`:

| Check | Expected | Actual | Result |
|---|---|---|---|
| 1. One row per author | 12 | 12 | PASS |
| 2. Author with no quotes kept (count/quote) | 0/NULL | 0/NULL | PASS |
| 3. Counts match a plain GROUP BY (mismatches) | 0 | 0 | PASS |
| 4. Latest date matches MAX(CreatedAt) (mismatches) | 0 | 0 | PASS |
| 5. Timestamp tie goes to the higher Id (Diya Patel) | When timestamps tie, decide who wins on purpose. | same | PASS |
| 6. Newest by CreatedAt, not by Id (Ada Brooks) | Ship the small thing today; polish it tomorrow. | same | PASS |
| 7. `rn = 1` in WHERE (wrong) loses the zero-quote author | 11 | 11 | PASS |

## Why a CTE here over a correlated subquery?

The CTEs define "count per author" and "latest quote per author" once, as sets, and join them, so the optimizer can choose how to read Quotes (13 reads here). Correlated subqueries in the SELECT force a separate lookup per column for every author (36 reads), and they're harder to read, test and reuse.

### Measured: `STATISTICS IO` from `05-compare-correlated.sql`

All three versions return the same 12 rows.

| Version | Quotes scan count | Quotes logical reads | Worktable logical reads |
|---|---:|---:|---:|
| First draft: one CTE with `COUNT(*) OVER` | 1 | 3 | 111 |
| **Final: two CTEs (`GROUP BY` + `ROW_NUMBER`)** | **13** | **60** | **0** |
| Correlated subqueries in the SELECT | 36 | 72 | 0 |

What the numbers show:

- **The correlated version reads Quotes 36 times** (12 authors × 3 subqueries). The query text sets that: one lookup per column per author, and the optimizer can't merge them.
- **The two-CTE version reads Quotes 13 times.** That's 1 read for the count, plus 1 index seek per author for the latest quote. The optimizer chose this because, with 12 authors, a seek costs only about 2 pages. On a large table it is free to choose one scan instead. The correlated version doesn't leave it that choice.
- **Splitting the CTE removed the work table**, which dropped from 111 page reads to 0.
- **Read with care:** on 33 rows, every version finishes instantly. The numbers show the shape of each plan, not a real speed difference.

## Learning notes

### 1. INNER JOIN, LEFT JOIN, CROSS JOIN

**INNER JOIN** returns only rows that match on both sides.

```sql
SELECT a.Name, q.Text FROM dbo.Authors a INNER JOIN dbo.Quotes q ON q.AuthorId = a.Id;
```

Liam Novak, who has no quotes, is gone from the result.

**LEFT JOIN** returns every row from the left table, matched or not.

```sql
SELECT a.Name, q.Text FROM dbo.Authors a LEFT JOIN dbo.Quotes q ON q.AuthorId = a.Id;
```

Liam stays, with `Text` as NULL.

**CROSS JOIN** returns every combination of the two sides (12 × 12 = 144 rows).

```sql
SELECT a.Name, b.Name FROM dbo.Authors a CROSS JOIN dbo.Authors b;
```

It has no `ON` clause.

An accidental CROSS JOIN (a missing or wrong `ON` condition) is the classic "report suddenly has millions of rows" bug.

### 2. Non-recursive CTE

A named, temporary result set that exists only for one statement. The query above uses two of them, `QuoteCounts` and `LatestQuotes`, so each step has a name and can be tested on its own.

### 3. Recursive CTE

A CTE that refers to itself. It has two parts:

- an **anchor** part, which gives the starting row;
- a **recursive** part, which builds the next row from the previous one.

`UNION ALL` joins the two parts. Typical uses are hierarchies (manager → employee) and number or date series.

```sql
WITH Months AS
(
    SELECT CAST('2026-01-01' AS date) AS MonthStart   -- anchor: the first row
    UNION ALL
    SELECT DATEADD(MONTH, 1, MonthStart)              -- recursive part: next row from the previous one
    FROM Months
    WHERE MonthStart < '2026-12-01'                   -- stop condition
)
SELECT m.MonthStart, COUNT(q.Id) AS QuotesThatMonth
FROM Months m
LEFT JOIN dbo.Quotes q
       ON q.CreatedAt >= m.MonthStart
      AND q.CreatedAt <  DATEADD(MONTH, 1, m.MonthStart)
GROUP BY m.MonthStart
ORDER BY m.MonthStart;
```

This lists all 12 months, including months with zero quotes. That's the LEFT JOIN at work again. The `WHERE` stop condition is required: without it, the recursion only stops when SQL Server reaches its default limit of 100 levels (`MAXRECURSION`) and raises an error.
