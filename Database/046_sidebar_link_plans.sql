/* ============================================================================
   NEET BEE - which member sidebar links each payment plan shows, and the Welcome page for members
   without a paid plan. Managed in Admin > Plan Links.
   Run after 045.  sqlcmd -S localhost -E -i 046_sidebar_link_plans.sql
   Safe to re-run: the starting set of links is added only when the table is created.

   PlanCode: free (no paid plan) | starter | premium | advance | none (link hidden from every plan)
   A link with no rows at all in dbo.SidebarLinkPlans is shown to every plan, so a newly added link
   is never hidden by accident. Untick it for a plan in Admin > Plan Links to hide it.
   ========================================================================== */

USE NEET_BEE;
GO

-- The Welcome page itself, shown in the menu of members without a paid plan.
IF NOT EXISTS (SELECT 1 FROM dbo.SidebarLinks WHERE Id = 'welcome')
    INSERT INTO dbo.SidebarLinks (Id, GroupName, Controller, Action, Icon, Name, Description, CssClass, SortOrder, IsEnabled)
    VALUES ('welcome', NULL, 'Study', 'Welcome', 'sparkle', N'Welcome', N'Start here and choose a plan', 'nb-nav-item', 5, 1);
GO

IF OBJECT_ID('dbo.SidebarLinkPlans', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SidebarLinkPlans
    (
        LinkId   VARCHAR(40) NOT NULL,
        PlanCode VARCHAR(20) NOT NULL,
        CONSTRAINT PK_SidebarLinkPlans PRIMARY KEY (LinkId, PlanCode),
        CONSTRAINT CK_SidebarLinkPlans_PlanCode CHECK (PlanCode IN ('none', 'free', 'starter', 'premium', 'advance'))  -- 'none': hidden from every plan
    );

    -- Starting set (change it any time in Admin > Plan Links):
    --   No plan : Welcome, Dashboard, Features, Plans & Pricing, Settings, Help & Support
    --   Starter : the above + Courses, Notes, MCQ Practice
    --   Premium and Advance: every link except Welcome
    INSERT INTO dbo.SidebarLinkPlans (LinkId, PlanCode)
    SELECT l.Id, 'free' FROM dbo.SidebarLinks l
    WHERE l.Id IN ('welcome', 'dashboard', 'features', 'plans-pricing', 'settings', 'help-support');

    INSERT INTO dbo.SidebarLinkPlans (LinkId, PlanCode)
    SELECT l.Id, 'starter' FROM dbo.SidebarLinks l
    WHERE l.Id IN ('dashboard', 'features', 'plans-pricing', 'settings', 'help-support', 'courses', 'notes', 'mcq-practice');

    INSERT INTO dbo.SidebarLinkPlans (LinkId, PlanCode)
    SELECT l.Id, p.PlanCode FROM dbo.SidebarLinks l
    CROSS JOIN (VALUES ('premium'), ('advance')) AS p (PlanCode)
    WHERE l.Id <> 'welcome';

    -- Planner and Feedback show in the menu even before scripts 039 / 042 add their rows; keep them paid-only.
    INSERT INTO dbo.SidebarLinkPlans (LinkId, PlanCode)
    SELECT v.LinkId, p.PlanCode
    FROM (VALUES ('planner'), ('feedback')) AS v (LinkId)
    CROSS JOIN (VALUES ('premium'), ('advance')) AS p (PlanCode)
    WHERE NOT EXISTS (SELECT 1 FROM dbo.SidebarLinkPlans x WHERE x.LinkId = v.LinkId AND x.PlanCode = p.PlanCode);
END
GO

-- Text of the Welcome page (one row), edited in Admin > Plan Links.
IF OBJECT_ID('dbo.WelcomePage', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WelcomePage
    (
        Id          INT            NOT NULL CONSTRAINT PK_WelcomePage PRIMARY KEY CONSTRAINT CK_WelcomePage_One CHECK (Id = 1),
        Heading     NVARCHAR(120)  NOT NULL,
        Message     NVARCHAR(2000) NOT NULL,
        ButtonText  NVARCHAR(40)   NOT NULL,
        ModifiedBy  NVARCHAR(100)  NULL,
        ModifiedUtc DATETIME2(0)   NOT NULL CONSTRAINT DF_WelcomePage_ModifiedUtc DEFAULT SYSUTCDATETIME()
    );

    INSERT INTO dbo.WelcomePage (Id, Heading, Message, ButtonText, ModifiedBy)
    VALUES (1, N'Welcome to NEETBee!',
            N'You are on the free plan. Explore the pages in your menu, then choose a plan to unlock courses, notes, MCQ practice, mock tests, audio learning and more.',
            N'Choose a plan', N'setup');
END
GO

SELECT LinkId, PlanCode FROM dbo.SidebarLinkPlans ORDER BY LinkId, PlanCode;
SELECT * FROM dbo.WelcomePage;
GO
