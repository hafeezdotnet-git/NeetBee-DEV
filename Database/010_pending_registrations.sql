/* ============================================================================
   NEET BEE - sign-up with an email code.
   A sign-up waits here until its 6-digit code is confirmed; then the account is created.
   Run after 009. Safe to re-run (idempotent).
   sqlcmd -S localhost -E -i 010_pending_registrations.sql
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.PendingRegistrations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PendingRegistrations
    (
        Id           BIGINT        NOT NULL IDENTITY(1,1),
        UserName     NVARCHAR(64)  NOT NULL,
        Email        NVARCHAR(256) NOT NULL,
        PasswordHash NVARCHAR(512) NOT NULL,   -- ASP.NET PasswordHasher output. Never the plain password.
        CreatedAt    DATETIME2(7)  NOT NULL CONSTRAINT DF_PendingRegistrations_CreatedAt DEFAULT (SYSUTCDATETIME()),
        ExpiresAt    DATETIME2(7)  NOT NULL,
        CONSTRAINT PK_PendingRegistrations PRIMARY KEY CLUSTERED (Id)
    );

    CREATE UNIQUE INDEX UX_PendingRegistrations_Email ON dbo.PendingRegistrations (Email);
END;
GO
