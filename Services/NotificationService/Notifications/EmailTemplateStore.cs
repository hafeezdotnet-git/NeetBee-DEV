using Microsoft.Data.SqlClient;
using System.Data;

namespace iTutor.NotificationService.Notifications;

/// <summary>A template from dbo.EmailTemplates (Admin > Message Templates): email subject and HTML, and the SMS/WhatsApp text.</summary>
public sealed record StoredEmailTemplate(string Subject, string HtmlContent, bool IsActive, string? SmsText);

/// <summary>Reads and adds email templates in the NEET_BEE database ("ConnectionStrings:NeetBee").</summary>
public sealed class EmailTemplateStore(IConfiguration configuration)
{
    private string ConnectionString =>
        configuration.GetConnectionString("NeetBee") is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException(
                "ConnectionStrings:NeetBee is empty. Set ConnectionStrings__NeetBee (user secrets, environment variable or launch profile) to the NEET_BEE database.");

    /// <summary>The template with this name (active or not), or null when it does not exist.</summary>
    public async Task<StoredEmailTemplate?> FindAsync(string name, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(
            "SELECT Subject, HtmlContent, IsActive, SmsText FROM dbo.EmailTemplates WHERE Name = @Name;", connection);
        command.Parameters.Add("@Name", SqlDbType.NVarChar, 100).Value = name;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;

        return new StoredEmailTemplate(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetBoolean(2),
            reader.IsDBNull(3) ? null : reader.GetString(3));
    }

    /// <summary>Adds a template unless one with the same name already exists.</summary>
    public async Task InsertIfMissingAsync(string name, string subject, string html, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand("""
            IF NOT EXISTS (SELECT 1 FROM dbo.EmailTemplates WHERE Name = @Name)
                INSERT INTO dbo.EmailTemplates (Name, Subject, HtmlContent, IsActive, CreatedBy)
                VALUES (@Name, @Subject, @Html, 1, N'system');
            """, connection);
        command.Parameters.Add("@Name", SqlDbType.NVarChar, 100).Value = name;
        command.Parameters.Add("@Subject", SqlDbType.NVarChar, 200).Value = subject;
        command.Parameters.Add("@Html", SqlDbType.NVarChar, -1).Value = html;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
