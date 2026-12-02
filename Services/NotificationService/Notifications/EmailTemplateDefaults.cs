namespace iTutor.NotificationService.Notifications;

/// <summary>
/// Built-in copies of the account and notification email templates. They are used when the database cannot be
/// read, and added to Message Templates when a template is missing. The same wording is in Database\021_account_email_templates.sql.
/// Placeholders such as {{Code}} and {{Detail}} are filled in when the email is sent.
/// </summary>
public static class EmailTemplateDefaults
{
    private static readonly Dictionary<string, (string Subject, string Html)> Templates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sign-in code"] = ("Your NEET BEE sign-in code",
            """<p>Hello,</p><p>Your NEET BEE sign-in code is <strong>{{Code}}</strong>. It expires in {{ExpiresInMinutes}} minutes.</p><p>If you did not ask for this code, you can ignore this email.</p>"""),
        ["Registration code"] = ("Your NEET BEE verification code",
            """<p>Hello,</p><p>Your NEET BEE verification code is <strong>{{Code}}</strong>. It expires in {{ExpiresInMinutes}} minutes.</p><p>Enter this code to finish creating your account. If you did not sign up, you can ignore this email.</p>"""),
        ["Registration success"] = ("Welcome to NEET BEE",
            """<p>Hello {{Name}},</p><p>Your NEET BEE account has been created and verified.</p><p>You can now sign in and start preparing for NEET.</p><p>Team NEET BEE</p>"""),
        ["Login alert"] = ("New sign-in to your NEET BEE account",
            """<p>Hello {{Name}},</p><p>Your NEET BEE account was just signed in.</p><p>{{Detail}}</p><p>If this was not you, change your password right away.</p><p>Team NEET BEE</p>"""),
        ["Logout alert"] = ("You signed out of NEET BEE",
            """<p>Hello {{Name}},</p><p>You signed out of your NEET BEE account.</p><p>{{Detail}}</p><p>If this was not you, change your password right away.</p><p>Team NEET BEE</p>"""),
        ["Password reset"] = ("Reset your NEET BEE password",
            """<p>Hello,</p><p>Your NEET BEE password reset code is <strong>{{Code}}</strong>. It expires in {{ExpiresInMinutes}} minutes.</p><p>If you did not ask to reset your password, you can ignore this email.</p>"""),
        ["Enrollment success"] = ("You are enrolled in {{CourseName}}",
            """<p>Hello {{Name}},</p><p>You are now enrolled in <strong>{{CourseName}}</strong>.</p><p>Team NEET BEE</p>"""),
        ["Payment success"] = ("Payment received - NEET BEE",
            """<p>Hello {{Name}},</p><p>We received your payment of {{Currency}} {{Amount}}.</p><p>Reference: {{Reference}}</p><p>Team NEET BEE</p>"""),
        ["Payment failed"] = ("Payment not completed - NEET BEE",
            """<p>Hello {{Name}},</p><p>Your payment of {{Currency}} {{Amount}} was not completed.</p><p>Reference: {{Reference}}</p><p>{{Reason}}</p><p>Please try again.</p><p>Team NEET BEE</p>"""),
        ["Learning status update"] = ("Your NEET BEE learning update",
            """<p>Hello {{Name}},</p><p>{{LearningStatus}}</p><p>Keep going,<br>Team NEET BEE</p>"""),
    };

    /// <summary>The built-in template with this name, or null when there is none.</summary>
    public static (string Subject, string Html)? Find(string name) =>
        Templates.TryGetValue(name, out var template) ? template : null;
}
