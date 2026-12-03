namespace iTutor.NotificationService.Notifications;

/// <summary>
/// Built-in copies of the account and notification email templates, in the shared NEET BEE layout (EmailLayout).
/// They are used when the database cannot be read, and added to Message Templates when a template is missing.
/// The same HTML is in Database\033_email_templates_layout.sql.
/// Placeholders such as {{Code}} and {{Detail}} are filled in when the email is sent.
/// </summary>
public static class EmailTemplateDefaults
{
    private static readonly Dictionary<string, (string Subject, EmailContent Content)> Templates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sign-in code"] = ("Your NEET BEE sign-in code", new EmailContent(
            "Your NEET BEE sign-in code",
            "Your sign-in code expires in {{ExpiresInMinutes}} minutes.",
            "Your sign-in code",
            """<p style="margin:0 0 14px;">Use this code to sign in to your NEET BEE account.</p>""" + EmailLayout.CodeBox,
            """<p style="margin:0;">This code expires in {{ExpiresInMinutes}} minutes. Do not share it with anyone.</p><p style="margin:8px 0 0;">If you did not ask for this code, you can ignore this email.</p>""",
            "Go to NEET BEE",
            "/Account/Login")),

        ["Registration code"] = ("Your NEET BEE verification code", new EmailContent(
            "Verify your NEET BEE email",
            "Your verification code expires in {{ExpiresInMinutes}} minutes.",
            "Verify your email",
            """<p style="margin:0 0 14px;">Enter this code to finish creating your NEET BEE account.</p>""" + EmailLayout.CodeBox,
            """<p style="margin:0;">This code expires in {{ExpiresInMinutes}} minutes. Do not share it with anyone.</p><p style="margin:8px 0 0;">If you did not sign up for NEET BEE, you can ignore this email.</p>""",
            "Continue sign-up",
            "/Account/Register")),

        ["Registration success"] = ("Welcome to NEET BEE", new EmailContent(
            "Welcome to NEET BEE",
            "Your account is verified. You can sign in now.",
            "Your account is ready",
            """<p style="margin:0 0 12px;">Your NEET BEE account has been created and verified.</p><p style="margin:0;">You can now sign in and start preparing for NEET.</p>""",
            """<p style="margin:0;">Sign in with the email or mobile number you registered with.</p>""",
            "Sign in to NEET BEE",
            "/Account/Login")),

        ["Login alert"] = ("New sign-in to your NEET BEE account", new EmailContent(
            "New sign-in to your NEET BEE account",
            "Your NEET BEE account was just signed in.",
            "New sign-in to your account",
            """<p style="margin:0 0 12px;">Your NEET BEE account was just signed in.</p><p style="margin:0;">If this was not you, change your password right away.</p>""",
            "<p style=\"margin:0;\">{{Detail}}</p>",
            "Secure my account",
            "/Account/ForgotPassword")),

        ["Logout alert"] = ("You signed out of NEET BEE", new EmailContent(
            "You signed out of NEET BEE",
            "You signed out of your NEET BEE account.",
            "You signed out",
            """<p style="margin:0 0 12px;">You signed out of your NEET BEE account.</p><p style="margin:0;">If this was not you, change your password right away.</p>""",
            "<p style=\"margin:0;\">{{Detail}}</p>",
            "Secure my account",
            "/Account/ForgotPassword")),

        ["Password reset"] = ("Reset your NEET BEE password", new EmailContent(
            "Reset your NEET BEE password",
            "Your password reset code expires in {{ExpiresInMinutes}} minutes.",
            "Reset your password",
            """<p style="margin:0 0 14px;">Use this code to reset your NEET BEE password.</p>""" + EmailLayout.CodeBox,
            """<p style="margin:0;">This code expires in {{ExpiresInMinutes}} minutes. Do not share it with anyone.</p><p style="margin:8px 0 0;">If you did not ask to reset your password, you can ignore this email. Your password will not change.</p>""",
            "Reset my password",
            "/Account/ForgotPassword")),

        ["Enrollment success"] = ("You are enrolled in {{CourseName}}", new EmailContent(
            "You are enrolled in {{CourseName}}",
            "You are now enrolled in {{CourseName}}.",
            "You are enrolled",
            """<p style="margin:0 0 12px;">You are now enrolled in <strong>{{CourseName}}</strong>.</p><p style="margin:0;">Sign in to NEET BEE to start learning.</p>""",
            """<p style="margin:0;">Course: <strong>{{CourseName}}</strong></p>""",
            "Go to my courses",
            "/Study/Courses")),

        ["Payment success"] = ("Payment received - NEET BEE", new EmailContent(
            "Payment received - NEET BEE",
            "We received your payment of {{Currency}} {{Amount}}.",
            "Payment received",
            """<p style="margin:0 0 12px;">We received your payment of <strong>{{Currency}} {{Amount}}</strong>.</p><p style="margin:0;">Thank you for choosing NEET BEE.</p>""",
            """<p style="margin:0;">Reference: {{Reference}}</p>""",
            "Go to my courses",
            "/Study/Courses")),

        ["Payment failed"] = ("Payment not completed - NEET BEE", new EmailContent(
            "Payment not completed - NEET BEE",
            "Your payment of {{Currency}} {{Amount}} was not completed.",
            "Payment not completed",
            """<p style="margin:0 0 12px;">Your payment of <strong>{{Currency}} {{Amount}}</strong> was not completed.</p><p style="margin:0;">Please try again.</p>""",
            """<p style="margin:0;">Reason: {{Reason}}</p><p style="margin:8px 0 0;">Reference: {{Reference}}</p><p style="margin:8px 0 0;">No money was taken. If your account was debited, your bank will refund it.</p>""",
            "Try again",
            "/Study/Pricing")),

        ["Learning status update"] = ("Your NEET BEE learning update", new EmailContent(
            "Your NEET BEE learning update",
            "There is a new update on your learning.",
            "Your learning update",
            """<p style="margin:0 0 12px;">{{LearningStatus}}</p><p style="margin:0;">Keep going!</p>""",
            """<p style="margin:0;">Sign in to NEET BEE to see your progress.</p>""",
            "Open my courses",
            "/Study/Courses")),
    };

    /// <summary>The built-in subject and HTML for a template name, or null when there is no built-in copy.</summary>
    public static (string Subject, string Html)? Find(string name) =>
        Templates.TryGetValue(name, out var template) ? (template.Subject, EmailLayout.Compose(template.Content)) : null;
}
