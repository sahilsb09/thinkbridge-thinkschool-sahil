# Day 7 -- Task 3: Business questions with set operators

## 1. What was the goal?

The task gives **business questions in plain English**, not SQL.
The skill is **translating** each question into sets, then choosing the
right set operator.

| # | Business question | Operator |
|---|---|---|
| Q1 | Authors with quotes but **no tags** | `EXCEPT` |
| Q2 | Authors in **both** the 'classic' and 'modern' sets | `INTERSECT` |
| Q3 | **Combined distinct** tag list across two categories | `UNION` |

To hand in: the three queries, their results, and a note on which set
operator each one uses and why.

Result: all three answers match the expected rows, including the edge cases.

Code and output:
[`day-7/piece3/sql/10-set-operators.sql`](../../piece3/sql/10-set-operators.sql)
and `result-set-operators.txt`.

## 2. Why this matters, in one line each

-   **Real work starts with a question, not a query.** "Who hasn't tagged
    anything?" has to become SQL, and the wording decides the operator.
-   **Set operators combine rows; JOINs combine columns.** Each is a different
    tool for a different job.
-   **The words map to operators.** "But not" means EXCEPT, "both" means
    INTERSECT, and "combined" or "either" means UNION.

## 3. Translating a question in four steps

1.  **Find the level of the answer:** a list of *authors* (Q1, Q2) or of
    *tags* (Q3). Both halves of the query must return exactly that.
2.  **Split the question into two sets** and say them aloud:
    -   Q1: "authors **who have quotes**" and "authors **who have a tagged quote**".
    -   Q2: "**classic** authors" and "**modern** authors".
    -   Q3: "tags used in **engineering**" and "tags used in **operations**".
3.  **Pick the operator from the joining word:**
    -   "...but **not**..." is **EXCEPT**.
    -   "...in **both**..." is **INTERSECT**.
    -   "...**combined** / **either** / all of..." is **UNION**.
4.  **Check the wording for traps.** "Authors with quotes but no tags" does
    *not* mean "all authors with no tags". Liam has no tags, but he also has no
    quotes, so he isn't in the first set.

## 4. Setup: what was added and why

The base `QuotesSqlLab` (from `01-schema.sql` + `02-seed.sql`) only had
`Authors` and `Quotes`. The questions need more:

| Added | Shape | Why |
|---|---|---|
| `Categories` + `Quotes.CategoryId` | One category per quote | Q3 needs "tags in a category" |
| `Tags` + `QuoteTags (QuoteId, TagId)` | Many-to-many | A quote can have 0, 1 or many tags (Q1, Q3) |
| `AuthorSets` + `AuthorSetMembers (AuthorSetId, AuthorId)` | Many-to-many | An author can be in **both** sets. A single `Set` column on `Authors` would make Q2 always empty. |

**Design lesson:** whenever the question says "both", check that the schema
can store "both". One column holds one value, so you need a membership table.

Everything (setup, seed and the 3 queries) is in **one file**. The file is
safe to rerun: it drops only its own tables and the `CategoryId` column first.
It also has a **guard** (`THROW`) that stops with a clear message if
`01`/`02` haven't been run, because the tag data depends on Quote Ids 1..33.

## 5. The three queries, piece by piece

Each query has the same shape: a complete SELECT for set A, the operator,
then a complete SELECT for set B. Each half can be copied and run on its own
to see that set, which helps when explaining or debugging.

### Q1. Authors with quotes but no tags (EXCEPT)

```sql
SELECT a.Id AS AuthorId, a.Name AS Author
FROM Authors a JOIN Quotes q ON q.AuthorId = a.Id                 -- set A: has quotes
EXCEPT
SELECT a.Id, a.Name
FROM Authors a JOIN Quotes q ON q.AuthorId = a.Id
               JOIN QuoteTags qt ON qt.QuoteId = q.Id             -- set B: has a tagged quote
ORDER BY Author;
```

**Result:** Hiro Tanaka, Isla Murphy, Jonas Berg, Kavya Rao.

| Author | In A? | In B? | In result? |
|---|---|---|---|
| Hiro, Isla, Jonas, Kavya | yes | no | **yes** |
| Grace (1 tagged + 1 untagged quote) | yes | **yes** | no |
| Liam (no quotes) | **no** | no | no |
| Everyone else | yes | yes | no |

-   **Why EXCEPT:** the question is "A but not B".
-   **The JOINs create duplicates** (one row per quote), but EXCEPT returns
    distinct rows, so each author appears once.
-   **"No tags" is per author, not per quote.** Grace has an untagged quote,
    but she still has tags, so she is excluded. Read the question at the level
    it's asked.

### Q2. Authors in both the classic and modern sets (INTERSECT)

```sql
SELECT a.Id AS AuthorId, a.Name AS Author
FROM Authors a JOIN AuthorSetMembers m ON m.AuthorId = a.Id
               JOIN AuthorSets s ON s.Id = m.AuthorSetId
WHERE s.Name = 'classic'
INTERSECT
SELECT a.Id, a.Name
FROM Authors a JOIN AuthorSetMembers m ON m.AuthorId = a.Id
               JOIN AuthorSets s ON s.Id = m.AuthorSetId
WHERE s.Name = 'modern'
ORDER BY Author;
```

