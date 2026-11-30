/* ============================================================================
   NEET BEE - "user created" email templates (Admin, Staff, Sub-admin, End user).
   Run after 018 (the EmailTemplates table must exist).
   Placeholders: {{UserName}}, {{Role}}, {{Features}}, {{LoginUrl}}.
   Safe to re-run: a template is inserted only when its name is not already there.
   ========================================================================== */

USE NEET_BEE;
GO

DECLARE @T TABLE (Name NVARCHAR(100), Subject NVARCHAR(200), HtmlContent NVARCHAR(MAX));
INSERT INTO @T VALUES
 (N'User created - Admin', N'Your NEET BEE admin account is ready',
  N'<p>Hi {{UserName}},</p><p>An admin account has been created for you on NEET BEE.</p><p><strong>Role:</strong> {{Role}}<br><strong>Access:</strong> {{Features}}</p><p>Sign in here: <a href="{{LoginUrl}}">{{LoginUrl}}</a></p><p>Use the password your administrator gave you. If you did not expect this email, contact your administrator.</p>'),
 (N'User created - Staff', N'Your NEET BEE staff account is ready',
  N'<p>Hi {{UserName}},</p><p>A staff account has been created for you on NEET BEE.</p><p><strong>Role:</strong> {{Role}}<br><strong>Access:</strong> {{Features}}</p><p>Sign in here: <a href="{{LoginUrl}}">{{LoginUrl}}</a></p><p>Use the password your administrator gave you. If you did not expect this email, contact your administrator.</p>'),
 (N'User created - Sub-admin', N'Your NEET BEE sub-admin account is ready',
  N'<p>Hi {{UserName}},</p><p>A sub-admin account has been created for you on NEET BEE.</p><p><strong>Role:</strong> {{Role}}<br><strong>Access:</strong> {{Features}}</p><p>Sign in here: <a href="{{LoginUrl}}">{{LoginUrl}}</a></p><p>Use the password your administrator gave you. If you did not expect this email, contact your administrator.</p>'),
 (N'User created - End user', N'Welcome to NEET BEE',
  N'<p>Hi {{UserName}},</p><p>Your NEET BEE account has been created.</p><p>Sign in here: <a href="{{LoginUrl}}">{{LoginUrl}}</a></p><p>If you did not sign up, contact us.</p>');

INSERT INTO dbo.EmailTemplates (Name, Subject, HtmlContent, IsActive, CreatedBy, CreatedUtc)
SELECT t.Name, t.Subject, t.HtmlContent, 1, N'system', SYSUTCDATETIME()
FROM @T t
WHERE NOT EXISTS (SELECT 1 FROM dbo.EmailTemplates e WHERE e.Name = t.Name);
GO
