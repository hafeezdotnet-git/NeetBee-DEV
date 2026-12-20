using System.Text.RegularExpressions;
using iTutor.NotificationService.Email;

using iTutor.Common.Notifications;

namespace iTutor.NotificationService.Notifications;

/// <summary>Default <see cref="INotificationService"/>: renders the template and hands it to email or the messaging provider.</summary>
public sealed partial class NotificationDispatcher(
    IEmailSender emailSender,
    IMessagingProvider messagingProvider,
    EmailTemplateStore templates,
    ILogger<NotificationDispatcher> logger) : INotificationService
{
    public Task<bool> SendAsync(NotificationChannel channel, string recipient, NotificationType type, NotificationData data, CancellationToken cancellationToken) =>
        channel == NotificationChannel.Email
            ? SendEmailAsync(recipient, type, data, cancellationToken)
            : SendMessageAsync(recipient, channel, type, data, cancellationToken);

    public async Task<bool> SendEmailAsync(string toEmail, NotificationType type, NotificationData data, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(toEmail) || !toEmail.Contains('@'))
        {
            logger.LogWarning("{Type} email not sent: recipient is not an email address", type);
            return false;
        }

        // Email wording comes from the Message Templates table, so it can be edited in the admin portal.
        var name = EmailTemplateNames.For(type);
        var template = await ResolveTemplateAsync(name, type, cancellationToken);
        if (template is null)
            return false;

        var values = EmailTemplateNames.ValuesFor(data);
        var subject = EmailTemplateNames.Fill(template.Value.Subject, values, encode: false);
        var body = EmailTemplateNames.Fill(template.Value.Html, values, encode: true);
        var sent = await emailSender.SendAsync(toEmail.Trim(), subject, body, cancellationToken);

        if (sent)
            logger.LogInformation("{Type} email sent to {To}", type, MaskEmail(toEmail));
        else
            logger.LogWarning("{Type} email to {To} could not be sent", type, MaskEmail(toEmail));

        return sent;
    }

    public async Task<bool> SendMessageAsync(string phoneNumber, NotificationChannel channel, NotificationType type, NotificationData data, CancellationToken cancellationToken)
    {
        if (channel == NotificationChannel.Email)
            throw new ArgumentException("Use SendEmailAsync for the Email channel.", nameof(channel));

        var phone = phoneNumber?.Trim() ?? string.Empty;
        if (!E164().IsMatch(phone))
        {
            logger.LogWarning("{Type} {Channel} message not sent: phone number is not in +<country><number> form", type, channel);
            return false;
        }

        // SMS/WhatsApp wording comes from the SmsText column of Message Templates when it is filled in.
        var text = await ResolveSmsTextAsync(type, data, cancellationToken)
            ?? NotificationTemplates.Render(type, data).ShortText;
        var sent = await messagingProvider.SendAsync(phone, channel, text, cancellationToken);

        if (sent)
            logger.LogInformation("{Type} {Channel} message sent to {To}", type, channel, MaskPhone(phone));
        else
            logger.LogWarning("{Type} {Channel} message to {To} could not be sent", type, channel, MaskPhone(phone));

        return sent;
    }

    /// <summary>
    /// The template to send: the one in the database, or the built-in copy when the database cannot be read.
    /// A missing template is added to the database. A switched-off template is not sent.
    /// </summary>
    private async Task<(string Subject, string Html)?> ResolveTemplateAsync(string name, NotificationType type, CancellationToken cancellationToken)
    {
        var fallback = EmailTemplateDefaults.Find(name);
        try
        {
            var stored = await templates.FindAsync(name, cancellationToken);
            if (stored is null)
            {
                if (fallback is null)
                {
                    logger.LogError("The \"{Name}\" email template is missing. {Type} email not sent.", name, type);
                    return null;
                }

                await templates.InsertIfMissingAsync(name, fallback.Value.Subject, fallback.Value.Html, cancellationToken);
                logger.LogWarning("The \"{Name}\" email template was missing and has been added to Message Templates.", name);
                return fallback;
            }

            // A security code (sign-in, register, password reset) must always reach the member: if its template is
            // switched off, empty, or no longer contains {{Code}}, the built-in template is used instead.
            var carriesCode = IsCodeEmail(type);
            if (carriesCode && fallback is not null
                && (!stored.IsActive || string.IsNullOrWhiteSpace(stored.Subject) || string.IsNullOrWhiteSpace(stored.HtmlContent)
                    || stored.HtmlContent.IndexOf("{{Code}}", StringComparison.OrdinalIgnoreCase) < 0))
            {
                logger.LogWarning(
                    "The \"{Name}\" email template is switched off, empty or has no {{{{Code}}}} placeholder; the built-in \"{Name}\" template was used so the {Type} code still reaches the user. Fix it in Admin > Message Templates.",
                    name, name, type);
                return fallback;
            }

            if (!stored.IsActive)
            {
                logger.LogWarning("The \"{Name}\" email template is switched off. {Type} email not sent.", name, type);
                return null;
            }

            return (stored.Subject, stored.HtmlContent);
        }
        catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or InvalidOperationException)
        {
            if (fallback is null)
            {
                logger.LogError(ex, "{Type} email not sent: the email templates could not be read", type);
                return null;
            }

            logger.LogWarning(ex, "The email templates could not be read from the database. The built-in \"{Name}\" template is used.", name);
            return fallback;
        }
    }

    /// <summary>Emails that carry a one-time code the user needs in order to sign in, register or reset a password.</summary>
    private static bool IsCodeEmail(NotificationType type) =>
        type is NotificationType.Otp or NotificationType.RegistrationCode or NotificationType.PasswordReset;

    /// <summary>
    /// The SMS text from Message Templates, with the values filled in. Null when the template has no SMS text
    /// or the database cannot be read, so the built-in wording is used instead.
    /// </summary>
    private async Task<string?> ResolveSmsTextAsync(NotificationType type, NotificationData data, CancellationToken cancellationToken)
    {
        var name = EmailTemplateNames.For(type);
        try
        {
            var stored = await templates.FindAsync(name, cancellationToken);
            if (stored is null || string.IsNullOrWhiteSpace(stored.SmsText))
                return null;

            return EmailTemplateNames.Fill(stored.SmsText, EmailTemplateNames.ValuesFor(data), encode: false).Trim();
        }
        catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or InvalidOperationException)
        {
            logger.LogWarning(ex, "The SMS text for \"{Name}\" could not be read. The built-in text is used.", name);
            return null;
        }
    }

    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex E164();

    private static string MaskEmail(string value)
    {
        var at = value.IndexOf('@');
        return at <= 0 ? "***" : value[..1] + "***" + value[at..];
    }

    private static string MaskPhone(string value) =>
        value.Length <= 4 ? "***" : new string('*', value.Length - 4) + value[^4..];
}
