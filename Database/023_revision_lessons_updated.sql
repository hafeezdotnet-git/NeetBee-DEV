/* ============================================================================
   NEET BEE - adds the Last Updated date to revision lessons.
   Run after 022.  sqlcmd -S localhost -E -i 023_revision_lessons_updated.sql
   Safe to re-run: the column is added only when missing; existing rows get today's date.
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH(N'dbo.RevisionLessons', N'UpdatedAt') IS NULL
    ALTER TABLE dbo.RevisionLessons ADD UpdatedAt DATETIME2 NULL;
GO

UPDATE dbo.RevisionLessons SET UpdatedAt = SYSUTCDATETIME() WHERE UpdatedAt IS NULL;
GO
