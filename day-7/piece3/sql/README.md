# Day 7 Task 2: Window functions

For each author, this lists every quote in date order with a **running count** (their 1st, 2nd, 3rd... quote) and the **gap in days since their previous quote**, using `LAG`.

## Setup

This uses the same `QuotesSqlLab` schema and seed data as Task 1 ([01-schema.sql](01-schema.sql), [02-seed.sql](02-seed.sql)). It runs in this piece's own SQL Server container (`docker compose -p day7-piece2`).

| File | Purpose |
|---|---|
| [03-quote-timeline.sql](03-quote-timeline.sql) | The deliverable query |
| [04-window-functions-tour.sql](04-window-functions-tour.sql) | One example each of `ROW_NUMBER` / `RANK` / `DENSE_RANK`, `LAG` / `LEAD`, a `SUM() OVER` running total, and ROWS vs RANGE |
| [05-checks.sql](05-checks.sql) | Eight correctness checks |

## The SQL

```sql
SELECT  a.Id        AS AuthorId,
        a.Name      AS Author,
        q.Id        AS QuoteId,
        q.CreatedAt,
        COUNT(*) OVER (PARTITION BY q.AuthorId
                       ORDER BY q.CreatedAt, q.Id
                       ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)   AS RunningCount,
        LAG(q.CreatedAt) OVER (PARTITION BY q.AuthorId
                               ORDER BY q.CreatedAt, q.Id)                 AS PreviousAt,
        DATEDIFF(DAY,
                 LAG(q.CreatedAt) OVER (PARTITION BY q.AuthorId
                                        ORDER BY q.CreatedAt, q.Id),
                 q.CreatedAt)                                              AS DaysSincePrevious,
        q.Text
FROM dbo.Quotes  AS q
JOIN dbo.Authors AS a
  ON a.Id = q.AuthorId
ORDER BY a.Name, q.CreatedAt, q.Id;
```

Notes:

- **Window functions keep every row.** 33 quotes go in and 33 rows come out, each with values computed from the author's other rows. `GROUP BY` would collapse them to one row per author.
- **`PARTITION BY q.AuthorId`** restarts the count and the `LAG` lookup for each author.
- **`ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW` is required, not decoration.** With `ORDER BY` and no frame, SQL Server defaults to `RANGE`. `RANGE` treats rows with the same `CreatedAt` as one step, so Diya Patel's two quotes at 2026-12-10 08:00 would both get a count of 4, and 3 would never appear. `ROWS` counts one row at a time and gives 3, then 4. Check 7 shows the difference. `ROWS` also avoids the on-disk worktable that `RANGE` uses.
- **`q.Id` in every `ORDER BY`** gives quotes with the same timestamp a fixed order, so the result is the same on every run.
- **`LAG` returns NULL on each author's first quote**, so the gap is NULL there. That's correct: there's no previous quote.
- **`DATEDIFF(DAY, ...)` counts midnights crossed, not 24-hour periods.** For example, 23:00 to 01:00 the next day counts as 1 day. Use `DATEDIFF(HOUR, ...) / 24.0` if elapsed time matters.
- **The join is an INNER JOIN on purpose.** The result has one row per quote, so an author with no quotes (Liam Novak) has nothing to show.

## Sample rows

These rows come from `03-quote-timeline.sql`. The full 33-row output is in [result-timeline.txt](result-timeline.txt).

