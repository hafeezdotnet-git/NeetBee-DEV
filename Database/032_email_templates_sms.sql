/* ============================================================================
   NEET BEE - SMS / WhatsApp text for each message template (Admin > Message Templates).
   Run after 021 (the EmailTemplates table must exist).
   SmsText is plain text, up to 320 characters, and uses the same placeholders as the email body.
   Empty SmsText means the built-in SMS wording in NotificationTemplates is used.
   Safe to re-run: text is filled only where SmsText is still empty.
   ========================================================================== */

USE NEET_BEE;
GO

IF COL_LENGTH('dbo.EmailTemplates', 'SmsText') IS NULL
    ALTER TABLE dbo.EmailTemplates ADD SmsText NVARCHAR(320) NULL;
GO

UPDATE t
SET t.SmsText = v.SmsText
FROM dbo.EmailTemplates t
JOIN (VALUES
    (N'Sign-in code', N'{{Code}} is your NEET BEE sign-in code. It expires in {{ExpiresInMinutes}} minutes. Do not share it with anyone.'),
    (N'Registration code', N'{{Code}} is your NEET BEE verification code. It expires in {{ExpiresInMinutes}} minutes. Do not share it with anyone.'),
    (N'Password reset', N'{{Code}} is your NEET BEE password reset code. It expires in {{ExpiresInMinutes}} minutes. Do not share it with anyone.'),
    (N'Registration success', N'NEET BEE: your account is verified. Sign in to start preparing for NEET.'),
    (N'Login alert', N'NEET BEE: your account was just signed in. {{Detail}} If this was not you, change your password right away.'),
    (N'Logout alert', N'NEET BEE: you signed out of your account. {{Detail}}'),
    (N'Enrollment success', N'NEET BEE: you are enrolled in {{CourseName}}. Sign in to start learning.'),
    (N'Payment success', N'NEET BEE: payment of {{Currency}} {{Amount}} received. Thank you.'),
    (N'Payment failed', N'NEET BEE: payment of {{Currency}} {{Amount}} did not go through. Please try again.'),
    (N'Learning status update', N'NEET BEE: {{LearningStatus}}')
) AS v (Name, SmsText) ON v.Name = t.Name
WHERE t.SmsText IS NULL;
GO
