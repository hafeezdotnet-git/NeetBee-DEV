/* ============================================================================
   NEET BEE - SMTP settings for outgoing email (Admin > Email Provider).
   The NotificationService reads this row for every email, so changes apply
   within about a minute without a restart.
   Safe to re-run: the table and the row are created only when missing.
   The password is stored as plain text in this table. An empty password means
   the NotificationService uses Email:Password from user secrets or environment.
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.EmailSettings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EmailSettings (
        Id           INT             NOT NULL CONSTRAINT PK_EmailSettings PRIMARY KEY CONSTRAINT CK_EmailSettings_Single CHECK (Id = 1),
        Host         NVARCHAR(200)   NOT NULL,
        Port         INT             NOT NULL CONSTRAINT DF_EmailSettings_Port DEFAULT (587),
        UseSsl       BIT             NOT NULL CONSTRAINT DF_EmailSettings_UseSsl DEFAULT (1),
        UserName     NVARCHAR(256)   NOT NULL,
        [Password]   NVARCHAR(256)   NOT NULL CONSTRAINT DF_EmailSettings_Password DEFAULT (N''),
        FromAddress  NVARCHAR(256)   NOT NULL,
        FromName     NVARCHAR(200)   NOT NULL,
        ModifiedBy   NVARCHAR(256)   NULL,
        ModifiedUtc  DATETIME2(0)    NOT NULL CONSTRAINT DF_EmailSettings_ModifiedUtc DEFAULT (SYSUTCDATETIME())
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.EmailSettings WHERE Id = 1)
    INSERT INTO dbo.EmailSettings (Id, Host, Port, UseSsl, UserName, [Password], FromAddress, FromName, ModifiedBy)
    VALUES (1, N'smtp.gmail.com', 587, 1, N'helpdesk@neetbee.com', N'', N'helpdesk@neetbee.com', N'NEET BEE', N'system');
GO
