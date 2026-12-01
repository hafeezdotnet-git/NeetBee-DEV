/* ============================================================================
   NEET BEE - WhatsApp messages (received and sent) for the admin WhatsApp inbox.
   Run after 026.  sqlcmd -S localhost -E -i 027_whatsapp_messages.sql
   Safe to re-run: the table is created only when missing.
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.WhatsAppMessages', N'U') IS NULL
CREATE TABLE dbo.WhatsAppMessages (
    Id          BIGINT         IDENTITY(1,1) NOT NULL CONSTRAINT PK_WhatsAppMessages PRIMARY KEY,
    WaId        VARCHAR(32)    NOT NULL,            -- phone number, digits only, with country code
    Direction   VARCHAR(3)     NOT NULL,            -- 'in' (received) or 'out' (sent)
    Body        NVARCHAR(MAX)  NOT NULL,
    MessageId   VARCHAR(100)   NULL,                -- WhatsApp message id
    Status      VARCHAR(20)    NULL,                -- sent, delivered, read, failed
    SentBy      NVARCHAR(100)  NULL,                -- admin who sent it (outgoing only)
    CreatedAt   DATETIME2(7)   NOT NULL CONSTRAINT DF_WhatsAppMessages_CreatedAt DEFAULT (SYSUTCDATETIME())
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WhatsAppMessages_MessageId' AND object_id = OBJECT_ID(N'dbo.WhatsAppMessages'))
    CREATE INDEX IX_WhatsAppMessages_MessageId ON dbo.WhatsAppMessages (MessageId) WHERE MessageId IS NOT NULL;
GO
