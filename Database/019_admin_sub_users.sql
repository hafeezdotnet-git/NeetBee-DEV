/* ============================================================================
   NEET BEE - admin users (Admin, Staff and Sub-admin logins).
   Role: Admin (full access), Staff or Sub-admin (only the ticked features).
   Run after 018.  sqlcmd -S localhost -E -C -i 019_admin_sub_users.sql
   Safe to re-run (idempotent).
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.AdminSubUsers', N'U') IS NULL
CREATE TABLE dbo.AdminSubUsers (
    Id                 INT           IDENTITY(1,1) NOT NULL CONSTRAINT PK_AdminSubUsers PRIMARY KEY,
    UserName           NVARCHAR(64)  NOT NULL CONSTRAINT UQ_AdminSubUsers_UserName UNIQUE,
    Email              NVARCHAR(254) NULL,
    PasswordHash       NVARCHAR(256) NOT NULL,
    Role               NVARCHAR(16)  NOT NULL CONSTRAINT DF_AdminSubUsers_Role DEFAULT (N'Sub-admin'),
    CanResetPassword   BIT           NOT NULL CONSTRAINT DF_AdminSubUsers_CanReset DEFAULT (0),
    CanMessages        BIT           NOT NULL CONSTRAINT DF_AdminSubUsers_CanMessages DEFAULT (0),
    CanEmailUsers      BIT           NOT NULL CONSTRAINT DF_AdminSubUsers_CanEmail DEFAULT (0),
    IsActive           BIT           NOT NULL CONSTRAINT DF_AdminSubUsers_IsActive DEFAULT (1),
    CreatedBy          NVARCHAR(64)  NOT NULL,
    CreatedUtc         DATETIME2(7)  NOT NULL CONSTRAINT DF_AdminSubUsers_CreatedUtc DEFAULT (SYSUTCDATETIME())
);
GO

IF COL_LENGTH(N'dbo.AdminSubUsers', N'Role') IS NULL
    ALTER TABLE dbo.AdminSubUsers ADD Role NVARCHAR(16) NOT NULL CONSTRAINT DF_AdminSubUsers_Role2 DEFAULT (N'Sub-admin');
GO

IF COL_LENGTH(N'dbo.AdminSubUsers', N'Email') IS NULL
    ALTER TABLE dbo.AdminSubUsers ADD Email NVARCHAR(254) NULL;
GO
