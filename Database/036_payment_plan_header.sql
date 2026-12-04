/* ============================================================================
   NEET BEE - Card header text for Admin > Payment Plans.
   Run after 035_payment_plans.sql. Safe to re-run.
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH('dbo.PaymentPlans', 'HeaderText') IS NULL
    ALTER TABLE dbo.PaymentPlans ADD HeaderText NVARCHAR(120) NOT NULL CONSTRAINT DF_PaymentPlans_HeaderText DEFAULT (N'');
GO

UPDATE dbo.PaymentPlans SET HeaderText = N'Basic access to get started' WHERE PlanKey = N'starter' AND HeaderText = N'';
UPDATE dbo.PaymentPlans SET HeaderText = N'Complete preparation package' WHERE PlanKey = N'premium' AND HeaderText = N'';
UPDATE dbo.PaymentPlans SET HeaderText = N'Unlimited access & advanced tools' WHERE PlanKey = N'advance' AND HeaderText = N'';
GO
