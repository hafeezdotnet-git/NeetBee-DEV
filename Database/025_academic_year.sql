/* ============================================================================
   NEET BEE - academic year (I year / II year) for revision lessons and complete notes.
   Run after 024.  sqlcmd -S localhost -E -i 025_academic_year.sql
   Safe to re-run: the column is added only when missing; existing rows are set to I year.
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH(N'dbo.RevisionLessons', N'AcademicYear') IS NULL
    ALTER TABLE dbo.RevisionLessons ADD AcademicYear NVARCHAR(10) NOT NULL CONSTRAINT DF_RevisionLessons_AcademicYear DEFAULT (N'I');
GO

IF COL_LENGTH(N'dbo.StudyNotes', N'AcademicYear') IS NULL
    ALTER TABLE dbo.StudyNotes ADD AcademicYear NVARCHAR(10) NOT NULL CONSTRAINT DF_StudyNotes_AcademicYear DEFAULT (N'I');
GO
