-- Day 7 Task 1: checks that the deliverable query is right, not just plausible.
-- Every row should say PASS. Check 7 shows the classic LEFT JOIN mistake.

SET NOCOUNT ON;
USE QuotesSqlLab;
GO

-- The deliverable query without TOP, kept in a temp table so each check can read it.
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
            q.Id,
            q.Text,
            q.CreatedAt,
            ROW_NUMBER() OVER (PARTITION BY q.AuthorId
                               ORDER BY q.CreatedAt DESC, q.Id DESC) AS rn
    FROM dbo.Quotes AS q
)
SELECT  a.Id                      AS AuthorId,
        a.Name                    AS Author,
        COALESCE(c.QuoteCount, 0) AS QuoteCount,
        l.Id                      AS QuoteId,
        l.Text                    AS MostRecentQuote,
        l.CreatedAt               AS MostRecentAt
INTO #Summary
FROM dbo.Authors AS a
LEFT JOIN QuoteCounts AS c
       ON c.AuthorId = a.Id
LEFT JOIN LatestQuotes AS l
       ON l.AuthorId = a.Id
      AND l.rn = 1;

SELECT  c.CheckName,
        c.Expected,
        c.Actual,
        CASE WHEN c.Expected = c.Actual THEN 'PASS' ELSE 'FAIL' END AS Result
FROM
(
    SELECT N'1. One row per author' AS CheckName,
           CAST((SELECT COUNT(*) FROM dbo.Authors) AS NVARCHAR(200)) AS Expected,
           CAST((SELECT COUNT(*) FROM #Summary)    AS NVARCHAR(200)) AS Actual

    UNION ALL
    SELECT N'2. Author with no quotes kept (count/quote)',
           N'0/NULL',
           (SELECT CONCAT(QuoteCount, N'/', IIF(MostRecentQuote IS NULL, N'NULL', N'NOT NULL'))
            FROM #Summary WHERE Author = N'Liam Novak')

    UNION ALL
    SELECT N'3. Counts match a plain GROUP BY (mismatches)',
           N'0',
           CAST((SELECT COUNT(*)
                 FROM #Summary AS s
                 LEFT JOIN (SELECT AuthorId, COUNT(*) AS Cnt
                            FROM dbo.Quotes GROUP BY AuthorId) AS g
                        ON g.AuthorId = s.AuthorId
                 WHERE s.QuoteCount <> COALESCE(g.Cnt, 0)) AS NVARCHAR(200))

    UNION ALL
    SELECT N'4. Latest date matches MAX(CreatedAt) (mismatches)',
           N'0',
           CAST((SELECT COUNT(*)
                 FROM #Summary AS s
                 JOIN (SELECT AuthorId, MAX(CreatedAt) AS Latest
                       FROM dbo.Quotes GROUP BY AuthorId) AS m
                   ON m.AuthorId = s.AuthorId
                 WHERE s.MostRecentAt <> m.Latest) AS NVARCHAR(200))

    UNION ALL
    SELECT N'5. Timestamp tie goes to the higher Id (Diya Patel)',
           N'When timestamps tie, decide who wins on purpose.',
           (SELECT MostRecentQuote FROM #Summary WHERE Author = N'Diya Patel')

    UNION ALL
    SELECT N'6. Newest by CreatedAt, not by Id (Ada Brooks)',
           N'Ship the small thing today; polish it tomorrow.',
           (SELECT MostRecentQuote FROM #Summary WHERE Author = N'Ada Brooks')

    UNION ALL
    -- The mistake: rn = 1 in WHERE instead of ON. Authors with no quotes have
    -- rn = NULL, WHERE throws them away, and the LEFT JOIN acts as an INNER JOIN.
    -- PASS here means "the wrong version really does lose 1 author" (12 -> 11).
    SELECT N'7. rn = 1 in WHERE (wrong) loses the zero-quote author',
           N'11',
           CAST((SELECT COUNT(*)
                 FROM dbo.Authors AS a
                 LEFT JOIN (SELECT AuthorId,
                                   ROW_NUMBER() OVER (PARTITION BY AuthorId
                                                      ORDER BY CreatedAt DESC, Id DESC) AS rn
                            FROM dbo.Quotes) AS r
                        ON r.AuthorId = a.Id
                 WHERE r.rn = 1) AS NVARCHAR(200))
) AS c
ORDER BY c.CheckName;

DROP TABLE #Summary;
GO
