/* ============================================================================
   NEET BEE - forgot password (email code).
   Adds a Purpose column so a password-reset code cannot be used to sign in,
   and a sign-in code cannot be used to reset a password.
   Existing rows become 'SignIn'. Run after 008.
   sqlcmd -S localhost -E -i 009_password_reset_otp.sql
   Safe to re-run (idempotent).
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH(N'dbo.EmailOtpCodes', N'Purpose') IS NULL
BEGIN
    ALTER TABLE dbo.EmailOtpCodes
        ADD Purpose VARCHAR(16) NOT NULL
            CONSTRAINT DF_EmailOtpCodes_Purpose DEFAULT ('SignIn');
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EmailOtpCodes_Email_Purpose_CreatedAt'
               AND object_id = OBJECT_ID(N'dbo.EmailOtpCodes'))
BEGIN
    CREATE INDEX IX_EmailOtpCodes_Email_Purpose_CreatedAt ON dbo.EmailOtpCodes (Email, Purpose, CreatedAt);
END;
GO
