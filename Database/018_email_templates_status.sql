/* ============================================================================
   NEET BEE - active flag for email templates. Run after 017.
   Safe to re-run (idempotent). Existing templates are set to Active.
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH(N'dbo.EmailTemplates', N'IsActive') IS NULL
    ALTER TABLE dbo.EmailTemplates
        ADD IsActive BIT NOT NULL CONSTRAINT DF_EmailTemplates_IsActive DEFAULT (1);
GO
