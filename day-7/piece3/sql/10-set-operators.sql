-- Day 7 Task 3: business questions answered with set operators.
--
--   Q1. Authors with quotes but no tags              -> EXCEPT
--   Q2. Authors in both the 'classic' and 'modern' sets -> INTERSECT
--   Q3. Combined distinct tag list across two categories -> UNION
--
-- Run after 01-schema.sql and 02-seed.sql. Safe to rerun: Part 1 drops and
-- rebuilds only the tables this file adds. Keep this file plain ASCII.

SET NOCOUNT ON;
SET XACT_ABORT ON;
USE QuotesSqlLab;
GO

-------------------------------------------------------------------------------
-- PART 1. Setup: tables the questions need (tags, categories, author sets)
-------------------------------------------------------------------------------

-- The tag/category data below uses Quote Ids 1..33 from 02-seed.sql.
IF (SELECT COUNT(*) FROM dbo.Quotes) <> 33 OR (SELECT MIN(Id) FROM dbo.Quotes) <> 1
    THROW 50000, 'Run 01-schema.sql and 02-seed.sql first (expects Quote Ids 1..33).', 1;
GO

-- Drop what this file created last time (children before parents).
DROP TABLE IF EXISTS dbo.QuoteTags;
DROP TABLE IF EXISTS dbo.AuthorSetMembers;
DROP TABLE IF EXISTS dbo.AuthorSets;
DROP TABLE IF EXISTS dbo.Tags;
IF COL_LENGTH('dbo.Quotes', 'CategoryId') IS NOT NULL
BEGIN
    ALTER TABLE dbo.Quotes DROP CONSTRAINT FK_Quotes_Categories;
    ALTER TABLE dbo.Quotes DROP COLUMN CategoryId;
END;
DROP TABLE IF EXISTS dbo.Categories;
GO

-- Each quote belongs to one category.
CREATE TABLE dbo.Categories
(
    Id   INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Categories PRIMARY KEY,
    Name NVARCHAR(50)       NOT NULL CONSTRAINT UQ_Categories_Name UNIQUE
);

ALTER TABLE dbo.Quotes
    ADD CategoryId INT NULL
        CONSTRAINT FK_Quotes_Categories REFERENCES dbo.Categories (Id);

-- Tags: many-to-many with quotes (a quote can have 0..n tags).
CREATE TABLE dbo.Tags
(
    Id   INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Tags PRIMARY KEY,
    Name NVARCHAR(50)       NOT NULL CONSTRAINT UQ_Tags_Name UNIQUE
);

CREATE TABLE dbo.QuoteTags
(
    QuoteId INT NOT NULL CONSTRAINT FK_QuoteTags_Quotes REFERENCES dbo.Quotes (Id),
    TagId   INT NOT NULL CONSTRAINT FK_QuoteTags_Tags   REFERENCES dbo.Tags (Id),
    CONSTRAINT PK_QuoteTags PRIMARY KEY (QuoteId, TagId)
);

-- Named author sets. A membership table (not a column on Authors) so one
-- author can be in BOTH sets; with a single column, Q2 could never match.
CREATE TABLE dbo.AuthorSets
(
    Id   INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AuthorSets PRIMARY KEY,
    Name NVARCHAR(50)       NOT NULL CONSTRAINT UQ_AuthorSets_Name UNIQUE
);

CREATE TABLE dbo.AuthorSetMembers
(
    AuthorSetId INT NOT NULL CONSTRAINT FK_AuthorSetMembers_Sets    REFERENCES dbo.AuthorSets (Id),
    AuthorId    INT NOT NULL CONSTRAINT FK_AuthorSetMembers_Authors REFERENCES dbo.Authors (Id),
    CONSTRAINT PK_AuthorSetMembers PRIMARY KEY (AuthorSetId, AuthorId)
);
GO

-------------------------------------------------------------------------------
-- PART 1b. Seed. Shaped so each answer has something to get wrong:
--   Q1: Hiro, Isla, Jonas, Kavya have quotes, none tagged  -> the answer
--       Grace has 1 tagged + 1 untagged quote             -> must be EXCLUDED
--       Liam has no quotes (so no tags either)            -> must be EXCLUDED
--   Q2: classic = Ada, Bilal, Chen, Elena, Jonas
--       modern  = Chen, Diya, Elena, Kavya, Liam          -> answer: Chen, Elena
--   Q3: engineering tags = data, design, performance, process, testing
--       operations tags  = performance, process, reliability, testing
--       performance/process/testing are in BOTH           -> must appear ONCE
--       security exists only in a third category          -> must NOT appear
-------------------------------------------------------------------------------
BEGIN TRANSACTION;

INSERT INTO dbo.Categories (Name)
VALUES (N'engineering'), (N'operations'), (N'security');

UPDATE q
SET    q.CategoryId = c.Id
FROM   dbo.Quotes AS q
JOIN   (VALUES ( 1, N'engineering'), ( 2, N'engineering'), ( 3, N'engineering'),
               ( 4, N'engineering'), ( 5, N'engineering'), ( 6, N'engineering'),
               ( 7, N'operations'),  ( 8, N'operations'),  ( 9, N'operations'),
               (10, N'operations'),  (11, N'operations'),
               (12, N'engineering'), (13, N'engineering'), (14, N'engineering'),
               (15, N'engineering'), (16, N'engineering'),
               (17, N'engineering'), (18, N'engineering'), (19, N'operations'),
               (20, N'engineering'),
               (21, N'engineering'), (22, N'engineering'), (23, N'engineering'),
               (24, N'security'),    (25, N'security'),    (26, N'security'),
               (27, N'engineering'), (28, N'engineering'),
               (29, N'operations'),  (30, N'operations'),
               (31, N'engineering'), (32, N'operations'),  (33, N'engineering')
       ) AS v (QuoteId, Category)
  ON   v.QuoteId = q.Id
