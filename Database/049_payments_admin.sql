/* ============================================================================
   NEET BEE - payments recorded in Admin > Plans & Offers > Payments.
   Run after 008 and 048.  sqlcmd -S localhost -E -i 049_payments_admin.sql
   Safe to re-run.

   dbo.PaymentTransactions keeps every payment: online ones (PaymentService) and the ones an admin records for
   money received outside the site (UPI, bank transfer, cash, cheque). New columns:
     PlanCode   - the plan paid for (dbo.PaymentPlans.PlanKey)
     PaidAt     - when the money was received (an admin can record a payment some days later)
     RecordedBy - the admin who recorded it; NULL for online payments
     Notes      - admin notes
     UserPlanId - the dbo.UserPlans row the payment gave the member
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH('dbo.PaymentTransactions', 'PlanCode') IS NULL
    ALTER TABLE dbo.PaymentTransactions ADD PlanCode NVARCHAR(20) NULL;
IF COL_LENGTH('dbo.PaymentTransactions', 'PaidAt') IS NULL
    ALTER TABLE dbo.PaymentTransactions ADD PaidAt DATETIME2(7) NULL;
IF COL_LENGTH('dbo.PaymentTransactions', 'RecordedBy') IS NULL
    ALTER TABLE dbo.PaymentTransactions ADD RecordedBy NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.PaymentTransactions', 'Notes') IS NULL
    ALTER TABLE dbo.PaymentTransactions ADD Notes NVARCHAR(400) NULL;
IF COL_LENGTH('dbo.PaymentTransactions', 'UserPlanId') IS NULL
    ALTER TABLE dbo.PaymentTransactions ADD UserPlanId INT NULL;
GO

-- Payment methods: the online ones plus money received outside the site.
IF OBJECT_ID('dbo.CK_PaymentTransactions_Method', 'C') IS NOT NULL
    ALTER TABLE dbo.PaymentTransactions DROP CONSTRAINT CK_PaymentTransactions_Method;
GO
ALTER TABLE dbo.PaymentTransactions WITH CHECK ADD CONSTRAINT CK_PaymentTransactions_Method
    CHECK (Method IN ('netbanking', 'upi', 'card', 'banktransfer', 'cash', 'cheque', 'other'));
GO

-- Older rows: the money arrived when the payment completed.
UPDATE dbo.PaymentTransactions SET PaidAt = COALESCE(CompletedAt, CreatedAt) WHERE PaidAt IS NULL AND Status = 'success';
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PaymentTransactions_Status_PaidAt' AND object_id = OBJECT_ID(N'dbo.PaymentTransactions'))
    CREATE INDEX IX_PaymentTransactions_Status_PaidAt ON dbo.PaymentTransactions (Status, PaidAt DESC) INCLUDE (UserId, Amount, PlanCode);
GO

SELECT TOP (20) Id, UserId, PlanCode, Amount, Method, Status, PaidAt, RecordedBy FROM dbo.PaymentTransactions ORDER BY Id DESC;
GO
