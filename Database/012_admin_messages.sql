/* ============================================================================
   NEET BEE - admin messages.
   Stores every message the admin sends (one batch per send, one recipient row per user).
   Run after 011.  sqlcmd -S localhost -E -i 012_admin_messages.sql
   Safe to re-run (idempotent).
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.AdminMessageBatches', N'U') IS NULL
CREATE TABLE dbo.AdminMessageBatches (
    Id              BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AdminMessageBatches PRIMARY KEY,
    Audience        VARCHAR(16)   NOT NULL CONSTRAINT CK_AdminMessageBatches_Audience CHECK (Audience IN ('Single', 'Multiple', 'All')),
    Subject         NVARCHAR(150) NOT NULL,
    Body            NVARCHAR(MAX) NOT NULL,
    SentBy          NVARCHAR(64)  NOT NULL,
    RecipientCount  INT           NOT NULL,
    CreatedUtc      DATETIME2(7)  NOT NULL CONSTRAINT DF_AdminMessageBatches_CreatedUtc DEFAULT (SYSUTCDATETIME())
);
GO

IF OBJECT_ID(N'dbo.AdminMessageRecipients', N'U') IS NULL
CREATE TABLE dbo.AdminMessageRecipients (
    Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AdminMessageRecipients PRIMARY KEY,
    BatchId     BIGINT        NOT NULL CONSTRAINT FK_AdminMessageRecipients_Batch REFERENCES dbo.AdminMessageBatches (Id),
    UserId      INT           NOT NULL,
    UserName    NVARCHAR(64)  NOT NULL,
    Email       NVARCHAR(256) NOT NULL,
    CreatedUtc  DATETIME2(7)  NOT NULL CONSTRAINT DF_AdminMessageRecipients_CreatedUtc DEFAULT (SYSUTCDATETIME())
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AdminMessageRecipients_Batch' AND object_id = OBJECT_ID(N'dbo.AdminMessageRecipients'))
    CREATE INDEX IX_AdminMessageRecipients_Batch ON dbo.AdminMessageRecipients (BatchId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AdminMessageRecipients_User' AND object_id = OBJECT_ID(N'dbo.AdminMessageRecipients'))
    CREATE INDEX IX_AdminMessageRecipients_User ON dbo.AdminMessageRecipients (UserId);
GO
