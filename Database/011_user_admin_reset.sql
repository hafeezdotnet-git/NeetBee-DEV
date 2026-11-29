/* ============================================================================
   NEET BEE - admin password reset and forced password change.
   Adds a mobile number (for admin search) and a flag that forces the user to
   change the password at next sign-in. Run after 010.
   sqlcmd -S localhost -E -i 011_user_admin_reset.sql
   Safe to re-run (idempotent).
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH(N'dbo.Users', N'MobileNumber') IS NULL
BEGIN
    ALTER TABLE dbo.Users ADD MobileNumber NVARCHAR(20) NULL;
END;
GO

IF COL_LENGTH(N'dbo.Users', N'MustChangePassword') IS NULL
BEGIN
    ALTER TABLE dbo.Users
        ADD MustChangePassword BIT NOT NULL
            CONSTRAINT DF_Users_MustChangePassword DEFAULT (0);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Users_MobileNumber' AND object_id = OBJECT_ID(N'dbo.Users'))
BEGIN
    CREATE INDEX IX_Users_MobileNumber ON dbo.Users (MobileNumber) WHERE MobileNumber IS NOT NULL;
END;
GO
