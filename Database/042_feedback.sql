/* ============================================================================
   NEET BEE - member feedback: a 1 to 5 star rating with an optional comment.
   Members send it from the Feedback link in the sidebar; the admin reads and deletes it in Admin > User Feedback.
   Run after 041.  sqlcmd -S localhost -E -i 042_feedback.sql
   Safe to re-run. Restart the web app afterwards, so the cached sidebar shows the new link at once.
   ========================================================================== */

USE NEETBEE;
GO

IF OBJECT_ID(N'dbo.UserFeedback', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserFeedback
    (
        Id          INT            NOT NULL IDENTITY(1,1),
        UserId      INT            NOT NULL,
        Rating      TINYINT        NOT NULL,          -- stars, 1 to 5
        Category    NVARCHAR(40)   NOT NULL,
        Comment     NVARCHAR(1000) NULL,
        CreatedUtc  DATETIME2(7)   NOT NULL CONSTRAINT DF_UserFeedback_CreatedUtc DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_UserFeedback PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_UserFeedback_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (Id) ON DELETE CASCADE,
        CONSTRAINT CK_UserFeedback_Rating CHECK (Rating BETWEEN 1 AND 5)
    );
    CREATE INDEX IX_UserFeedback_UserId ON dbo.UserFeedback (UserId);
END;
GO

-- Sidebar link, last in the Account group. Rename, move or disable it in Admin > Manage User Links.
IF NOT EXISTS (SELECT 1 FROM dbo.SidebarLinks WHERE Id = N'feedback')
    INSERT INTO dbo.SidebarLinks (Id, GroupName, Controller, Action, Icon, Name, Description, CssClass, SortOrder, IsEnabled)
    VALUES (N'feedback', N'Account', N'Feedback', N'Index', N'chat', N'Feedback', N'Rate NEETBee and share ideas', N'nb-nav-item', 340, 1);
GO
