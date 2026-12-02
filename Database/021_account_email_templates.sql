/* ============================================================================
   NEET BEE - email templates for sign-up, sign-in, sign-out and other automatic emails.
   Run after 020 (the EmailTemplates table must exist).
   Placeholders: {{Name}}, {{Code}}, {{ExpiresInMinutes}}, {{Detail}}, {{CourseName}}, {{Amount}},
                 {{Currency}}, {{Reference}}, {{Reason}}, {{LearningStatus}}.
   Safe to re-run: a template is inserted only when its name is not already there.
   Edit the wording later in Admin > Message Templates.
   ========================================================================== */

USE NEET_BEE;
GO

DECLARE @T TABLE (Name NVARCHAR(100), Subject NVARCHAR(200), HtmlContent NVARCHAR(MAX));
INSERT INTO @T VALUES
 (N'Sign-in code', N'Your NEET BEE sign-in code',
  N'<p>Hello,</p><p>Your NEET BEE sign-in code is <strong>{{Code}}</strong>. It expires in {{ExpiresInMinutes}} minutes.</p><p>If you did not ask for this code, you can ignore this email.</p>'),
 (N'Registration code', N'Your NEET BEE verification code',
  N'<p>Hello,</p><p>Your NEET BEE verification code is <strong>{{Code}}</strong>. It expires in {{ExpiresInMinutes}} minutes.</p><p>Enter this code to finish creating your account. If you did not sign up, you can ignore this email.</p>'),
 (N'Registration success', N'Welcome to NEET BEE',
  N'<p>Hello {{Name}},</p><p>Your NEET BEE account has been created and verified.</p><p>You can now sign in and start preparing for NEET.</p><p>Team NEET BEE</p>'),
 (N'Login alert', N'New sign-in to your NEET BEE account',
  N'<p>Hello {{Name}},</p><p>Your NEET BEE account was just signed in.</p><p>{{Detail}}</p><p>If this was not you, change your password right away.</p><p>Team NEET BEE</p>'),
 (N'Logout alert', N'You signed out of NEET BEE',
  N'<p>Hello {{Name}},</p><p>You signed out of your NEET BEE account.</p><p>{{Detail}}</p><p>If this was not you, change your password right away.</p><p>Team NEET BEE</p>'),
 (N'Password reset', N'Reset your NEET BEE password',
  N'<p>Hello,</p><p>Your NEET BEE password reset code is <strong>{{Code}}</strong>. It expires in {{ExpiresInMinutes}} minutes.</p><p>If you did not ask to reset your password, you can ignore this email.</p>'),
 (N'Enrollment success', N'You are enrolled in {{CourseName}}',
  N'<p>Hello {{Name}},</p><p>You are now enrolled in <strong>{{CourseName}}</strong>.</p><p>Team NEET BEE</p>'),
 (N'Payment success', N'Payment received - NEET BEE',
  N'<p>Hello {{Name}},</p><p>We received your payment of {{Currency}} {{Amount}}.</p><p>Reference: {{Reference}}</p><p>Team NEET BEE</p>'),
 (N'Payment failed', N'Payment not completed - NEET BEE',
  N'<p>Hello {{Name}},</p><p>Your payment of {{Currency}} {{Amount}} was not completed.</p><p>Reference: {{Reference}}</p><p>{{Reason}}</p><p>Please try again.</p><p>Team NEET BEE</p>'),
 (N'Learning status update', N'Your NEET BEE learning update',
  N'<p>Hello {{Name}},</p><p>{{LearningStatus}}</p><p>Keep going,<br>Team NEET BEE</p>');

INSERT INTO dbo.EmailTemplates (Name, Subject, HtmlContent, IsActive, CreatedBy, CreatedUtc)
SELECT t.Name, t.Subject, t.HtmlContent, 1, N'system', SYSUTCDATETIME()
FROM @T t
WHERE NOT EXISTS (SELECT 1 FROM dbo.EmailTemplates e WHERE e.Name = t.Name);
GO
