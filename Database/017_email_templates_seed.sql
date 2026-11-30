/* ============================================================================
   NEET BEE - seed the starter email templates. Run after 016.
   Safe to re-run: a template is inserted only when its name is not already there.
   Placeholders: {{UserName}}, {{Otp}}, {{TicketId}}, {{Subject}}, {{Content}}.
   ========================================================================== */

USE NEET_BEE;
GO

DECLARE @Seed TABLE (Name NVARCHAR(100), Subject NVARCHAR(200), HtmlContent NVARCHAR(MAX));
INSERT INTO @Seed VALUES
 (N'Successfully logged in', N'You are signed in to NEET BEE',
  N'<p>Hi {{UserName}},</p><p>You have signed in to your NEET BEE account successfully.</p><p>If this was not you, change your password right away.</p>'),
 (N'Failed to login', N'Failed sign-in attempt on NEET BEE',
  N'<p>Hi {{UserName}},</p><p>We could not sign you in because the details entered were incorrect.</p><p>If you did not try to sign in, change your password.</p>'),
 (N'Offers', N'New offers for you on NEET BEE',
  N'<p>Hi {{UserName}},</p><p>Check out the latest offers on NEET BEE.</p>'),
 (N'Logout', N'You have signed out of NEET BEE',
  N'<p>Hi {{UserName}},</p><p>You have signed out of your NEET BEE account.</p>'),
 (N'Login OTP', N'Your NEET BEE login code',
  N'<p>Hi {{UserName}},</p><p>Your login code is <strong>{{Otp}}</strong>. It expires in a few minutes.</p>'),
 (N'Change Password OTP', N'Your NEET BEE password change code',
  N'<p>Hi {{UserName}},</p><p>Your code to change your password is <strong>{{Otp}}</strong>. It expires in a few minutes.</p>'),
 (N'Helpdesk message', N'Update on your ticket {{TicketId}}: {{Subject}}',
  N'<p>Hi {{UserName}},</p><p>There is an update on your helpdesk ticket <strong>{{TicketId}}</strong>.</p><p><strong>Subject:</strong> {{Subject}}</p><p>{{Content}}</p>');

INSERT INTO dbo.EmailTemplates (Name, Subject, HtmlContent, CreatedBy)
SELECT s.Name, s.Subject, s.HtmlContent, N'system'
FROM @Seed s
WHERE NOT EXISTS (SELECT 1 FROM dbo.EmailTemplates e WHERE e.Name = s.Name);
GO
