/* ============================================================================
   NEET BEE - profile details required before members use the app.
   Adds first name, last name, gender, address, city, state and PIN code to dbo.Users.
   Safe to re-run: a column is added only when it is missing.
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH(N'dbo.Users', N'FirstName') IS NULL ALTER TABLE dbo.Users ADD FirstName NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.Users', N'LastName') IS NULL ALTER TABLE dbo.Users ADD LastName NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.Users', N'Gender') IS NULL ALTER TABLE dbo.Users ADD Gender NVARCHAR(20) NULL;
IF COL_LENGTH(N'dbo.Users', N'Address') IS NULL ALTER TABLE dbo.Users ADD Address NVARCHAR(300) NULL;
IF COL_LENGTH(N'dbo.Users', N'City') IS NULL ALTER TABLE dbo.Users ADD City NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.Users', N'State') IS NULL ALTER TABLE dbo.Users ADD State NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.Users', N'Pin') IS NULL ALTER TABLE dbo.Users ADD Pin NVARCHAR(10) NULL;
GO
