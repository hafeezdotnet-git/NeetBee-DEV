/* ============================================================================
   NEET BEE - payment plans can be added and removed in Admin > Payment Plans.
   Run after 046.  sqlcmd -S localhost -E -i 048_payment_plans_add_remove.sql
   Safe to re-run.

   Plan codes used to be limited to starter / premium / advance by CHECK constraints. Now any plan in
   dbo.PaymentPlans can be bought (dbo.UserPlans) and given its own menu links (dbo.SidebarLinkPlans).
   The web app checks the codes instead.
   ========================================================================== */

--USE NEET_BEE;
--GO

IF OBJECT_ID('dbo.CK_UserPlans_PlanCode', 'C') IS NOT NULL
    ALTER TABLE dbo.UserPlans DROP CONSTRAINT CK_UserPlans_PlanCode;
GO

IF OBJECT_ID('dbo.CK_SidebarLinkPlans_PlanCode', 'C') IS NOT NULL
    ALTER TABLE dbo.SidebarLinkPlans DROP CONSTRAINT CK_SidebarLinkPlans_PlanCode;
GO

-- Plans are shown and ranked by SortOrder (higher = more features); make sure the built-in plans keep their order.
UPDATE dbo.PaymentPlans SET SortOrder = 10 WHERE PlanKey = N'starter' AND SortOrder = 0;
UPDATE dbo.PaymentPlans SET SortOrder = 20 WHERE PlanKey = N'premium' AND SortOrder = 0;
UPDATE dbo.PaymentPlans SET SortOrder = 30 WHERE PlanKey = N'advance' AND SortOrder = 0;
GO

SELECT PlanKey, Name, PriceRupees, SortOrder FROM dbo.PaymentPlans ORDER BY SortOrder, PlanKey;
GO
