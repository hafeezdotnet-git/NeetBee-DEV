/* ============================================================================
   NEET BEE - member sidebar: show Previous Year Papers, MCQ Practice and Voice Q&A under the "Study" heading,
   after Practice Tests, Question Bank, Audio Lessons, Planner and My Tests.
   Run after 039.  sqlcmd -S localhost -E -i 041_sidebar_study_group.sql
   Safe to re-run. No link is deleted or disabled.
   ========================================================================== */

USE NEET_BEE;
GO

UPDATE l SET GroupName = s.GroupName, SortOrder = s.SortOrder
FROM dbo.SidebarLinks l
JOIN (VALUES
    (N'previous-year-papers', N'Study', 62),
    (N'mcq-practice',         N'Study', 64),
    (N'voice-qa',             N'Study', 66)
) AS s (Id, GroupName, SortOrder) ON s.Id = l.Id;
GO

SELECT Id, GroupName, Name, SortOrder, IsEnabled FROM dbo.SidebarLinks ORDER BY SortOrder, Id;
GO
