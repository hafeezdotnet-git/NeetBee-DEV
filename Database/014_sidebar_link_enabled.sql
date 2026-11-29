/* ============================================================================
   NEET BEE - enable / disable student sidebar links (Admin > Manage User Links).
   Run after 013.  sqlcmd -S localhost -E -i 014_sidebar_link_enabled.sql
   Safe to re-run.
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH(N'dbo.SidebarLinks', N'IsEnabled') IS NULL
    ALTER TABLE dbo.SidebarLinks
        ADD IsEnabled BIT NOT NULL CONSTRAINT DF_SidebarLinks_IsEnabled DEFAULT (1);
GO
