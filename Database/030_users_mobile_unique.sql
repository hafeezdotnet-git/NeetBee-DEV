/* ============================================================================
   NEET BEE - a mobile number can belong to one account only.
   The application checks this when a number is saved. This index is the backstop.
   If duplicates already exist, the script stops and lists nothing: find them with
     SELECT MobileNumber, COUNT(*) FROM dbo.Users WHERE MobileNumber IS NOT NULL GROUP BY MobileNumber HAVING COUNT(*) > 1;
   fix or clear them, then run this script again. Safe to re-run.
   ========================================================================== */

USE NEET_BEE;
GO

IF EXISTS (SELECT 1 FROM dbo.Users WHERE MobileNumber IS NOT NULL GROUP BY MobileNumber HAVING COUNT(*) > 1)
    PRINT 'Duplicate mobile numbers exist. Resolve them, then run this script again.';
ELSE IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Users_MobileNumber' AND object_id = OBJECT_ID(N'dbo.Users'))
    CREATE UNIQUE NONCLUSTERED INDEX UX_Users_MobileNumber ON dbo.Users (MobileNumber) WHERE MobileNumber IS NOT NULL;
GO
