# Day 7 -- Task 2: Window functions

## 1. What was the goal?

Write a query that returns, **per author, each quote** with:

-   a **running count** (this is the author's 1st, 2nd, 3rd... quote)
-   the **gap in days since their previous quote**, using `LAG`

The task also says to use `ROW_NUMBER`, `RANK`, `LAG`/`LEAD`, and a running
total with `SUM() OVER (ORDER BY ...)`.

To hand in: the SQL and some sample rows.

Result: **33 rows** (one per quote), and **all 8 checks pass**.

Code and evidence: [`day-7/piece2/sql/`](../../piece2/sql/README.md)
(the main query is `03-quote-timeline.sql`).

## 2. Why this matters, in one line each

-   **Window functions** = calculations across related rows **without losing
    any rows**.
-   **`GROUP BY` vs `OVER`** = `GROUP BY` squashes the rows (33 quotes become
    11 authors); `OVER` keeps all 33 and adds columns.
-   **They replace self-joins and loops.** "Previous row", "running total",
    "rank" and "top N per group" each take one line.
-   **Junior vs senior** = knowing the **frame** (`ROWS` vs `RANGE`) and the
    **tiebreak**, where the silent bugs hide.

## 3. Setup decisions (and why)

| Decision | Why |
|---|---|
| Copied `day-7/piece1` into `day-7/piece2` (without `bin`, `obj`, `.azure`) | Each piece is its own snapshot |
| Its own container: `-p day7-piece2` | piece2 doesn't depend on piece1's database; fresh volume |
| Stopped piece1's container first | Both use port 1433, and only one can hold it |
| Reused `01-schema.sql` + `02-seed.sql` | Same data. Authors have several quotes over months, so the gaps are real numbers |
| **Did not migrate to Azure** | The task allows local SQL Server. Azure would cost money, and `01-schema.sql` uses `USE` / `SINGLE_USER`, which Azure SQL Database doesn't support |

**The first run failed with "Login failed for user 'sa'".** SQL Server needs
about 10-20 seconds to start after `docker compose up`. A retry worked.

## 4. The main query, piece by piece

```sql
SELECT  a.Name AS Author,
        q.Id   AS QuoteId,
        q.CreatedAt,
        COUNT(*) OVER (PARTITION BY q.AuthorId
                       ORDER BY q.CreatedAt, q.Id
                       ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS RunningCount,
        LAG(q.CreatedAt) OVER (PARTITION BY q.AuthorId
                               ORDER BY q.CreatedAt, q.Id)               AS PreviousAt,
        DATEDIFF(DAY,
                 LAG(q.CreatedAt) OVER (PARTITION BY q.AuthorId
                                        ORDER BY q.CreatedAt, q.Id),
                 q.CreatedAt)                                            AS DaysSincePrevious
FROM dbo.Quotes  AS q
JOIN dbo.Authors AS a ON a.Id = q.AuthorId
ORDER BY a.Name, q.CreatedAt, q.Id;
```

| Piece | What it does | Why it's there |
|---|---|---|
| `OVER (...)` | Makes it a window function, so every row stays | We need each quote, not one row per author |
| `PARTITION BY q.AuthorId` | Restarts the calculation for each author | Without it, Bilal's count would continue from Ada's |
| `ORDER BY q.CreatedAt, q.Id` | The order to walk through each author's quotes | Oldest first; `Id` fixes the order of tied timestamps |
| `ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW` | Counts the rows from the first one up to this one | **Required.** The default (`RANGE`) breaks on ties (see 5.2) |
| `COUNT(*) OVER (...)` | Running count: 1, 2, 3... | The "running count" column |
| `LAG(q.CreatedAt) OVER (...)` | The previous row's `CreatedAt` | NULL on each author's first quote |
| `DATEDIFF(DAY, previous, current)` | Days between the two | NULL if the previous one is NULL; 0 for same-day quotes |
| `JOIN` (INNER) | Only authors who have quotes | The result is per quote, so Liam (0 quotes) has nothing to show |
| Final `ORDER BY` | Sorts the output | Window `ORDER BY` does **not** sort the output; it needs its own |

### Sample rows

| Author | QuoteId | CreatedAt | RunningCount | DaysSincePrevious |
|---|---:|---|---:|---:|
| Ada Brooks | 2 | 2026-03-04 | 1 | NULL |
| Ada Brooks | 3 | 2026-05-18 | 2 | 75 |
| Ada Brooks | 4 | 2026-07-22 | 3 | 65 |
| Ada Brooks | 1 | 2026-12-12 | 6 | 41 |
| Diya Patel | 19 | 2026-12-10 08:00 | 3 | 71 |
| Diya Patel | 20 | 2026-12-10 08:00 | 4 | **0** |
| Isla Murphy | 31 | 2026-10-10 | 1 | NULL |

-   **Ada's QuoteId 1 comes last**, because it is ordered by date, not by Id.
-   **Diya's tie gives 3, then 4**, with a gap of 0.
-   **Isla has one quote**, so her count is 1 and her gap is NULL.

## 5. What I learned (practical points)

### 5.1 The shape of every window function

```
FUNCTION()  OVER ( PARTITION BY <groups>   ORDER BY <order>   ROWS <frame> )
                   restart per group       walk order         which rows count
```

-   **No `PARTITION BY`** = the whole result is one group (the monthly running
    total in the tour).
-   **No `ORDER BY`** = no order, so the function works on the whole group.
    `COUNT(*) OVER (PARTITION BY AuthorId)` gives every row the author's
    **total**, not a running count.
-   **`ORDER BY` with no frame** = the default frame is `RANGE UNBOUNDED
    PRECEDING`. This is the trap below.

### 5.2 The big trap: ROWS vs RANGE

| Frame | How it moves | Diya's 4 quotes (last two tied) |
|---|---|---|
| `ROWS` | One **physical row** at a time | 1, 2, **3**, 4 (correct) |
| `RANGE` (the default) | One **value** at a time; tied rows move together | 1, 2, **4**, 4 (wrong; 3 never appears) |

-   **`ORDER BY` alone silently means `RANGE`.** There's no error, just wrong
    numbers when values tie.
-   **Rule: for running counts and running totals, always write `ROWS BETWEEN
    UNBOUNDED PRECEDING AND CURRENT ROW`.**
-   **`ROWS` is also faster.** `RANGE` uses an on-disk worktable, the same
    hidden cost as in Task 1.
-   Check 7 and tour section D both prove the 4,4 result.

### 5.3 Tiebreak: always add a unique column

`ORDER BY CreatedAt` alone leaves Diya's two quotes in no fixed order, so
which one is "3" and which is "4" can change between runs.
`ORDER BY CreatedAt, Id` fixes it. **Same rule as Task 1:** end every
`ORDER BY` with something unique.

### 5.4 LAG and LEAD

| Function | Returns | NULL when |
|---|---|---|
| `LAG(col)` | Value from the **previous** row | First row of the partition |
| `LEAD(col)` | Value from the **next** row | Last row of the partition |
| `LAG(col, 2)` | Two rows back | First two rows |
| `LAG(col, 1, default)` | Previous row, or `default` instead of NULL | Never NULL |

**Before window functions** this needed a self-join: number the rows, then join
row `n` to row `n-1`. Check 5 does exactly that, and its results match `LAG`.

### 5.5 ROW_NUMBER vs RANK vs DENSE_RANK

The authors are ranked by quote count. Bilal and Chen both have 5.

| Author | Quotes | ROW_NUMBER | RANK | DENSE_RANK |
|---|---:|---:|---:|---:|
| Bilal Khan | 5 | 2 | 2 | 2 |
| Chen Wei | 5 | 3 | **2** | **2** |
| Diya Patel | 4 | 4 | **4** | **3** |

-   **`ROW_NUMBER`** is always unique. Use it for "top 1 per group" and paging.
-   **`RANK`** gives ties the same number, then **skips**, like a sports table
    (1, 2, 2, 4).
-   **`DENSE_RANK`** gives ties the same number with **no skip** (1, 2, 2, 3).
-   **Use `COUNT(q.Id)`, not `COUNT(*)`, after a LEFT JOIN.** `COUNT(*)`
    counts Liam's NULL row as 1 quote.

### 5.6 Running total with SUM() OVER

```sql
SUM(QuotesInMonth) OVER (ORDER BY MonthStart
                         ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)
```

The running total goes 2, 4, 6, 8, 11 ... 33. The last value equals the
total number of quotes, which is a quick self-check.
A running count is the same idea: `COUNT(*) OVER` instead of `SUM(x) OVER`.

### 5.7 When window functions run

Logical order of a query:

```
FROM / JOIN -> WHERE -> GROUP BY -> HAVING -> window functions -> SELECT -> ORDER BY
```

-   **`WHERE` runs before window functions.** Filtering out an author's older
    quotes would change `LAG` and the running count for the rows that remain.
-   **You can't use a window function in `WHERE`**
    (`WHERE ROW_NUMBER() OVER (...) = 1` is an error). Put it in a CTE first,
    then filter. That's exactly the Task 1 pattern (`WHERE rn = 1` on the CTE).
-   **A window function can run on top of `GROUP BY` results**, such as
    `SUM(COUNT(*)) OVER (...)`.

### 5.8 DATEDIFF counts boundaries, not durations

-   `DATEDIFF(DAY, '23:00', '01:00 next day')` = **1**, because one midnight
    was crossed.
-   `DATEDIFF(DAY, '00:01', '23:59 same day')` = **0**.
-   For real elapsed time, use `DATEDIFF(HOUR, a, b) / 24.0` or `DATEDIFF(MINUTE, ...)`.
-   **Useful side effect:** the gaps add up exactly, so
    the sum of all gaps = `DATEDIFF(first, last)`. Check 8 uses this.

## 6. How the checks prove it

| Check | What it proves |
|---|---|
| 1. 33 rows | One row per quote, none lost or duplicated |
| 2. Last running count = author's total | The count reaches the right end |
| 3. Running count = ROW_NUMBER | No gaps or repeats (1, 2, 3... exactly) |
| 4. NULL gaps = first quotes (11 / 11) | LAG is NULL only where it should be |
| 5. LAG = self-join on row n-1 | LAG agrees with a completely different method |
| 6. Diya's tie: 3,4 / gap 0 | ROWS + Id tiebreak work |
| 7. Default RANGE gives 4,4 | The trap is real, which is why ROWS is written out |
| 8. Sum of gaps = first-to-last | The gaps are consistent with each other |

**Lesson:** a result can look right and still be wrong. Check it against a
**different method** (checks 3, 5, 8), not against the same query.

## 7. Commands used

The commands are run from `C:\Thinkschool`.

```powershell
docker compose -p day7-piece1 -f day-7\piece1\docker-compose.yml stop          # free port 1433
robocopy day-7\piece1 day-7\piece2 /E /XD bin obj .vs TestResults .azure       # copy
docker compose -p day7-piece2 -f day-7\piece2\docker-compose.yml up -d sqlserver

function Invoke-LabSql($file) { Get-Content $file | docker compose -p day7-piece2 -f day-7\piece2\docker-compose.yml exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Local_Dev_Only_Pa55" -C -b -W -s "|" }

Invoke-LabSql day-7\piece2\sql\01-schema.sql
Invoke-LabSql day-7\piece2\sql\02-seed.sql
Invoke-LabSql day-7\piece2\sql\03-quote-timeline.sql | Out-File -Encoding utf8 day-7\piece2\sql\result-timeline.txt
Invoke-LabSql day-7\piece2\sql\04-window-functions-tour.sql
Invoke-LabSql day-7\piece2\sql\05-checks.sql
```

## 8. What would break this?

| If someone... | What happens | How to fix / avoid |
|---|---|---|
| Removes the `ROWS ...` frame | Tied timestamps get the same running count (4, 4) | Always write `ROWS` for running counts and totals |
| Removes `q.Id` from the window `ORDER BY` | The order of tied rows can change between runs | End every `ORDER BY` with a unique column |
| Removes `PARTITION BY AuthorId` | One count and one LAG across all authors; Bilal's first gap is measured from someone else's quote | Keep the partition |
| Removes the final `ORDER BY` | The output order isn't guaranteed (the window `ORDER BY` doesn't sort the output) | Keep a final `ORDER BY` |
| Adds `WHERE CreatedAt >= '2026-06-01'` | Running counts restart at 1 and the first gap is NULL, so the history is lost | Filter **after** the window: put the query in a CTE, then filter |
| Uses `ROW_NUMBER() ... = 1` in WHERE | Error: window functions aren't allowed in WHERE | CTE first, then `WHERE rn = 1` |
| Uses `RANK` for "latest quote per author" | Two tied rows both get 1, so the author appears twice | Use `ROW_NUMBER` with a tiebreak |
| Uses `COUNT(*)` after a LEFT JOIN | An author with 0 quotes shows 1 | `COUNT(q.Id)` |
| Expects DATEDIFF to be 24-hour periods | 23:00 to 01:00 = 1 day | Use HOUR or MINUTE units if duration matters |
| Runs the scripts right after `docker compose up` | "Login failed for user 'sa'" | Wait 10-20 s and retry |
| Starts piece2 while piece1's container is running | Port 1433 is already in use | `stop` the other project first |

