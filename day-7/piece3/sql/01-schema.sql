-- Day 7 Task 1: schema for the joins and CTE exercise.
--
-- Builds a separate database, QuotesSqlLab, next to the API's QuotesDb so
-- the API's EF migrations are never touched. Safe to rerun: it drops and
-- recreates QuotesSqlLab (and only QuotesSqlLab) each time.

SET NOCOUNT ON;
USE master;
GO

IF DB_ID(N'QuotesSqlLab') IS NOT NULL
BEGIN
    ALTER DATABASE QuotesSqlLab SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE QuotesSqlLab;
END;
GO

CREATE DATABASE QuotesSqlLab;
GO

USE QuotesSqlLab;
GO

-- One row per author. In the API, Author is a free-text column on Quotes;
-- here it is its own table so the query has a real foreign-key join.
CREATE TABLE dbo.Authors
(
    Id   INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Authors PRIMARY KEY,
    Name NVARCHAR(100)      NOT NULL CONSTRAINT UQ_Authors_Name UNIQUE
);
GO

-- CreatedAt is what "most recent" means. The API's Quotes table has no
-- timestamp, which is one reason this exercise uses its own schema.
CREATE TABLE dbo.Quotes
(
    Id        INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Quotes PRIMARY KEY,
    AuthorId  INT                NOT NULL
        CONSTRAINT FK_Quotes_Authors REFERENCES dbo.Authors (Id),
    Text      NVARCHAR(1000)     NOT NULL,
    CreatedAt DATETIME2(0)       NOT NULL
        CONSTRAINT DF_Quotes_CreatedAt DEFAULT SYSUTCDATETIME()
);
GO

-- Matches the query's PARTITION BY AuthorId ORDER BY CreatedAt DESC, Id DESC,
-- so the rows arrive already grouped and sorted (no Sort operator in the plan).
-- INCLUDE (Text) means the query never has to go back to the base table.
CREATE INDEX IX_Quotes_AuthorId_CreatedAt
    ON dbo.Quotes (AuthorId, CreatedAt DESC, Id DESC)
    INCLUDE (Text);
GO

PRINT 'QuotesSqlLab schema created.';
GO
