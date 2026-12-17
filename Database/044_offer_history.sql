/* ============================================================================
   NEET BEE - history of the offers (ads) in Admin > Offers & Ads > History.
   One row each time an offer is added, edited, enabled, disabled or deleted, with its details at that moment.
   The rows stay after the offer is deleted.
   Run after 043.  sqlcmd -S localhost -E -i 044_offer_history.sql
   Safe to re-run. Until it is run, offers still save but no history is kept.
   ========================================================================== */

USE NEET_BEE;
GO

IF OBJECT_ID(N'dbo.OfferHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.OfferHistory
    (
        Id          BIGINT          NOT NULL IDENTITY(1,1),
        OfferId     INT             NOT NULL,          -- no foreign key: the history outlives the offer
        Action      VARCHAR(20)     NOT NULL,          -- Added, Edited, Enabled, Disabled, Deleted
        Title       NVARCHAR(120)   NOT NULL,
        Placement   VARCHAR(20)     NOT NULL,
        Audience    VARCHAR(20)     NOT NULL,
        Device      VARCHAR(20)     NOT NULL,
        Width       INT             NOT NULL,
        Height      INT             NOT NULL,
        StartDate   DATE            NOT NULL,
        EndDate     DATE            NOT NULL,
        Changes     NVARCHAR(1000)  NULL,              -- what an edit changed
        ChangedBy   NVARCHAR(100)   NULL,
        ChangedUtc  DATETIME2(7)    NOT NULL CONSTRAINT DF_OfferHistory_ChangedUtc DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_OfferHistory PRIMARY KEY CLUSTERED (Id)
    );
    CREATE INDEX IX_OfferHistory_OfferId ON dbo.OfferHistory (OfferId, Id DESC);
END;
GO

-- Offers added before this script start their history with the day they were created.
INSERT INTO dbo.OfferHistory (OfferId, Action, Title, Placement, Audience, Device, Width, Height, StartDate, EndDate, ChangedBy, ChangedUtc)
SELECT o.Id, 'Added', o.Title, o.Placement, o.Audience, o.Device, o.Width, o.Height, o.StartDate, o.EndDate, o.UpdatedBy, o.CreatedUtc
FROM dbo.Offers o
WHERE NOT EXISTS (SELECT 1 FROM dbo.OfferHistory h WHERE h.OfferId = o.Id);
GO
