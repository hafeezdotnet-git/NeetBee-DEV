/* ============================================================================
   NEET BEE - files attached to admin messages (Admin > Messages > Compose).
   Run after 012.  sqlcmd -S localhost -E -i 015_admin_message_attachments.sql
   Safe to re-run. Files are stored in App_Data/message-attachments.
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.AdminMessageAttachments', N'U') IS NULL
CREATE TABLE dbo.AdminMessageAttachments (
    Id          BIGINT         IDENTITY(1,1) NOT NULL CONSTRAINT PK_AdminMessageAttachments PRIMARY KEY,
    BatchId     BIGINT         NOT NULL CONSTRAINT FK_AdminMessageAttachments_Batch
                    REFERENCES dbo.AdminMessageBatches (Id) ON DELETE CASCADE,
    FileName    NVARCHAR(260)  NOT NULL,
    StoredName  VARCHAR(80)    NOT NULL,
    ContentType VARCHAR(100)   NOT NULL,
    SizeBytes   BIGINT         NOT NULL,
    CreatedUtc  DATETIME2      NOT NULL CONSTRAINT DF_AdminMessageAttachments_CreatedUtc DEFAULT (SYSUTCDATETIME())
);
GO
