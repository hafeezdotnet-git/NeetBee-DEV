/*
    051_checkout_terms.sql
    Terms and Conditions shown on the member Checkout page, edited in Admin > Terms & Conditions.
    Every save adds a new version; the newest version is the one members see. Old versions are kept as history.
    Safe to run more than once.
*/
SET NOCOUNT ON;

IF OBJECT_ID('dbo.CheckoutTerms', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CheckoutTerms
    (
        Version     INT            NOT NULL CONSTRAINT PK_CheckoutTerms PRIMARY KEY,
        Terms       NVARCHAR(MAX)  NOT NULL,           -- one term per line
        ChangeNote  NVARCHAR(300)  NOT NULL CONSTRAINT DF_CheckoutTerms_ChangeNote DEFAULT (N''),
        CreatedBy   NVARCHAR(100)  NOT NULL,
        CreatedUtc  DATETIME2(0)   NOT NULL CONSTRAINT DF_CheckoutTerms_CreatedUtc DEFAULT (SYSUTCDATETIME())
    );
    PRINT 'dbo.CheckoutTerms created.';
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.CheckoutTerms)
BEGIN
    INSERT INTO dbo.CheckoutTerms (Version, Terms, ChangeNote, CreatedBy)
    VALUES (1,
        N'Your plan gives access to NEET BEE content until the NEET 2027 exam.' + NCHAR(10) +
        N'Payments are made in Indian Rupees (INR). Prices shown include applicable taxes.' + NCHAR(10) +
        N'Access is tied to your account. Sharing your login details is not permitted.' + NCHAR(10) +
        N'Refunds, cancellations and plan upgrades follow our refund policy.' + NCHAR(10) +
        N'Content is for your personal study only and may not be copied or redistributed.',
        N'First version (the terms the Checkout page showed before).', N'system');
    PRINT 'Version 1 of the checkout terms added.';
END
GO
