/*
    052_sidebar_my_plans.sql
    Adds "My Plans" (Study/MyPlans: plans enrolled and payment history) to the member sidebar, in the Account group
    after Subscription. It has no rows in dbo.SidebarLinkPlans, so every member sees it (free members too).
    Safe to run more than once.
*/
SET NOCOUNT ON;

IF NOT EXISTS (SELECT 1 FROM dbo.SidebarLinks WHERE Id = N'my-plans')
BEGIN
    INSERT INTO dbo.SidebarLinks (Id, GroupName, Controller, Action, Icon, Name, Description, CssClass, SortOrder, IsEnabled)
    VALUES (N'my-plans', N'Account', N'Study', N'MyPlans', N'crown', N'My Plans', N'Plans enrolled and payments', N'nb-nav-item', 305, 1);
    PRINT 'Sidebar link my-plans added.';
END
ELSE
    PRINT 'Sidebar link my-plans already exists.';
GO
