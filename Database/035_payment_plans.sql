/* ============================================================================
   NEET BEE - Payment plans, edited from Admin > Payment Plans.
   Feeds the member Plans and Pricing page and the Checkout page.
   Prices are whole rupees. Features are stored one per line.
   Upgrade price is computed: UpgradeToKey price minus this plan's price.
   Safe to re-run. Seeds the three plans the site already shows.
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID('dbo.PaymentPlans', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PaymentPlans
    (
        PlanKey         NVARCHAR(20)   NOT NULL CONSTRAINT PK_PaymentPlans PRIMARY KEY,
        Name            NVARCHAR(40)   NOT NULL,
        Subtitle        NVARCHAR(120)  NOT NULL CONSTRAINT DF_PaymentPlans_Subtitle DEFAULT (N''),
        OldPriceRupees  INT            NOT NULL,
        PriceRupees     INT            NOT NULL,
        IsFeatured      BIT            NOT NULL CONSTRAINT DF_PaymentPlans_IsFeatured DEFAULT (0),
        Features        NVARCHAR(MAX)  NOT NULL CONSTRAINT DF_PaymentPlans_Features DEFAULT (N''),
        UpgradeToKey    NVARCHAR(20)   NULL,
        SortOrder       INT            NOT NULL CONSTRAINT DF_PaymentPlans_SortOrder DEFAULT (0),
        ModifiedBy      NVARCHAR(100)  NULL,
        ModifiedUtc     DATETIME2      NULL,
        CONSTRAINT CK_PaymentPlans_Prices CHECK (PriceRupees >= 0 AND OldPriceRupees >= PriceRupees)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.PaymentPlans WHERE PlanKey = N'starter')
    INSERT INTO dbo.PaymentPlans (PlanKey, Name, Subtitle, OldPriceRupees, PriceRupees, IsFeatured, Features, UpgradeToKey, SortOrder, ModifiedBy)
    VALUES (N'starter', N'Starter', N'Limited access', 99, 49, 0,
            N'Last 3 years of MCQs' + CHAR(10) + N'Sample chapters' + CHAR(10) + N'Audio for selected Q&A' + CHAR(10) + N'AI bot: 10 queries a day',
            N'premium', 1, N'migration 035');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.PaymentPlans WHERE PlanKey = N'premium')
    INSERT INTO dbo.PaymentPlans (PlanKey, Name, Subtitle, OldPriceRupees, PriceRupees, IsFeatured, Features, UpgradeToKey, SortOrder, ModifiedBy)
    VALUES (N'premium', N'Premium', N'Complete preparation', 499, 299, 1,
            N'All 10 years of MCQs' + CHAR(10) + N'Full subject-wise text' + CHAR(10) + N'Audio for all Q&A' + CHAR(10) + N'AI bot: 100 queries a day',
            N'advance', 2, N'migration 035');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.PaymentPlans WHERE PlanKey = N'advance')
    INSERT INTO dbo.PaymentPlans (PlanKey, Name, Subtitle, OldPriceRupees, PriceRupees, IsFeatured, Features, UpgradeToKey, SortOrder, ModifiedBy)
    VALUES (N'advance', N'Advance', N'Everything, unlimited', 999, 499, 0,
            N'Everything in Premium' + CHAR(10) + N'Unlimited AI doubt solving' + CHAR(10) + N'Mock tests and analytics' + CHAR(10) + N'Offline downloads, priority support',
            NULL, 3, N'migration 035');
GO
