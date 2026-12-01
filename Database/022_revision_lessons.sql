/* ============================================================================
   NEET BEE - revision lessons shown on the Revision Notes page.
   Columns: Year, Subject, Lesson, Content.
   Run after 021.  sqlcmd -S localhost -E -i 022_revision_lessons.sql
   Safe to re-run: the table is created once and each sample row is added only when missing.
   The sample Content is dummy text; replace it with the real notes.
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.RevisionLessons', N'U') IS NULL
CREATE TABLE dbo.RevisionLessons (
    Id          INT            IDENTITY(1,1) NOT NULL CONSTRAINT PK_RevisionLessons PRIMARY KEY,
    Year        INT            NOT NULL,
    Subject     NVARCHAR(40)   NOT NULL,
    Lesson      NVARCHAR(120)  NOT NULL,
    Content     NVARCHAR(MAX)  NOT NULL,
    SortOrder   INT            NOT NULL CONSTRAINT DF_RevisionLessons_SortOrder DEFAULT (10),
    IsEnabled   BIT            NOT NULL CONSTRAINT DF_RevisionLessons_IsEnabled DEFAULT (1)
);
GO

IF NOT EXISTS (SELECT 1 FROM dbo.RevisionLessons WHERE Year = 2024 AND Subject = N'Biology')
    INSERT INTO dbo.RevisionLessons (Year, Subject, Lesson, Content, SortOrder)
    VALUES (2024, N'Biology', N'Sample Lesson: Life Processes',
N'Life processes are the basic functions that keep a living organism alive.
This is dummy text for the Biology revision notes. Replace it with the real notes for this lesson.
Key points: nutrition, respiration, transportation and excretion are covered in this lesson.',
    10);

IF NOT EXISTS (SELECT 1 FROM dbo.RevisionLessons WHERE Year = 2024 AND Subject = N'Chemistry')
    INSERT INTO dbo.RevisionLessons (Year, Subject, Lesson, Content, SortOrder)
    VALUES (2024, N'Chemistry', N'Sample Lesson: Some Basic Concepts of Chemistry',
N'Chemistry deals with the composition, structure and properties of matter.
This is dummy text for the Chemistry revision notes. Replace it with the real notes for this lesson.
Key points: atoms, molecules, mole concept and stoichiometry are covered in this lesson.',
    10);

IF NOT EXISTS (SELECT 1 FROM dbo.RevisionLessons WHERE Year = 2024 AND Subject = N'Physics')
    INSERT INTO dbo.RevisionLessons (Year, Subject, Lesson, Content, SortOrder)
    VALUES (2024, N'Physics', N'Sample Lesson: Units and Measurement',
N'Physics is based on measurement of physical quantities.
This is dummy text for the Physics revision notes. Replace it with the real notes for this lesson.
Key points: SI units, significant figures and dimensional analysis are covered in this lesson.',
    10);
GO