| Author | QuoteId | CreatedAt | RunningCount | PreviousAt | DaysSincePrevious |
|---|---:|---|---:|---|---:|
| Ada Brooks | 2 | 2026-03-04 10:00 | 1 | NULL | NULL |
| Ada Brooks | 3 | 2026-05-18 14:30 | 2 | 2026-03-04 10:00 | 75 |
| Ada Brooks | 4 | 2026-07-22 08:15 | 3 | 2026-05-18 14:30 | 65 |
| Ada Brooks | 5 | 2026-09-09 16:45 | 4 | 2026-07-22 08:15 | 49 |
| Ada Brooks | 6 | 2026-11-01 11:00 | 5 | 2026-09-09 16:45 | 53 |
| Ada Brooks | 1 | 2026-12-12 09:00 | 6 | 2026-11-01 11:00 | 41 |
| Diya Patel | 17 | 2026-03-21 08:00 | 1 | NULL | NULL |
| Diya Patel | 18 | 2026-09-30 19:00 | 2 | 2026-03-21 08:00 | 193 |
| Diya Patel | 19 | 2026-12-10 08:00 | 3 | 2026-09-30 19:00 | 71 |
| Diya Patel | 20 | 2026-12-10 08:00 | 4 | 2026-12-10 08:00 | 0 |
| Isla Murphy | 31 | 2026-10-10 10:10 | 1 | NULL | NULL |

`(33 rows affected)`

What the rows show:

- **Ada Brooks:** her quotes are ordered by `CreatedAt`, not by `Id`. Quote 1 was inserted first but is her newest, so it comes last with a RunningCount of 6.
- **Diya Patel:** two of her quotes share a timestamp. They get running counts 3 and 4, and the second has a gap of 0. That's `ROWS` plus the `Id` tiebreak at work.
- **Isla Murphy:** she has only one quote, so her running count is 1 and her gap is NULL, because there's no previous quote.

## Checks

Output of `05-checks.sql`:

| Check | Expected | Actual | Result |
|---|---|---|---|
| 1. One row per quote | 33 | 33 | PASS |
| 2. Last RunningCount = author total (mismatches) | 0 | 0 | PASS |
| 3. RunningCount is 1,2,3... with no gaps or repeats (mismatches) | 0 | 0 | PASS |
| 4. Only first quotes have a NULL gap (NULL gaps / first quotes) | 11 / 11 | 11 / 11 | PASS |
| 5. LAG gaps match a self-join on row n-1 (mismatches) | 0 | 0 | PASS |
| 6. Diya tie: counts on 2026-12-10 / gap of the 2nd | 3,4 / 0 | 3,4 / 0 | PASS |
| 7. Default RANGE frame (wrong) gives Diya's tie 4,4 | 4,4 | 4,4 | PASS |
| 8. Sum of gaps = days from first to last quote (mismatches) | 0 | 0 | PASS |

## The other window functions (from `04-window-functions-tour.sql`)

**ROW_NUMBER vs RANK vs DENSE_RANK** rank the authors by quote count, and each treats ties differently:

| Author | Quotes | ROW_NUMBER | RANK | DENSE_RANK |
|---|---:|---:|---:|---:|
| Ada Brooks | 6 | 1 | 1 | 1 |
| Bilal Khan | 5 | 2 | 2 | 2 |
| Chen Wei | 5 | 3 | **2** | **2** |
| Diya Patel | 4 | 4 | **4** | **3** |
| ... | | | | |
| Liam Novak | 0 | 12 | 12 | 7 |

- **`ROW_NUMBER`** always gives a unique number.
- **`RANK`** gives tied rows the same number, then skips: 2, 2, 4.
- **`DENSE_RANK`** gives tied rows the same number with no skip: 2, 2, 3.

**LEAD** is the mirror of `LAG`: it looks at the next row. `DaysUntilNext` is NULL on each author's last quote.

**Running total with `SUM() OVER`:** quotes per month through 2026, with no `PARTITION BY`, so one total runs across the whole year:

| Month | Quotes | RunningTotal |
|---|---:|---:|
| 2026-01 | 2 | 2 |
| 2026-02 | 2 | 4 |
| ... | | |
| 2026-11 | 4 | 27 |
| 2026-12 | 6 | **33** |

**ROWS vs the default RANGE frame** on Diya Patel's quotes, ordered by `CreatedAt` only:

| QuoteId | CreatedAt | Count with ROWS | Count with default RANGE |
|---:|---|---:|---:|
| 17 | 2026-03-21 08:00 | 1 | 1 |
| 18 | 2026-09-30 19:00 | 2 | 2 |
| 19 | 2026-12-10 08:00 | **3** | **4** |
| 20 | 2026-12-10 08:00 | 4 | 4 |
