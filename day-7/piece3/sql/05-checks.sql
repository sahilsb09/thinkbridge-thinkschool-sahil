-- Day 7 Task 2: checks that the deliverable is right, not just plausible.
-- Every row should say PASS. Check 7 shows the default-RANGE trap.

SET NOCOUNT ON;
USE QuotesSqlLab;
GO

-- The deliverable query (without ORDER BY), kept in a temp table.
SELECT  q.AuthorId,
        a.Name AS Author,
        q.Id   AS QuoteId,
        q.CreatedAt,
        COUNT(*) OVER (PARTITION BY q.AuthorId
                       ORDER BY q.CreatedAt, q.Id
                       ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS RunningCount,
        DATEDIFF(DAY,
                 LAG(q.CreatedAt) OVER (PARTITION BY q.AuthorId
                                        ORDER BY q.CreatedAt, q.Id),
                 q.CreatedAt)                                            AS DaysSincePrevious
INTO #Timeline
FROM dbo.Quotes  AS q
JOIN dbo.Authors AS a ON a.Id = q.AuthorId;

-- An independent way to get each quote's previous quote: number the quotes,
-- then self-join row n to row n-1. No LAG, so it can check LAG's answer.
SELECT  q.Id, q.AuthorId, q.CreatedAt,
        ROW_NUMBER() OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt, q.Id) AS rn
INTO #Numbered
FROM dbo.Quotes AS q;

SELECT  cur.Id AS QuoteId,
        DATEDIFF(DAY, prev.CreatedAt, cur.CreatedAt) AS ExpectedGap
INTO #SelfJoinGaps
FROM #Numbered AS cur
LEFT JOIN #Numbered AS prev
       ON prev.AuthorId = cur.AuthorId
      AND prev.rn       = cur.rn - 1;

SELECT  c.CheckName,
        c.Expected,
        c.Actual,
        CASE WHEN c.Expected = c.Actual THEN 'PASS' ELSE 'FAIL' END AS Result
FROM
(
    SELECT N'1. One row per quote' AS CheckName,
           CAST((SELECT COUNT(*) FROM dbo.Quotes) AS NVARCHAR(200)) AS Expected,
           CAST((SELECT COUNT(*) FROM #Timeline)  AS NVARCHAR(200)) AS Actual

    UNION ALL
    SELECT N'2. Last RunningCount = author total (mismatches)',
           N'0',
           CAST((SELECT COUNT(*)
                 FROM (SELECT AuthorId, MAX(RunningCount) AS LastCount, COUNT(*) AS Total
                       FROM #Timeline GROUP BY AuthorId) AS x
                 WHERE x.LastCount <> x.Total) AS NVARCHAR(200))

    UNION ALL
    SELECT N'3. RunningCount is 1,2,3... with no gaps or repeats (mismatches)',
           N'0',
           CAST((SELECT COUNT(*)
                 FROM #Timeline AS t
                 JOIN #Numbered AS n ON n.Id = t.QuoteId
                 WHERE t.RunningCount <> n.rn) AS NVARCHAR(200))

    UNION ALL
    SELECT N'4. Only first quotes have a NULL gap (NULL gaps / first quotes)',
           CONCAT((SELECT COUNT(*) FROM #Timeline WHERE RunningCount = 1), N' / ',
                  (SELECT COUNT(*) FROM #Timeline WHERE RunningCount = 1)),
           CONCAT((SELECT COUNT(*) FROM #Timeline WHERE DaysSincePrevious IS NULL), N' / ',
                  (SELECT COUNT(*) FROM #Timeline WHERE RunningCount = 1 AND DaysSincePrevious IS NULL))

    UNION ALL
    SELECT N'5. LAG gaps match a self-join on row n-1 (mismatches)',
           N'0',
           CAST((SELECT COUNT(*)
                 FROM #Timeline AS t
                 JOIN #SelfJoinGaps AS s ON s.QuoteId = t.QuoteId
                 WHERE ISNULL(t.DaysSincePrevious, -1) <> ISNULL(s.ExpectedGap, -1)) AS NVARCHAR(200))

    UNION ALL
    SELECT N'6. Diya tie: counts on 2026-12-10 / gap of the 2nd',
           N'3,4 / 0',
           CONCAT((SELECT STRING_AGG(CAST(RunningCount AS NVARCHAR(10)), N',')
                          WITHIN GROUP (ORDER BY QuoteId)
                   FROM #Timeline
                   WHERE Author = N'Diya Patel' AND CreatedAt = '2026-12-10T08:00:00'),
                  N' / ',
                  (SELECT DaysSincePrevious FROM #Timeline
                   WHERE Author = N'Diya Patel' AND RunningCount = 4))

    UNION ALL
    -- The trap: ORDER BY without a frame means RANGE, which treats tied
    -- CreatedAt values as one step. PASS here means "the default really does
    -- give 4,4", i.e. why the deliverable spells out ROWS.
    SELECT N'7. Default RANGE frame (wrong) gives Diya''s tie 4,4',
           N'4,4',
           (SELECT STRING_AGG(CAST(x.rc AS NVARCHAR(10)), N',') WITHIN GROUP (ORDER BY x.Id)
            FROM (SELECT q.Id, q.CreatedAt,
                         COUNT(*) OVER (PARTITION BY q.AuthorId ORDER BY q.CreatedAt) AS rc
                  FROM dbo.Quotes AS q
                  JOIN dbo.Authors AS a ON a.Id = q.AuthorId
                  WHERE a.Name = N'Diya Patel') AS x
            WHERE x.CreatedAt = '2026-12-10T08:00:00')

    UNION ALL
    -- Gaps add up: (first -> 2nd) + (2nd -> 3rd) + ... = first -> last.
    SELECT N'8. Sum of gaps = days from first to last quote (mismatches)',
           N'0',
           CAST((SELECT COUNT(*)
                 FROM (SELECT AuthorId,
                              SUM(DaysSincePrevious)                     AS SumOfGaps,
                              DATEDIFF(DAY, MIN(CreatedAt), MAX(CreatedAt)) AS FirstToLast
                       FROM #Timeline GROUP BY AuthorId) AS g
                 WHERE ISNULL(g.SumOfGaps, 0) <> g.FirstToLast) AS NVARCHAR(200))
) AS c
ORDER BY c.CheckName;

DROP TABLE #Timeline;
DROP TABLE #Numbered;
DROP TABLE #SelfJoinGaps;
GO
