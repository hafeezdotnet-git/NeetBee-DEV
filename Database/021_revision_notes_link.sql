/* ============================================================================
   NEET BEE - adds the Revision Notes link to the student sidebar.
   Run after 020.  sqlcmd -S localhost -E -i 021_revision_notes_link.sql
   Safe to re-run: the link is added only when it is missing.
   ========================================================================== */

USE NEET_BEE;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SidebarLinks WHERE Id = N'revision-notes')
    INSERT INTO dbo.SidebarLinks (Id, GroupName, Controller, Action, Icon, Name, Description, CssClass, SortOrder)
    VALUES (N'revision-notes', N'Learning', N'Study', N'RevisionNotes', N'book', N'Revision Notes', N'Review notes lesson wise', N'nb-nav-item', 35);
GO
