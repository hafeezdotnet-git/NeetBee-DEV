/* ============================================================================
   NEET BEE - member sidebar: adds Planner (with a NEW badge) and arranges the main member menu:
   Dashboard, Practice Tests, Question Bank, Audio Lessons, Planner, My Tests, Saved Items,
   Performance, Achievements, Subscription and Settings.
   Run after 038.  sqlcmd -S localhost -E -i 039_sidebar_planner.sql
   Safe to re-run. No link is deleted or disabled: the other existing links move to a "Resources" group.
   The NEW badge is the CSS class "nb-nav-new"; remove it later from Admin > Manage User Links.
   ========================================================================== */

USE NEET_BEE;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SidebarLinks WHERE Id = N'planner')
    INSERT INTO dbo.SidebarLinks (Id, GroupName, Controller, Action, Icon, Name, Description, CssClass, SortOrder, IsEnabled)
    VALUES (N'planner', N'Study', N'Planner', N'Index', N'calendar', N'Planner', N'Your personal NEET study plan', N'nb-nav-item nb-nav-new', 50, 1);
GO

UPDATE l SET GroupName = s.GroupName, Name = s.Name, Description = s.Description, SortOrder = s.SortOrder
FROM dbo.SidebarLinks l
JOIN (VALUES
    (N'dashboard',            NULL,           N'Dashboard',            N'Your progress at a glance',        10),
    (N'mock-tests',           N'Study',       N'Practice Tests',       N'Full-length NEET pattern tests',   20),
    (N'questions-answers',    N'Study',       N'Question Bank',        N'Questions with answers',           30),
    (N'audio-learning',       N'Study',       N'Audio Lessons',        N'Listen to lessons on the go',      40),
    (N'planner',              N'Study',       N'Planner',              N'Your personal NEET study plan',    50),
    (N'performance-test',     N'Study',       N'My Tests',             N'Your test marks by subject',       60),
    (N'saved-questions',      N'My Progress', N'Saved Items',          N'Questions you bookmarked',         70),
    (N'performance',          N'My Progress', N'Performance',          N'Scores and weak areas',            80),
    (N'achievements',         N'My Progress', N'Achievements',         N'Badges and milestones',            90),
    (N'features',             N'Resources',   N'Features',             N'See everything NEETBee offers',   200),
    (N'courses',              N'Resources',   N'Courses',              N'Subject-wise lessons',            210),
    (N'revision-notes',       N'Resources',   N'Revision Notes',       N'Review notes lesson wise',        220),
    (N'notes',                N'Resources',   N'Notes',                N'Complete notes lesson wise',      230),
    (N'previous-year-papers', N'Resources',   N'Previous Year Papers', N'Practise past NEET papers',       240),
    (N'mcq-practice',         N'Resources',   N'MCQ Practice',         N'Quick topic-wise questions',      250),
    (N'voice-qa',             N'Resources',   N'Voice Q&A',            N'Questions read aloud to you',     260),
    (N'plans-pricing',        N'Account',     N'Subscription',         N'Your plan and upgrades',          300),
    (N'settings',             N'Account',     N'Settings',             N'Profile and preferences',         310),
    (N'help-support',         N'Account',     N'Help & Support',       N'FAQs and contact us',             320),
    (N'helpdesk',             N'Account',     N'Helpdesk',             N'Raise and track support tickets', 330)
) AS s (Id, GroupName, Name, Description, SortOrder) ON s.Id = l.Id;
GO
