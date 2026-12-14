-- Day 7 Task 1: the deliverable.
-- One statement: each author, their quote count, and their most recent quote.
-- Uses CTEs, not a correlated subquery in the SELECT.
--
-- Two CTEs, one job each. Both read Quotes in index order
-- (AuthorId, CreatedAt DESC, Id DESC), so neither needs a sort or a work table.

USE QuotesSqlLab;
GO

WITH QuoteCounts AS
(
    -- Job 1: how many quotes each author has.
    SELECT  q.AuthorId,
            COUNT(*) AS QuoteCount
    FROM dbo.Quotes AS q
    GROUP BY q.AuthorId
),
LatestQuotes AS
(
    -- Job 2: number each author's quotes newest first; rn = 1 is the newest.
    -- Id DESC breaks ties when two quotes share a timestamp.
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
LEFT JOIN QuoteCounts AS c           -- LEFT: authors with no quotes stay in the result
       ON c.AuthorId = a.Id
LEFT JOIN LatestQuotes AS l
       ON l.AuthorId = a.Id
      AND l.rn = 1                   -- in ON, not WHERE: WHERE l.rn = 1 would drop
                                     -- authors with no quotes (l.rn is NULL for them)
ORDER BY QuoteCount DESC, a.Name;
GO
