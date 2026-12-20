/*
    050_payment_plans_active.sql
    Adds an on/off switch to payment plans (Admin > Payment Plans).
    An inactive plan is hidden from the member Plans and Pricing, Welcome and Checkout pages.
    Members who already have the plan keep it until it ends. Safe to run more than once.
*/
SET NOCOUNT ON;

IF COL_LENGTH('dbo.PaymentPlans', 'IsActive') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentPlans
        ADD IsActive BIT NOT NULL CONSTRAINT DF_PaymentPlans_IsActive DEFAULT (1);
    PRINT 'dbo.PaymentPlans.IsActive added (all existing plans are active).';
END
ELSE
    PRINT 'dbo.PaymentPlans.IsActive already exists.';
GO
