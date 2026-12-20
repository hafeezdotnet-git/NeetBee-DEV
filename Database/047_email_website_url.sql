/* ============================================================================
   NEET BEE - every link in the saved email templates uses https://www.neetbee.com/
   Run after 033.  sqlcmd -S localhost -E -i 047_email_website_url.sql
   Safe to re-run.

   {{WebsiteUrl}} is filled with https://www.neetbee.com/ when an email is sent (it ends with "/"), so
   "{{WebsiteUrl}}/Account/Login" becomes "{{WebsiteUrl}}Account/Login" -> https://www.neetbee.com/Account/Login.
   Any address typed into a template (http, without www, or a local test address) is changed to the same one.
   The app also drops the extra "/" when sending, so emails are correct even before this script runs.
   ========================================================================== */

 

UPDATE dbo.EmailTemplates
SET HtmlContent =
        REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(HtmlContent,
            '{{WebsiteUrl}}/', '{{WebsiteUrl}}'),
            'http://www.neetbee.com/', 'https://www.neetbee.com/'),
            'https://neetbee.com/', 'https://www.neetbee.com/'),
            'http://neetbee.com/', 'https://www.neetbee.com/'),
            'http://localhost:5100/', 'https://www.neetbee.com/'),
            'https://localhost:57459/', 'https://www.neetbee.com/'),
            'href="https://www.neetbee.com"', 'href="https://www.neetbee.com/"')
WHERE HtmlContent LIKE '%{{WebsiteUrl}}/%'
   OR HtmlContent LIKE '%neetbee.com%'
   OR HtmlContent LIKE '%localhost%';
GO

-- Anything left that is not the public address, to check by hand in Admin > Message Templates.
SELECT Name FROM dbo.EmailTemplates
WHERE HtmlContent LIKE '%localhost%' OR HtmlContent LIKE '%http://%';
GO
