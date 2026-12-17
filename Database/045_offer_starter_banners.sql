/* ============================================================================
   NEET BEE - starter banners, and pop-ups only after login.
   1. Every interstitial (pop-up) offer is set to "After login". The web app follows the same rule.
   2. Adds a starter banner for before login (top, bottom) and after login (bottom), each one only if no offer exists
      for that position and audience. Optional: skip this script if you will add all the ads yourself.
      Edit, disable or delete them in Admin > Offers & Ads. They run for one year from today.
   Run after 043 and 044, in the website's database (select it in SSMS, or use -d):
     sqlcmd -S localhost -E -d NEET_BEE -i 045_offer_starter_banners.sql
   Safe to re-run; a starter banner you deleted comes back if its position is still empty.
   Restart the web app afterwards, because offers are cached for 10 minutes.
   ========================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.Offers', N'U') IS NULL
BEGIN
    RAISERROR(N'dbo.Offers was not found. Select the website database and run 043_offers.sql first.', 16, 1);
    RETURN;
END;

BEGIN TRANSACTION;

UPDATE dbo.Offers
SET Audience = 'after', UpdatedUtc = SYSUTCDATETIME()
WHERE Placement = 'interstitial' AND Audience <> 'after';

DECLARE @Today DATE = CAST(DATEADD(MINUTE, 330, SYSUTCDATETIME()) AS DATE);   -- Indian date
DECLARE @Starter TABLE (Placement VARCHAR(20) NOT NULL, Audience VARCHAR(20) NOT NULL, Title NVARCHAR(120) NOT NULL, Html NVARCHAR(MAX) NOT NULL);
DECLARE @Added TABLE (Id INT NOT NULL);

INSERT INTO @Starter (Placement, Audience, Title, Html) VALUES
    ('top', 'before', N'Starter banner: register', N'<style>
.b{box-sizing:border-box;display:flex;align-items:center;justify-content:center;gap:8px 26px;flex-wrap:wrap;min-height:72px;padding:10px 52px;background:#12307f;color:#fff;font:600 17px/1.35 Figtree,"Segoe UI",Arial,sans-serif;text-align:center}
.b strong{font-size:20px;font-weight:800}
.b small{font-size:inherit}
.b a{flex:none;padding:10px 20px;border-radius:10px;background:#ffd21f;color:#14123d;font-weight:800;text-decoration:none}
@media(max-width:600px){.b{flex-wrap:nowrap;justify-content:flex-start;gap:12px;padding:8px 48px 8px 14px;text-align:left}.b strong{font-size:15.5px}.b small{display:none}.b a{margin-left:auto;padding:9px 12px;font-size:14px}}
</style>
<div class="b"><span><strong>Start your NEET preparation with NEET BEE.</strong> <small>Questions, mock tests and audio lessons in one place.</small></span><a href="/Account/Register">Register now</a></div>'),
    ('bottom', 'before', N'Starter banner: plans', N'<style>
.b{box-sizing:border-box;display:flex;align-items:center;justify-content:center;gap:8px 26px;flex-wrap:wrap;min-height:72px;padding:10px 52px;background:#4c1d95;color:#fff;font:600 17px/1.35 Figtree,"Segoe UI",Arial,sans-serif;text-align:center}
.b strong{font-size:20px;font-weight:800}
.b small{font-size:inherit}
.b a{flex:none;padding:10px 20px;border-radius:10px;background:#ffd21f;color:#14123d;font-weight:800;text-decoration:none}
@media(max-width:600px){.b{flex-wrap:nowrap;justify-content:flex-start;gap:12px;padding:8px 48px 8px 14px;text-align:left}.b strong{font-size:15.5px}.b small{display:none}.b a{margin-left:auto;padding:9px 12px;font-size:14px}}
</style>
<div class="b"><span><strong>Find the plan that fits you.</strong> <small>Compare what each NEET BEE plan includes.</small></span><a href="/index.html#pricing">See plans</a></div>'),
    ('bottom', 'after', N'Starter banner: mock tests', N'<style>
.b{box-sizing:border-box;display:flex;align-items:center;justify-content:center;gap:8px 26px;flex-wrap:wrap;min-height:72px;padding:10px 52px;background:#12307f;color:#fff;font:600 17px/1.35 Figtree,"Segoe UI",Arial,sans-serif;text-align:center}
.b strong{font-size:20px;font-weight:800}
.b small{font-size:inherit}
.b a{flex:none;padding:10px 20px;border-radius:10px;background:#7dd3fc;color:#14123d;font-weight:800;text-decoration:none}
@media(max-width:600px){.b{flex-wrap:nowrap;justify-content:flex-start;gap:12px;padding:8px 48px 8px 14px;text-align:left}.b strong{font-size:15.5px}.b small{display:none}.b a{margin-left:auto;padding:9px 12px;font-size:14px}}
</style>
<div class="b"><span><strong>Ready to test yourself?</strong> <small>Take a timed mock test and see where you stand.</small></span><a href="/Study/MockTests">Go to mock tests</a></div>');

INSERT INTO dbo.Offers (Title, Placement, Audience, Device, ContentType, HtmlContent, Width, Height, StartDate, EndDate, IsActive, UpdatedBy)
OUTPUT inserted.Id INTO @Added (Id)
SELECT s.Title, s.Placement, s.Audience, 'both', 'html', s.Html, 1920, 72, @Today, DATEADD(YEAR, 1, @Today), 1, N'Setup script'
FROM @Starter s
WHERE NOT EXISTS (SELECT 1 FROM dbo.Offers o WHERE o.Placement = s.Placement AND o.Audience IN (s.Audience, 'both'));

IF OBJECT_ID(N'dbo.OfferHistory', N'U') IS NOT NULL
    INSERT INTO dbo.OfferHistory (OfferId, Action, Title, Placement, Audience, Device, Width, Height, StartDate, EndDate, ChangedBy)
    SELECT o.Id, 'Added', o.Title, o.Placement, o.Audience, o.Device, o.Width, o.Height, o.StartDate, o.EndDate, o.UpdatedBy
    FROM dbo.Offers o JOIN @Added a ON a.Id = o.Id;

COMMIT TRANSACTION;

SELECT Id, Title, Placement, Audience, Device, StartDate, EndDate, IsActive FROM dbo.Offers ORDER BY Placement, Audience;
