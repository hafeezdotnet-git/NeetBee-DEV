using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using iTutor.Common.Notifications;

namespace iTutor.NotificationService.Notifications;

/// <summary>
/// Maps each notification type to its template name in dbo.EmailTemplates, and fills the placeholders
/// ({{Name}}, {{Code}}, {{Detail}} and so on) with the values sent by the caller.
/// </summary>
public static partial class EmailTemplateNames
{
    public static string For(NotificationType type) => type switch
    {
        NotificationType.Otp => "Sign-in code",
        NotificationType.RegistrationCode => "Registration code",
        NotificationType.RegistrationSuccess => "Registration success",
        NotificationType.LoginAlert => "Login alert",
        NotificationType.LogoutAlert => "Logout alert",
        NotificationType.PasswordReset => "Password reset",
        NotificationType.EnrollmentSuccess => "Enrollment success",
        NotificationType.PaymentSuccess => "Payment success",
        NotificationType.PaymentFailed => "Payment failed",
        NotificationType.LearningStatusUpdate => "Learning status update",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No email template for this notification type.")
    };

    public static IReadOnlyDictionary<string, string> ValuesFor(NotificationData data)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) values[key] = value;
        }

        Add("Name", data.Name);
        Add("Code", data.Code);
        Add("ExpiresInMinutes", data.ExpiresInMinutes?.ToString(CultureInfo.InvariantCulture));
        Add("CourseName", data.CourseName);
        Add("Amount", data.Amount?.ToString("N2", CultureInfo.InvariantCulture));
        Add("Currency", data.Currency ?? "INR");
        Add("Reference", data.Reference);
        Add("Reason", data.Reason);
        Add("LearningStatus", data.LearningStatus);
        Add("Detail", data.Detail);
        EmailLayout.AddSiteValues(values, data.Name);
        return values;
    }

    /// <summary>Fills {{placeholders}}. Values are HTML-encoded in bodies. Unknown placeholders become empty.</summary>
    public static string Fill(string text, IReadOnlyDictionary<string, string> values, bool encode) =>
        // Saved templates build links as "{{WebsiteUrl}}/Account/Login"; the address already ends with "/",
        // so drop the extra one: https://www.neetbee.com/Account/Login.
        Placeholder().Replace(text.Replace("{{WebsiteUrl}}/", "{{WebsiteUrl}}", StringComparison.OrdinalIgnoreCase), match =>
        {
            if (!values.TryGetValue(match.Groups[1].Value, out var value)) return string.Empty;
            return encode ? WebUtility.HtmlEncode(value) : value;
        });

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex Placeholder();
}
