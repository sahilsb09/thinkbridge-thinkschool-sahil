-- Day 7 Task 2: the deliverable.
-- Per author, each quote (oldest first) with:
--   RunningCount      = this is the author's 1st, 2nd, 3rd... quote
--   DaysSincePrevious = days since the author's previous quote (LAG)
--
-- Window functions keep every row (33 quotes in, 33 rows out) and add values
-- computed from neighbouring rows of the same author.

USE QuotesSqlLab;
GO

SELECT  a.Id        AS AuthorId,
        a.Name      AS Author,
        q.Id        AS QuoteId,
        q.CreatedAt,

        -- Running count. ROWS (not the default RANGE) counts row by row, so two
        -- quotes with the same CreatedAt get 3 and 4, not 4 and 4.
        -- q.Id in the ORDER BY gives tied timestamps a fixed order.
        COUNT(*) OVER (PARTITION BY q.AuthorId
                       ORDER BY q.CreatedAt, q.Id
                       ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)   AS RunningCount,

        -- The previous quote's time for the same author (NULL for their first).
        LAG(q.CreatedAt) OVER (PARTITION BY q.AuthorId
                               ORDER BY q.CreatedAt, q.Id)                 AS PreviousAt,

        -- Gap in days. DATEDIFF(DAY, ...) counts midnights crossed, so it is
        -- NULL for the first quote (LAG returned NULL) and 0 for same-day quotes.
        DATEDIFF(DAY,
                 LAG(q.CreatedAt) OVER (PARTITION BY q.AuthorId
                                        ORDER BY q.CreatedAt, q.Id),
                 q.CreatedAt)                                              AS DaysSincePrevious,

        q.Text
FROM dbo.Quotes  AS q
JOIN dbo.Authors AS a                -- INNER: the result is per quote, so an
  ON a.Id = q.AuthorId               -- author with no quotes has no rows to show
ORDER BY a.Name, q.CreatedAt, q.Id;
GO
