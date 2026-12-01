/* ============================================================================
   NEET BEE - complete notes shown on the Notes page, and the Notes link in the student sidebar.
   Run after 023.  sqlcmd -S localhost -E -i 024_study_notes.sql
   Safe to re-run: the table is created once, each sample row and the sidebar link are added only when missing.
   The sample Content is dummy text; replace it with the real notes.
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.StudyNotes', N'U') IS NULL
CREATE TABLE dbo.StudyNotes (
    Id          INT            IDENTITY(1,1) NOT NULL CONSTRAINT PK_StudyNotes PRIMARY KEY,
    Year        INT            NOT NULL,
    Subject     NVARCHAR(40)   NOT NULL,
    Lesson      NVARCHAR(120)  NOT NULL,
    Content     NVARCHAR(MAX)  NOT NULL,
    SortOrder   INT            NOT NULL CONSTRAINT DF_StudyNotes_SortOrder DEFAULT (10),
    IsEnabled   BIT            NOT NULL CONSTRAINT DF_StudyNotes_IsEnabled DEFAULT (1),
    UpdatedAt   DATETIME2      NULL
);
GO

IF NOT EXISTS (SELECT 1 FROM dbo.StudyNotes WHERE Year = 2024 AND Subject = N'Biology')
    INSERT INTO dbo.StudyNotes (Year, Subject, Lesson, Content, SortOrder, UpdatedAt)
    VALUES (2024, N'Biology', N'Sample Notes: Life Processes',
N'Complete notes for Life Processes. This is dummy text. Replace it with the real notes for this lesson.
Nutrition, respiration, transportation and excretion are explained step by step in full detail.',
    10, SYSUTCDATETIME());

IF NOT EXISTS (SELECT 1 FROM dbo.StudyNotes WHERE Year = 2024 AND Subject = N'Chemistry')
    INSERT INTO dbo.StudyNotes (Year, Subject, Lesson, Content, SortOrder, UpdatedAt)
    VALUES (2024, N'Chemistry', N'Sample Notes: Some Basic Concepts of Chemistry',
N'Complete notes for Some Basic Concepts of Chemistry. This is dummy text. Replace it with the real notes for this lesson.
Atoms, molecules, the mole concept and stoichiometry are explained step by step in full detail.',
    10, SYSUTCDATETIME());

IF NOT EXISTS (SELECT 1 FROM dbo.StudyNotes WHERE Year = 2024 AND Subject = N'Physics')
    INSERT INTO dbo.StudyNotes (Year, Subject, Lesson, Content, SortOrder, UpdatedAt)
    VALUES (2024, N'Physics', N'Sample Notes: Units and Measurement',
N'Complete notes for Units and Measurement. This is dummy text. Replace it with the real notes for this lesson.
SI units, significant figures and dimensional analysis are explained step by step in full detail.',
    10, SYSUTCDATETIME());
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SidebarLinks WHERE Id = N'notes')
    INSERT INTO dbo.SidebarLinks (Id, GroupName, Controller, Action, Icon, Name, Description, CssClass, SortOrder)
    VALUES (N'notes', N'Learning', N'Study', N'Notes', N'book', N'Notes', N'Complete notes lesson wise', N'nb-nav-item', 36);
GO