**Result:** Chen Wei, Elena Rossi.

```
classic: Ada  Bilal  [Chen]  [Elena]  Jonas
modern :             [Chen]  [Elena]  Diya  Kavya  Liam
both   :              Chen    Elena
```

-   **Why INTERSECT:** the question is "in both".
-   **The tempting wrong answer** is `WHERE s.Name IN ('classic', 'modern')`.
    That returns authors in **either** set (8 people), not both.
-   **Another correct way:** `GROUP BY a.Id HAVING COUNT(DISTINCT s.Name) = 2`.
    INTERSECT says the same thing more clearly.

### Q3. Combined distinct tags across two categories (UNION)

```sql
SELECT t.Name AS Tag
FROM Tags t JOIN QuoteTags qt ON qt.TagId = t.Id
            JOIN Quotes q ON q.Id = qt.QuoteId
            JOIN Categories c ON c.Id = q.CategoryId
WHERE c.Name = 'engineering'
UNION
SELECT t.Name
FROM Tags t JOIN QuoteTags qt ON qt.TagId = t.Id
            JOIN Quotes q ON q.Id = qt.QuoteId
            JOIN Categories c ON c.Id = q.CategoryId
WHERE c.Name = 'operations'
ORDER BY Tag;
```

**Result:** data, design, performance, process, reliability, testing.

```
engineering: data  design  performance  process  testing
operations :               performance  process  testing  reliability
combined   : data  design  performance  process  testing  reliability   (6, each once)
```

-   **Why UNION:** the question is "combined, **distinct**". UNION removes the
    3 shared tags.
-   **`UNION ALL` would be wrong here.** It keeps every row from both sides, so
    each tag repeats once per tagged quote in each category.
-   **`security` is correctly missing.** It's only used in the third category.

## 6. What I learned (practical points)

### 6.1 The three operators

| Operator | Returns | Venn |
|---|---|---|
| `A UNION B` | Rows in A **or** B, duplicates removed | everything |
| `A UNION ALL B` | Rows in A **and** B, duplicates **kept** | everything, repeated |
| `A INTERSECT B` | Rows in **both** A and B | the overlap |
| `A EXCEPT B` | Rows in A that are **not** in B | A minus the overlap |

### 6.2 Rules for combining two queries

1.  **The same number of columns**, in the same order, with compatible types.
2.  **Column names come from the first query.** That's why the second
    SELECT in each query has no aliases.
3.  **Only one `ORDER BY`, at the very end.** It sorts the combined result
    and uses the first query's column names (`ORDER BY Author`).
4.  **Results are always distinct** for `UNION`, `INTERSECT` and `EXCEPT`.
    SQL Server has no `INTERSECT ALL` or `EXCEPT ALL`.
5.  **Order matters only for EXCEPT.** `A EXCEPT B` ≠ `B EXCEPT A`.
    UNION and INTERSECT give the same result either way round.
6.  **Precedence: INTERSECT runs first**, then UNION and EXCEPT from left
    to right. `A UNION B INTERSECT C` means `A UNION (B INTERSECT C)`.
    Use brackets when you mix operators.

### 6.3 UNION vs UNION ALL

-   `UNION` has to compare all rows to remove duplicates, which means an extra
    sort or hash step and costs more on big data.
-   `UNION ALL` just appends the second result to the first. Use it when
    duplicates are **impossible** (for example, two different years) or
    **wanted** (counting every occurrence).
-   **A habit worth having:** write `UNION ALL` by default, and use `UNION`
    only when you actually need duplicates removed, as in Q3.

### 6.4 NULLs behave differently in set operators

-   With `=`, `NULL = NULL` is **unknown**, so the rows don't match.
-   In `UNION`, `INTERSECT` and `EXCEPT`, two NULLs **are treated as equal**.
    They are de-duplicated and they match each other.

### 6.5 Other ways to write the same thing, and the NOT IN trap

| Set operator | Same result with | Notes |
|---|---|---|
| `A EXCEPT B` | `WHERE NOT EXISTS (...)` | NOT EXISTS can return extra columns that aren't part of the comparison |
| `A EXCEPT B` | `LEFT JOIN B ... WHERE B.key IS NULL` | The Task 1 LEFT JOIN idea, used the other way round |
| `A EXCEPT B` | `WHERE x NOT IN (SELECT ...)` | ⚠️ **Dangerous:** if the subquery returns any NULL, you get **zero rows** |
| `A INTERSECT B` | `WHERE EXISTS (...)` / `INNER JOIN` + `DISTINCT` | |
| `A UNION B` | One query with `WHERE c.Name IN ('engineering', 'operations')` + `DISTINCT` | Works here because both halves come from the same tables |

**Why `NOT IN` breaks:** `x NOT IN (1, NULL)` means `x <> 1 AND x <> NULL`.
`x <> NULL` is unknown, so the whole condition is never true and no rows come
back. `NOT EXISTS` and `EXCEPT` don't have this problem.

