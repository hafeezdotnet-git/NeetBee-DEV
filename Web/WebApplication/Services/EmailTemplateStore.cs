using Microsoft.Data.SqlClient;
using System.Data;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Reads and writes email templates in dbo.EmailTemplates.</summary>
public sealed class EmailTemplateStore(IConfiguration configuration, iTutor.Common.Caching.INeetBeeCache cache)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    /// <summary>Every template, most recently changed first (cached; cleared whenever a template changes).</summary>
    public Task<IReadOnlyList<EmailTemplateRow>> ListAsync(CancellationToken ct) =>
        cache.GetOrCreateAsync<IReadOnlyList<EmailTemplateRow>>(WebCacheKeys.EmailTemplates, LoadAllAsync, WebCacheKeys.SettingsLifetime, ct);

    private async Task<IReadOnlyList<EmailTemplateRow>> LoadAllAsync(CancellationToken ct)
    {
        const string sql = """
            SELECT Id, Name, Subject, HtmlContent, IsActive, CreatedBy, CreatedUtc, ModifiedBy, ModifiedUtc, SmsText
            FROM dbo.EmailTemplates
            ORDER BY COALESCE(ModifiedUtc, CreatedUtc) DESC, Id DESC;
            """;

        var rows = new List<EmailTemplateRow>();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new EmailTemplateRow(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetBoolean(4),
                reader.GetString(5),
                reader.GetDateTime(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : reader.GetDateTime(8),
                reader.IsDBNull(9) ? null : reader.GetString(9)));
        }
        return rows;
    }

    /// <summary>One template with its HTML and SMS text, or null when it does not exist (cached).</summary>
    public Task<EmailTemplateDetail?> GetAsync(int id, CancellationToken ct) =>
        cache.GetOrCreateAsync<EmailTemplateDetail?>(WebCacheKeys.EmailTemplate(id), c => LoadOneAsync(id, c), WebCacheKeys.SettingsLifetime, ct);

    private async Task<EmailTemplateDetail?> LoadOneAsync(int id, CancellationToken ct)
    {
        const string sql = """
            SELECT Id, Name, Subject, HtmlContent, SmsText
            FROM dbo.EmailTemplates
            WHERE Id = @Id;
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        return new EmailTemplateDetail(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetString(4));
    }

    /// <summary>Saves name, subject, HTML and SMS text. Throws SqlException 2601/2627 when the name is already used.</summary>
    public async Task<bool> UpdateAsync(int id, string name, string subject, string html, string? smsText, string modifiedBy, CancellationToken ct)
    {
        const string sql = """
            UPDATE dbo.EmailTemplates
            SET Name = @Name, Subject = @Subject, HtmlContent = @Html, SmsText = @Sms,
                ModifiedBy = @By, ModifiedUtc = SYSUTCDATETIME()
            WHERE Id = @Id;
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        command.Parameters.Add("@Name", SqlDbType.NVarChar, 100).Value = name;
        command.Parameters.Add("@Subject", SqlDbType.NVarChar, 200).Value = subject;
        command.Parameters.Add("@Html", SqlDbType.NVarChar, -1).Value = html;
        command.Parameters.Add("@Sms", SqlDbType.NVarChar, 320).Value = (object?)smsText ?? DBNull.Value;
        command.Parameters.Add("@By", SqlDbType.NVarChar, 64).Value = modifiedBy;
        var changed = await command.ExecuteNonQueryAsync(ct) > 0;
        await ForgetAsync(id, ct);
        return changed;
    }

    /// <summary>Adds a new template and returns its id. Throws SqlException 2601/2627 when the name is already used.</summary>
    public async Task<int> InsertAsync(string name, string subject, string html, string? smsText, string createdBy, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO dbo.EmailTemplates (Name, Subject, HtmlContent, SmsText, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (@Name, @Subject, @Html, @Sms, @By);
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Name", SqlDbType.NVarChar, 100).Value = name;
        command.Parameters.Add("@Subject", SqlDbType.NVarChar, 200).Value = subject;
        command.Parameters.Add("@Html", SqlDbType.NVarChar, -1).Value = html;
        command.Parameters.Add("@Sms", SqlDbType.NVarChar, 320).Value = (object?)smsText ?? DBNull.Value;
        command.Parameters.Add("@By", SqlDbType.NVarChar, 64).Value = createdBy;
        var newId = (int)(await command.ExecuteScalarAsync(ct))!;
        await ForgetAsync(newId, ct);
        return newId;
    }

    /// <summary>Turns a template on or off. Inactive templates are kept but not used for sending.</summary>
    public async Task<bool> SetActiveAsync(int id, bool active, CancellationToken ct)
    {
        const string sql = "UPDATE dbo.EmailTemplates SET IsActive = @Active WHERE Id = @Id;";

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        command.Parameters.Add("@Active", SqlDbType.Bit).Value = active;
        var changed = await command.ExecuteNonQueryAsync(ct) > 0;
        await ForgetAsync(id, ct);
        return changed;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        const string sql = "DELETE FROM dbo.EmailTemplates WHERE Id = @Id;";

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        var changed = await command.ExecuteNonQueryAsync(ct) > 0;
        await ForgetAsync(id, ct);
        return changed;
    }

    /// <summary>Clears the cached template list and the one template after a change.</summary>
    private async Task ForgetAsync(int id, CancellationToken ct)
    {
        await cache.RemoveAsync(WebCacheKeys.EmailTemplates, ct);
        await cache.RemoveAsync(WebCacheKeys.EmailTemplate(id), ct);
    }
}
