-- Day 7 Task 2: a short tour of the window functions the task names.
-- Each section is independent. Expected results are in the comments.
--
-- Every window function has the same shape:
--     FUNCTION() OVER (PARTITION BY <groups> ORDER BY <order> [ROWS ...])
--   PARTITION BY = restart for each group (optional: no partition = whole result)
--   ORDER BY     = the order the function walks through the rows
--   ROWS ...     = which rows around the current one to include (the "frame")

SET NOCOUNT ON;
USE QuotesSqlLab;
GO

-------------------------------------------------------------------------------
PRINT '=== A. ROW_NUMBER vs RANK vs DENSE_RANK: authors ranked by quote count ===';
-- How they treat ties (Bilal and Chen both have 5; Elena and Farid both have 3):
--   ROW_NUMBER : always unique         1, 2, 3, 4 ...  (ties broken by Name)
--   RANK       : ties share, then skip 1, 2, 2, 4 ...
--   DENSE_RANK : ties share, no skip   1, 2, 2, 3 ...
-- Expected: Chen = 3 / 2 / 2, Diya = 4 / 4 / 3, Liam = 12 / 12 / 7.
-------------------------------------------------------------------------------
WITH QuoteCounts AS
(
    SELECT  a.Name,
            COUNT(q.Id) AS QuoteCount          -- COUNT(q.Id), not COUNT(*):
    FROM dbo.Authors AS a                      -- counts 0 for Liam, not 1
    LEFT JOIN dbo.Quotes AS q
           ON q.AuthorId = a.Id
    GROUP BY a.Id, a.Name
)
SELECT  Name,
        QuoteCount,
        ROW_NUMBER() OVER (ORDER BY QuoteCount DESC, Name) AS RowNum,
        RANK()       OVER (ORDER BY QuoteCount DESC)       AS Rnk,
        DENSE_RANK() OVER (ORDER BY QuoteCount DESC)       AS DenseRnk
FROM QuoteCounts
ORDER BY QuoteCount DESC, Name;
GO

-------------------------------------------------------------------------------
PRINT '=== B. LAG and LEAD: look one row back and one row forward ===';
-- LAG  = value from the previous row in the partition (NULL on the first row)
-- LEAD = value from the next row in the partition     (NULL on the last row)
-- Note: WHERE runs BEFORE window functions. Filtering by author is safe here
-- because the partition is per author; filtering by date would change LAG/LEAD.
-------------------------------------------------------------------------------
SELECT  a.Name AS Author,
        q.CreatedAt,
        LAG(q.CreatedAt)  OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt, q.Id) AS PreviousAt,
        LEAD(q.CreatedAt) OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt, q.Id) AS NextAt,
        DATEDIFF(DAY, q.CreatedAt,
                 LEAD(q.CreatedAt) OVER (PARTITION BY q.AuthorId
                                         ORDER BY q.CreatedAt, q.Id))               AS DaysUntilNext
FROM dbo.Quotes  AS q
JOIN dbo.Authors AS a ON a.Id = q.AuthorId
WHERE a.Name IN (N'Ada Brooks', N'Diya Patel')
ORDER BY a.Name, q.CreatedAt, q.Id;
GO

-------------------------------------------------------------------------------
PRINT '=== C. Running total with SUM() OVER (ORDER BY ...): quotes per month ===';
-- No PARTITION BY: one running total across the whole year.
-- Expected RunningTotal: 2, 4, 6, 8, 11, 13, 15, 17, 20, 23, 27, 33.
-------------------------------------------------------------------------------
WITH Monthly AS
(
    SELECT  DATEFROMPARTS(YEAR(CreatedAt), MONTH(CreatedAt), 1) AS MonthStart,
            COUNT(*)                                            AS QuotesInMonth
    FROM dbo.Quotes
    GROUP BY DATEFROMPARTS(YEAR(CreatedAt), MONTH(CreatedAt), 1)
)
SELECT  MonthStart,
        QuotesInMonth,
        SUM(QuotesInMonth) OVER (ORDER BY MonthStart
                                 ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS RunningTotal
FROM Monthly
ORDER BY MonthStart;
GO

-------------------------------------------------------------------------------
PRINT '=== D. The trap: ROWS vs the default RANGE frame (Diya Patel) ===';
-- With ORDER BY but no frame, SQL Server uses RANGE UNBOUNDED PRECEDING:
-- rows with the SAME ORDER BY value are treated as one step.
-- Diya's last two quotes share CreatedAt (and here we order by CreatedAt only):
--   ROWS  : 1, 2, 3, 4   (correct running count)
--   RANGE : 1, 2, 4, 4   (both tied rows jump to 4; 3 never appears)
-------------------------------------------------------------------------------
SELECT  q.Id AS QuoteId,
        q.CreatedAt,
        COUNT(*) OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt
                       ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS Count_Rows,
        COUNT(*) OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt)     AS Count_DefaultRange
FROM dbo.Quotes  AS q
JOIN dbo.Authors AS a ON a.Id = q.AuthorId
WHERE a.Name = N'Diya Patel'
ORDER BY q.CreatedAt, q.Id;
GO
