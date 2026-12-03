/* ============================================================================
   NEET BEE - Enabled switch for the Email Provider and WhatsApp Provider pages.
   Run after 028 (EmailSettings) and 029 (MessagingSettings).
   Existing rows stay enabled, so sending keeps working after this runs.
   When a provider is off, no email or SMS/WhatsApp message is sent.
   Safe to re-run.
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH('dbo.EmailSettings', 'IsEnabled') IS NULL
    ALTER TABLE dbo.EmailSettings ADD IsEnabled BIT NOT NULL CONSTRAINT DF_EmailSettings_IsEnabled DEFAULT (1);
GO

IF COL_LENGTH('dbo.MessagingSettings', 'IsEnabled') IS NULL
    ALTER TABLE dbo.MessagingSettings ADD IsEnabled BIT NOT NULL CONSTRAINT DF_MessagingSettings_IsEnabled DEFAULT (1);
GO
