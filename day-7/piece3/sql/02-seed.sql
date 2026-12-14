-- Day 7 Task 1: seed data. Rerunnable: clears both tables and resets identities.
--
-- The data is shaped to test the query, not just fill it:
--   * Quote counts from 6 down to 0, with ties (Bilal/Chen on 5, Elena/Farid
--     on 3...) so the ORDER BY tiebreak on Name is visible.
--   * Liam Novak has NO quotes: a LEFT JOIN must keep him, an INNER JOIN drops him.
--   * Ada Brooks' newest quote is inserted FIRST (lowest Id): "most recent"
--     must come from CreatedAt, not from Id.
--   * Diya Patel has two quotes with the SAME CreatedAt: the Id DESC tiebreak
--     must pick the later insert ("When timestamps tie...").
-- Authors and quotes are fictional.
-- Keep this file plain ASCII: PowerShell 5.1 pipes text to sqlcmd as ASCII.

SET NOCOUNT ON;
SET XACT_ABORT ON;
USE QuotesSqlLab;
GO

BEGIN TRANSACTION;

DELETE FROM dbo.Quotes;
DELETE FROM dbo.Authors;

-- Reset identities only if the table has ever held rows. On a brand-new table
-- RESEED 0 makes the FIRST Id 0, not 1 (SQL Server only adds the increment
-- once a row has been inserted), so after 01-schema.sql we skip it.
IF EXISTS (SELECT 1 FROM sys.identity_columns
           WHERE object_id = OBJECT_ID(N'dbo.Quotes') AND last_value IS NOT NULL)
    DBCC CHECKIDENT ('dbo.Quotes', RESEED, 0) WITH NO_INFOMSGS;
IF EXISTS (SELECT 1 FROM sys.identity_columns
           WHERE object_id = OBJECT_ID(N'dbo.Authors') AND last_value IS NOT NULL)
    DBCC CHECKIDENT ('dbo.Authors', RESEED, 0) WITH NO_INFOMSGS;

-- ORDER BY Seq makes SQL Server assign identity values in that order,
-- so Author Ids are 1..12 alphabetically.
INSERT INTO dbo.Authors (Name)
SELECT v.Name
FROM (VALUES
    ( 1, N'Ada Brooks'),
    ( 2, N'Bilal Khan'),
    ( 3, N'Chen Wei'),
    ( 4, N'Diya Patel'),
    ( 5, N'Elena Rossi'),
    ( 6, N'Farid Haddad'),
    ( 7, N'Grace Okafor'),
    ( 8, N'Hiro Tanaka'),
    ( 9, N'Isla Murphy'),
    (10, N'Jonas Berg'),
    (11, N'Kavya Rao'),
    (12, N'Liam Novak')      -- zero quotes on purpose
) AS v (Seq, Name)
ORDER BY v.Seq;

