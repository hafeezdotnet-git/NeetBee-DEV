/* ============================================================================
   NEET BEE - student sidebar links, managed from Admin > Manage User Links.
   Run after 012.  sqlcmd -S localhost -E -i 013_sidebar_links.sql
   Safe to re-run: missing default links are added back, existing rows are kept.
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.SidebarLinks', N'U') IS NULL
CREATE TABLE dbo.SidebarLinks (
    Id           VARCHAR(40)   NOT NULL CONSTRAINT PK_SidebarLinks PRIMARY KEY,
    GroupName    NVARCHAR(40)  NULL,
    Controller   VARCHAR(40)   NOT NULL,
    Action       VARCHAR(40)   NOT NULL,
    Icon         VARCHAR(40)   NOT NULL,
    Name         NVARCHAR(60)  NOT NULL,
    Description  NVARCHAR(120) NOT NULL,
    CssClass     VARCHAR(60)   NOT NULL CONSTRAINT DF_SidebarLinks_CssClass DEFAULT ('nb-nav-item'),
    SortOrder    INT           NOT NULL
);
GO

MERGE dbo.SidebarLinks AS target
USING (VALUES
    (N'dashboard', NULL, N'Dashboard', N'Index', N'dashboard', N'Dashboard', N'Your progress at a glance', 10),
    (N'features', N'Learning', N'Study', N'Features', N'book', N'Features', N'See everything NEETBee offers', 20),
    (N'courses', N'Learning', N'Study', N'Courses', N'book', N'Courses', N'Subject-wise lessons', 30),
    (N'previous-year-papers', N'Learning', N'Study', N'PreviousYearPapers', N'file', N'Previous Year Papers', N'Practise past NEET papers', 40),
    (N'mcq-practice', N'Learning', N'Study', N'McqPractice', N'target', N'MCQ Practice', N'Quick topic-wise questions', 50),
    (N'mock-tests', N'Learning', N'Study', N'MockTests', N'clipboard', N'Mock Tests', N'Full-length timed exams', 60),
    (N'performance-test', N'Learning', N'Study', N'PerformanceTest', N'trophy', N'Performance Test', N'Marks by subject and total', 70),
    (N'audio-learning', N'Learning', N'Study', N'AudioLearning', N'headphones', N'Audio Learning', N'Listen to lessons on the go', 80),
    (N'questions-answers', N'Learning', N'Study', N'QuestionBank', N'file', N'Questions & Answers', N'Browse questions with answers', 90),
    (N'voice-qa', N'Learning', N'Study', N'VoiceQa', N'headphones', N'Voice Q&A', N'Questions read aloud to you', 100),
    (N'performance', N'My Progress', N'Study', N'Performance', N'chart', N'Performance', N'Scores and weak areas', 110),
    (N'saved-questions', N'My Progress', N'Study', N'SavedQuestions', N'bookmark', N'Saved Questions', N'Questions you bookmarked', 120),
    (N'achievements', N'My Progress', N'Study', N'Achievements', N'trophy', N'Achievements', N'Badges and milestones', 130),
    (N'plans-pricing', N'Account', N'Study', N'Pricing', N'crown', N'Plans & Pricing', N'Upgrade your plan', 140),
    (N'settings', N'Account', N'Study', N'Settings', N'settings', N'Settings', N'Profile and preferences', 150),
    (N'help-support', N'Account', N'Study', N'HelpSupport', N'help', N'Help & Support', N'FAQs and contact us', 160),
    (N'helpdesk', N'Account', N'HelpDesk', N'Tickets', N'headset', N'Helpdesk', N'Raise and track support tickets', 170)
) AS source (Id, GroupName, Controller, Action, Icon, Name, Description, SortOrder)
ON target.Id = source.Id
WHEN NOT MATCHED THEN
    INSERT (Id, GroupName, Controller, Action, Icon, Name, Description, SortOrder)
    VALUES (source.Id, source.GroupName, source.Controller, source.Action, source.Icon, source.Name, source.Description, source.SortOrder);
GO
