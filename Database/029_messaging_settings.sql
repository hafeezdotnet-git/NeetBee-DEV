/* ============================================================================
   NEET BEE - SMS and WhatsApp provider settings (Admin > WhatsApp Provider).
   The NotificationService reads this row for every message, so changes apply
   within about a minute without a restart.
   Provider: 'Stub' (nothing is sent) or 'Twilio'.
   Safe to re-run: the table and the row are created only when missing.
   An empty Auth token means the NotificationService uses Messaging:AuthToken
   from user secrets or environment.
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.MessagingSettings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MessagingSettings (
        Id            INT             NOT NULL CONSTRAINT PK_MessagingSettings PRIMARY KEY CONSTRAINT CK_MessagingSettings_Single CHECK (Id = 1),
        Provider      NVARCHAR(20)    NOT NULL CONSTRAINT DF_MessagingSettings_Provider DEFAULT (N'Stub'),
        AccountSid    NVARCHAR(100)   NOT NULL CONSTRAINT DF_MessagingSettings_Sid DEFAULT (N''),
        AuthToken     NVARCHAR(100)   NOT NULL CONSTRAINT DF_MessagingSettings_Token DEFAULT (N''),
        SmsFrom       NVARCHAR(20)    NOT NULL CONSTRAINT DF_MessagingSettings_SmsFrom DEFAULT (N''),
        WhatsAppFrom  NVARCHAR(20)    NOT NULL CONSTRAINT DF_MessagingSettings_WaFrom DEFAULT (N''),
        BaseUrl       NVARCHAR(200)   NOT NULL CONSTRAINT DF_MessagingSettings_BaseUrl DEFAULT (N'https://api.twilio.com/'),
        ModifiedBy    NVARCHAR(256)   NULL,
        ModifiedUtc   DATETIME2(0)    NOT NULL CONSTRAINT DF_MessagingSettings_ModifiedUtc DEFAULT (SYSUTCDATETIME())
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.MessagingSettings WHERE Id = 1)
    INSERT INTO dbo.MessagingSettings (Id, Provider, ModifiedBy)
    VALUES (1, N'Stub', N'system');
GO
