/* ============================================================================
   NEET BEE - email templates for the admin "Manage Message Templates" grid.
   Run after 015.  sqlcmd -S localhost -E -i 016_email_templates.sql
   Safe to re-run (idempotent).
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.EmailTemplates', N'U') IS NULL
CREATE TABLE dbo.EmailTemplates (
    Id           INT           IDENTITY(1,1) NOT NULL CONSTRAINT PK_EmailTemplates PRIMARY KEY,
    Name         NVARCHAR(100) NOT NULL CONSTRAINT UQ_EmailTemplates_Name UNIQUE,
    Subject      NVARCHAR(200) NOT NULL,
    HtmlContent  NVARCHAR(MAX) NOT NULL,
    CreatedBy    NVARCHAR(64)  NOT NULL,
    CreatedUtc   DATETIME2(7)  NOT NULL CONSTRAINT DF_EmailTemplates_CreatedUtc DEFAULT (SYSUTCDATETIME()),
    ModifiedBy   NVARCHAR(64)  NULL,
    ModifiedUtc  DATETIME2(7)  NULL
);
GO
