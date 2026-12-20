using System.Data;
using System.Net;
using System.Text;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Sends the "user created" welcome emails, using the templates saved in Message Templates.</summary>
public sealed class UserCreatedEmailService(IConfiguration configuration, IEmailDeliveryClient delivery)
{
    /// <summary>Public address of the website, exactly as every email shows it (same as the notification service's EmailLayout).</summary>
    public const string WebsiteUrl = "https://www.neetbee.com/";

    /// <summary>A page of the website, e.g. Link("/Admin/Login") is https://www.neetbee.com/Admin/Login.</summary>
    public static string Link(string path) => WebsiteUrl + path.TrimStart('/');

    public const string AdminTemplate = "User created - Admin";
    public const string StaffTemplate = "User created - Staff";
    public const string SubAdminTemplate = "User created - Sub-admin";
    public const string EndUserTemplate = "User created - End user";

    public static string TemplateFor(string role) => role switch
    {
        "Admin" => AdminTemplate,
        "Staff" => StaffTemplate,
        _ => SubAdminTemplate
    };

    /// <summary>Fills the template's placeholders and sends it to one address. Values are HTML-encoded in the body.</summary>
    public async Task<EmailSendResult> SendAsync(string templateName, string toEmail, IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        var connectionString = configuration.GetConnectionString("NeetBee")
            ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

        string? subject = null;
        string? html = null;
        var active = false;

        await using (var connection = new SqlConnection(connectionString))
        {
            await connection.OpenAsync(ct);
            await using var command = new SqlCommand("SELECT Subject, HtmlContent, IsActive FROM dbo.EmailTemplates WHERE Name = @Name;", connection);
            command.Parameters.Add("@Name", SqlDbType.NVarChar, 100).Value = templateName;
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                subject = reader.GetString(0);
                html = reader.GetString(1);
                active = reader.GetBoolean(2);
            }
        }

        if (subject is null || html is null || !active)
            return new EmailSendResult(0, 1, $"The \"{templateName}\" message template is missing or inactive.");

        // The shared layout's links and footer values, so a template edited in Message Templates can use them too.
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["WebsiteUrl"] = WebsiteUrl,
            ["TermsUrl"] = WebsiteUrl,
            ["PrivacyUrl"] = WebsiteUrl,
            ["SupportEmail"] = "helpdesk@neetbee.com",
            ["Year"] = DateTime.UtcNow.Year.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        foreach (var (key, value) in values) all[key] = value;

        return await delivery.SendAsync(
            [toEmail],
            Render(subject, all, encode: false),
            Render(html, all, encode: true),
            ct);
    }

    private static string Render(string text, IReadOnlyDictionary<string, string> values, bool encode)
    {
        // "{{WebsiteUrl}}/page" would give a double slash, because the address already ends with "/".
        var sb = new StringBuilder(text.Replace("{{WebsiteUrl}}/", "{{WebsiteUrl}}", StringComparison.OrdinalIgnoreCase));
        foreach (var (key, value) in values)
        {
            sb.Replace("{{" + key + "}}", encode ? WebUtility.HtmlEncode(value) : value);
        }
        return sb.ToString();
    }
}