**When a set operator is the better choice:** when both sides are full
queries with their own joins and filters, and you compare **whole rows**. The
query then reads like the business question.

### 6.6 SQL Server details I used

1.  `DROP TABLE IF EXISTS` makes a script safe to rerun.
2.  **Drop child tables before parents** (`QuoteTags` before `Tags`), because
    foreign keys block the other order.
3.  **To drop a column that has a foreign key**, drop the constraint first,
    then the column. `COL_LENGTH('dbo.Quotes', 'CategoryId') IS NOT NULL`
    checks whether the column exists.
4.  **`ALTER TABLE ... ADD` and the `UPDATE` that uses the new column must be
    in separate batches** (`GO` between them). SQL Server compiles the whole
    batch first, and at that point the column doesn't exist yet.
5.  **`IF ... THROW`** stops the script with a clear error. With `sqlcmd -b`,
    nothing after it runs.
6.  **Seeding by name, not Id** (`JOIN dbo.Tags t ON t.Name = v.Tag`) avoids
    hard-coding identity values.

## 7. Commands used

The commands are run from `C:\Thinkschool`.

```powershell
docker compose -p day7-piece2 -f day-7\piece2\docker-compose.yml stop          # free port 1433
robocopy day-7\piece2 day-7\piece3 /E /XD bin obj .vs TestResults .azure       # copy
docker compose -p day7-piece3 -f day-7\piece3\docker-compose.yml up -d sqlserver

function Invoke-LabSql($file) { Get-Content $file | docker compose -p day7-piece3 -f day-7\piece3\docker-compose.yml exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Local_Dev_Only_Pa55" -C -b -W -s "|" }

Invoke-LabSql day-7\piece3\sql\01-schema.sql
Invoke-LabSql day-7\piece3\sql\02-seed.sql
Invoke-LabSql day-7\piece3\sql\10-set-operators.sql | Out-File -Encoding utf8 day-7\piece3\sql\result-set-operators.txt
```

## 8. What would break this?

| If someone... | What happens | How to fix / avoid |
|---|---|---|
| Swaps the two halves of Q1 | `B EXCEPT A` = authors with tags but no quotes = empty | Keep "has quotes" first |
| Starts Q1 from **all** authors (no JOIN to Quotes) | Liam appears: no tags, but also no quotes | The first set must be "authors **with quotes**" |
| Builds Q1 per quote, not per author | Grace appears because one of her quotes is untagged | Compare authors, not quotes |
| Writes Q2 as `WHERE s.Name IN ('classic','modern')` | Authors in **either** set (8), not both (2) | INTERSECT, or `HAVING COUNT(DISTINCT s.Name) = 2` |
| Uses `UNION ALL` for Q3 | Shared tags repeat (once per tagged quote per category) | `UNION` when the question says "distinct" |
| Adds a column to only one half | Error: "must have an equal number of expressions" | Same columns on both sides |
| Puts `ORDER BY` inside the first half | Syntax error | One `ORDER BY` at the very end |
| Rewrites Q1 with `NOT IN` and the subquery can return NULL | **No rows at all** | Use `EXCEPT` or `NOT EXISTS` |
| Mixes UNION and INTERSECT without brackets | INTERSECT runs first, giving an unexpected result | Add brackets |
| Stores classic/modern as one column on Authors | Nobody can be in both sets, so Q2 is always empty | Use a membership table |
| Runs `10-...` before `01` and `02` | The guard stops it with a clear error | Run `01`, then `02`, then `10` |
| Reruns only `02-seed.sql` after `10-...` | `DELETE FROM Quotes` fails: `QuoteTags` references it | Rerun from `01` (it rebuilds everything) |

## 9. Quick questions to test myself

-   **JOIN vs set operator?** A JOIN puts columns side by side. A set operator
    stacks or compares rows from two queries that have the same columns.
-   **UNION vs UNION ALL?** UNION removes duplicates, which costs extra.
    UNION ALL keeps every row and is faster.
-   **Which operator for "A but not B"?** EXCEPT. And `A EXCEPT B` ≠ `B EXCEPT A`.
-   **Which operator for "in both"?** INTERSECT.
-   **Where does ORDER BY go, and which column names can it use?** Once, at the
    end, using the first query's column names.
-   **How do set operators treat NULLs?** As equal (unlike `=`).
-   **Why is `NOT IN` risky?** One NULL in the subquery makes it return nothing.
-   **Why did Q2 need a membership table?** One column can hold only one set,
    so nobody could be in both sets.
-   **In Q1, why is Grace excluded and Liam excluded?** Grace has a tagged
    quote, so she's in set B. Liam has no quotes, so he's not in set A.
-   **What runs first in `A UNION B INTERSECT C`?** `B INTERSECT C`.
-   **Plain SELECTs or CTEs around a set operator?** Plain SELECTs (used here)
    show A / operator / B directly, and each half runs on its own. CTEs
    (`WITH AuthorsWithTags AS (...)`) remove repeated JOINs and are worth it
    when the halves get long. Both return the same rows.
