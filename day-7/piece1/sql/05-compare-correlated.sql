-- Day 7 Task 1 (optional): evidence for "why a CTE over a correlated subquery".
-- Runs both versions with STATISTICS IO on. Compare the "Table 'Quotes'" lines:
-- Scan count is how many times Quotes was read, logical reads is the pages read.
-- With 33 rows the numbers are small; the pattern is what matters. The
-- correlated version needs one subquery PER COLUMN, each run once per author.
-- This file is for comparison only. The deliverable is 03-author-quote-summary.sql.

SET NOCOUNT ON;
USE QuotesSqlLab;
GO

SET STATISTICS IO ON;
GO

PRINT '=== A. CTE version (the deliverable, without TOP) ===';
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
SELECT  a.Id AS AuthorId, a.Name AS Author,
        COALESCE(c.QuoteCount, 0) AS QuoteCount,
        l.Text AS MostRecentQuote, l.CreatedAt AS MostRecentAt
FROM dbo.Authors AS a
LEFT JOIN QuoteCounts AS c
       ON c.AuthorId = a.Id
LEFT JOIN LatestQuotes AS l
       ON l.AuthorId = a.Id
      AND l.rn = 1
ORDER BY QuoteCount DESC, a.Name;
GO

PRINT '=== B. Correlated subqueries in the SELECT (what the task says not to do) ===';
SELECT  a.Id AS AuthorId, a.Name AS Author,
        (SELECT COUNT(*)
           FROM dbo.Quotes AS q
          WHERE q.AuthorId = a.Id)                          AS QuoteCount,
        (SELECT TOP (1) q.Text
           FROM dbo.Quotes AS q
          WHERE q.AuthorId = a.Id
          ORDER BY q.CreatedAt DESC, q.Id DESC)             AS MostRecentQuote,
        (SELECT TOP (1) q.CreatedAt                         -- a third lookup just
           FROM dbo.Quotes AS q                             -- to get the date
          WHERE q.AuthorId = a.Id
          ORDER BY q.CreatedAt DESC, q.Id DESC)             AS MostRecentAt
FROM dbo.Authors AS a
ORDER BY QuoteCount DESC, a.Name;
GO

SET STATISTICS IO OFF;
GO
