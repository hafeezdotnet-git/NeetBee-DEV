/* ============================================================================
   NEET BEE - sidebar icons for Revision Notes and Notes.
   Run after 025.  sqlcmd -S localhost -E -i 026_sidebar_icons.sql
   Safe to re-run: sets the icon only for these two links.
   ========================================================================== */

USE NEET_BEE;
GO

UPDATE dbo.SidebarLinks SET Icon = N'clipboard' WHERE Id = N'revision-notes';
UPDATE dbo.SidebarLinks SET Icon = N'file'      WHERE Id = N'notes';
UPDATE dbo.SidebarLinks SET Icon = N'sparkle'   WHERE Id = N'features';
GO