## 9. Git lessons from this task

1.  **Check the file list before `git add`.** The `Remove-Item` step was
    skipped, so four Task-1 files were committed into piece2.
    Fix: `git rm <files>` + a new commit. Habit: run `Get-ChildItem` / `git
    status` and **read** the list before committing.
2.  **`git rm`** deletes the file and stages the deletion in one step.
3.  **`git pull origin main` can bring in surprises.** It merged a `piece4/`
    folder at the repo root from `main`. Check `git log origin/main` before
    pushing, so unexpected content doesn't spread.
4.  **Prefer a new commit over amending** once a merge has landed on top of
    the commit.

## 10. Quick questions to test myself

-   **Window function vs GROUP BY?** GROUP BY collapses rows into one per
    group. A window function keeps every row and adds a value computed over a
    group of rows.
-   **What does PARTITION BY do?** It restarts the calculation for each group.
-   **Why write `ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW`?** With
    `ORDER BY` and no frame, SQL Server uses `RANGE`, which gives tied rows the
    same running value (4, 4 instead of 3, 4). `ROWS` is also faster.
-   **What does LAG return on the first row?** NULL, unless you pass a default:
    `LAG(col, 1, default)`.
-   **LAG vs LEAD?** LAG looks back one row, LEAD looks forward one row.
-   **ROW_NUMBER vs RANK vs DENSE_RANK for 5, 5, 4?** 1, 2, 3 / 1, 1, 3 / 1, 1, 2.
-   **Why can't I use ROW_NUMBER in WHERE?** Window functions run after WHERE.
    Wrap the query in a CTE, then filter.
-   **How do you write a running total?**
    `SUM(x) OVER (ORDER BY ... ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)`.
-   **How did you prove the LAG gaps are right?** A self-join on row n-1
    (no LAG) gave the same gaps (check 5), and the sum of the gaps equals the
    first-to-last days (check 8).
