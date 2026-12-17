/* ============================================================================
   NEET BEE - offers (ads) managed in Admin > Offers & Ads.
   An offer is an image or HTML, shown at the top, at the bottom or as a pop-up (interstitial), before login, after
   login or both, on mobile, web or both, from its start date to its end date (Indian time, both days included).
   Run after 042.  sqlcmd -S localhost -E -i 043_offers.sql
   Safe to re-run.
   ========================================================================== */

 

IF OBJECT_ID(N'dbo.Offers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Offers
    (
        Id           INT             NOT NULL IDENTITY(1,1),
        Title        NVARCHAR(120)   NOT NULL,          -- name in the admin list; also read out by screen readers
        Placement    VARCHAR(20)     NOT NULL,          -- top, bottom, interstitial
        Audience     VARCHAR(20)     NOT NULL,          -- before, after, both (login)
        Device       VARCHAR(20)     NOT NULL,          -- mobile, web, both
        ContentType  VARCHAR(10)     NOT NULL,          -- image, html
        ImageData    VARBINARY(MAX)  NULL,
        ImageType    VARCHAR(20)     NULL,              -- image/png, image/jpeg, image/webp, image/gif
        LinkUrl      NVARCHAR(500)   NULL,              -- where an image offer goes when pressed
        HtmlContent  NVARCHAR(MAX)   NULL,
        Width        INT             NOT NULL,          -- pixels; smaller screens scale it down
        Height       INT             NOT NULL,
        StartDate    DATE            NOT NULL,
        EndDate      DATE            NOT NULL,
        IsActive     BIT             NOT NULL CONSTRAINT DF_Offers_IsActive DEFAULT (1),
        UpdatedBy    NVARCHAR(100)   NULL,
        CreatedUtc   DATETIME2(7)    NOT NULL CONSTRAINT DF_Offers_CreatedUtc DEFAULT (SYSUTCDATETIME()),
        UpdatedUtc   DATETIME2(7)    NOT NULL CONSTRAINT DF_Offers_UpdatedUtc DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_Offers PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT CK_Offers_Placement CHECK (Placement IN ('top', 'bottom', 'interstitial')),
        CONSTRAINT CK_Offers_Audience CHECK (Audience IN ('before', 'after', 'both')),
        CONSTRAINT CK_Offers_Device CHECK (Device IN ('mobile', 'web', 'both')),
        CONSTRAINT CK_Offers_Content CHECK (
            (ContentType = 'image' AND ImageData IS NOT NULL AND ImageType IS NOT NULL)
            OR (ContentType = 'html' AND HtmlContent IS NOT NULL)),
        CONSTRAINT CK_Offers_Size CHECK (Width > 0 AND Height > 0),
        CONSTRAINT CK_Offers_Dates CHECK (EndDate >= StartDate)
    );
END;
GO