-- Seq fixes the Quote Ids (the Diya tie depends on which Id is higher).
-- Authors are matched by name, so no Ids are hard-coded here.
INSERT INTO dbo.Quotes (AuthorId, Text, CreatedAt)
SELECT a.Id, v.Text, v.CreatedAt
FROM (VALUES
    -- Ada Brooks: 6 quotes. Newest one is inserted first (lowest Id).
    ( 1, N'Ada Brooks',   N'Ship the small thing today; polish it tomorrow.',          '2026-12-12T09:00:00'),
    ( 2, N'Ada Brooks',   N'A clear name saves an hour of comments.',                  '2026-03-04T10:00:00'),
    ( 3, N'Ada Brooks',   N'Measure first, then argue.',                               '2026-05-18T14:30:00'),
    ( 4, N'Ada Brooks',   N'The bug is usually one layer below where you are looking.','2026-07-22T08:15:00'),
    ( 5, N'Ada Brooks',   N'Write the test you wish you had last week.',               '2026-09-09T16:45:00'),
    ( 6, N'Ada Brooks',   N'Simple is a decision, not an accident.',                   '2026-11-01T11:00:00'),

    -- Bilal Khan: 5 quotes, newest inserted last.
    ( 7, N'Bilal Khan',   N'Good logs answer questions you have not asked yet.',       '2026-01-15T09:00:00'),
    ( 8, N'Bilal Khan',   N'Every retry needs a limit.',                               '2026-04-02T13:00:00'),
    ( 9, N'Bilal Khan',   N'Read the error message twice before searching it.',        '2026-06-20T10:30:00'),
    (10, N'Bilal Khan',   N'Cache what is expensive, not what is easy.',               '2026-10-05T17:00:00'),
    (11, N'Bilal Khan',   N'Deploy on a Tuesday, not a Friday.',                       '2026-12-08T12:00:00'),

    -- Chen Wei: 5 quotes (ties Bilal on count), newest in the middle.
    (12, N'Chen Wei',     N'An index is a promise about how you will read.',           '2026-02-11T09:45:00'),
    (13, N'Chen Wei',     N'Name the join before you write it.',                       '2026-12-11T15:20:00'),
    (14, N'Chen Wei',     N'Rows you did not ask for still cost you.',                 '2026-05-30T11:10:00'),
    (15, N'Chen Wei',     N'A plan you cannot explain is a plan you cannot trust.',    '2026-08-14T09:00:00'),
    (16, N'Chen Wei',     N'Fewer round trips beat faster round trips.',               '2026-10-28T14:00:00'),

    -- Diya Patel: 4 quotes. The two newest share a timestamp; Seq 20 must win.
    (17, N'Diya Patel',   N'Defaults are decisions someone else made for you.',        '2026-03-21T08:00:00'),
    (18, N'Diya Patel',   N'Make the wrong thing hard to do.',                         '2026-09-30T19:00:00'),
    (19, N'Diya Patel',   N'Two clocks never agree; pick one.',                        '2026-12-10T08:00:00'),
    (20, N'Diya Patel',   N'When timestamps tie, decide who wins on purpose.',         '2026-12-10T08:00:00'),

    -- Elena Rossi: 3 quotes.
    (21, N'Elena Rossi',  N'Start with the question the report must answer.',          '2026-01-08T10:00:00'),
    (22, N'Elena Rossi',  N'Totals that do not add up are a join problem.',            '2026-06-06T12:00:00'),
    (23, N'Elena Rossi',  N'Filter early, join late.',                                 '2026-11-19T09:30:00'),

    -- Farid Haddad: 3 quotes (ties Elena), newest in the middle.
    (24, N'Farid Haddad', N'Secrets belong in a vault, not in a repo.',                '2026-02-27T16:00:00'),
    (25, N'Farid Haddad', N'Least privilege is a habit, not a setting.',               '2026-12-03T10:15:00'),
    (26, N'Farid Haddad', N'Rotate keys before you have to.',                          '2026-07-07T07:07:00'),

    -- Grace Okafor: 2 quotes.
    (27, N'Grace Okafor', N'Small pull requests get real reviews.',                    '2026-04-25T11:00:00'),
    (28, N'Grace Okafor', N'Leave the code a little clearer than you found it.',       '2026-11-27T15:45:00'),

    -- Hiro Tanaka: 2 quotes, newest inserted first.
    (29, N'Hiro Tanaka',  N'Timeouts are features.',                                   '2026-09-12T13:30:00'),
    (30, N'Hiro Tanaka',  N'Every queue needs someone watching its length.',           '2026-05-05T09:00:00'),

    -- One quote each.
    (31, N'Isla Murphy',  N'Document the why; the code already shows the what.',       '2026-10-10T10:10:00'),
    (32, N'Jonas Berg',   N'Backups you have not restored are only hopes.',            '2026-08-01T08:30:00'),
    (33, N'Kavya Rao',    N'Ask what happens when the list is empty.',                 '2026-11-11T11:11:00')
    -- Liam Novak: none.
) AS v (Seq, Author, Text, CreatedAt)
JOIN dbo.Authors AS a
  ON a.Name = v.Author
ORDER BY v.Seq;

COMMIT TRANSACTION;

SELECT
    (SELECT COUNT(*) FROM dbo.Authors) AS Authors,
    (SELECT COUNT(*) FROM dbo.Quotes)  AS Quotes;   -- expect 12 and 33
GO