JOIN   dbo.Categories AS c
  ON   c.Name = v.Category;

INSERT INTO dbo.Tags (Name)
VALUES (N'data'), (N'design'), (N'performance'), (N'process'),
       (N'reliability'), (N'security'), (N'testing');

-- Quotes 28-33 get no tags on purpose (Grace's 2nd quote, Hiro, Isla, Jonas, Kavya).
INSERT INTO dbo.QuoteTags (QuoteId, TagId)
SELECT v.QuoteId, t.Id
FROM (VALUES ( 1, N'process'),     ( 2, N'design'),      ( 3, N'performance'),
             ( 4, N'testing'),     ( 5, N'testing'),     ( 6, N'design'),
             ( 7, N'reliability'), ( 8, N'reliability'), ( 9, N'testing'),
             ( 9, N'reliability'), (10, N'performance'), (11, N'process'),
             (12, N'data'),        (12, N'performance'), (13, N'data'),
             (14, N'performance'), (15, N'data'),        (16, N'performance'),
             (17, N'design'),      (18, N'design'),      (19, N'reliability'),
             (20, N'data'),        (21, N'data'),        (22, N'data'),
             (23, N'performance'), (24, N'security'),    (25, N'security'),
             (26, N'security'),    (27, N'process')
     ) AS v (QuoteId, Tag)
JOIN dbo.Tags AS t
  ON t.Name = v.Tag;

INSERT INTO dbo.AuthorSets (Name)
VALUES (N'classic'), (N'modern');

INSERT INTO dbo.AuthorSetMembers (AuthorSetId, AuthorId)
SELECT s.Id, a.Id
FROM (VALUES (N'classic', N'Ada Brooks'), (N'classic', N'Bilal Khan'),
             (N'classic', N'Chen Wei'),   (N'classic', N'Elena Rossi'),
             (N'classic', N'Jonas Berg'),
             (N'modern',  N'Chen Wei'),   (N'modern',  N'Diya Patel'),
             (N'modern',  N'Elena Rossi'),(N'modern',  N'Kavya Rao'),
             (N'modern',  N'Liam Novak')
     ) AS v (SetName, AuthorName)
JOIN dbo.AuthorSets AS s ON s.Name = v.SetName
JOIN dbo.Authors    AS a ON a.Name = v.AuthorName;

COMMIT TRANSACTION;

PRINT 'Setup done: categories, tags, quote tags, author sets.';
GO

-------------------------------------------------------------------------------
-- PART 2. The three business questions
--
-- Set operator rules used below:
--   * both SELECTs return the same columns, same order, compatible types
--   * column names come from the FIRST SELECT
--   * ORDER BY appears once, at the very end
--   * UNION / INTERSECT / EXCEPT return DISTINCT rows
-------------------------------------------------------------------------------

PRINT '=== Q1. Authors with quotes but no tags (EXCEPT) ===';
-- Translation: (authors who have quotes) MINUS (authors who have a tagged quote).
-- EXCEPT: "in the first set, not in the second". Liam has no quotes, so he is
-- not in the first set; Grace has one tagged quote, so she is in the second.
SELECT  a.Id   AS AuthorId,
        a.Name AS Author
FROM dbo.Authors AS a
JOIN dbo.Quotes  AS q  ON q.AuthorId = a.Id

EXCEPT

SELECT  a.Id,
        a.Name
FROM dbo.Authors   AS a
JOIN dbo.Quotes    AS q  ON q.AuthorId = a.Id
JOIN dbo.QuoteTags AS qt ON qt.QuoteId = q.Id

ORDER BY Author;
GO

PRINT '=== Q2. Authors in both the classic and modern sets (INTERSECT) ===';
-- Translation: (classic authors) IN COMMON WITH (modern authors).
-- INTERSECT: "in both sets". A plain WHERE s.Name IN ('classic','modern')
-- would return authors in EITHER set, which is the wrong question.
SELECT  a.Id   AS AuthorId,
        a.Name AS Author
FROM dbo.Authors          AS a
JOIN dbo.AuthorSetMembers AS m ON m.AuthorId = a.Id
JOIN dbo.AuthorSets       AS s ON s.Id       = m.AuthorSetId
WHERE s.Name = N'classic'

INTERSECT

SELECT  a.Id,
        a.Name
FROM dbo.Authors          AS a
JOIN dbo.AuthorSetMembers AS m ON m.AuthorId = a.Id
JOIN dbo.AuthorSets       AS s ON s.Id       = m.AuthorSetId
WHERE s.Name = N'modern'

ORDER BY Author;
GO

PRINT '=== Q3. Combined distinct tag list across engineering and operations (UNION) ===';
-- Translation: (tags used in engineering) COMBINED WITH (tags used in operations),
-- each tag once. UNION removes duplicates: performance, process and testing
-- are used in both categories but appear once. UNION ALL would list them twice.
SELECT  t.Name AS Tag
FROM dbo.Tags       AS t
JOIN dbo.QuoteTags  AS qt ON qt.TagId = t.Id
JOIN dbo.Quotes     AS q  ON q.Id     = qt.QuoteId
JOIN dbo.Categories AS c  ON c.Id     = q.CategoryId
WHERE c.Name = N'engineering'

UNION

SELECT  t.Name
FROM dbo.Tags       AS t
JOIN dbo.QuoteTags  AS qt ON qt.TagId = t.Id
JOIN dbo.Quotes     AS q  ON q.Id     = qt.QuoteId
JOIN dbo.Categories AS c  ON c.Id     = q.CategoryId
WHERE c.Name = N'operations'

ORDER BY Tag;
GO
