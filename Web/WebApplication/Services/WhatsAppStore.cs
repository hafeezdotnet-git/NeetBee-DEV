using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>WhatsApp messages (dbo.WhatsAppMessages, script 027) and the users who have a mobile number.</summary>
public sealed class WhatsAppStore(IConfiguration configuration)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    public async Task SaveAsync(string waId, string direction, string body, string? messageId, string? status, string? sentBy, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "INSERT INTO dbo.WhatsAppMessages (WaId, Direction, Body, MessageId, Status, SentBy) VALUES (@WaId, @Direction, @Body, @MessageId, @Status, @SentBy);",
            connection);
        command.Parameters.Add("@WaId", SqlDbType.VarChar, 32).Value = waId;
        command.Parameters.Add("@Direction", SqlDbType.VarChar, 3).Value = direction;
        command.Parameters.Add("@Body", SqlDbType.NVarChar, -1).Value = body;
        command.Parameters.Add("@MessageId", SqlDbType.VarChar, 100).Value = (object?)messageId ?? DBNull.Value;
        command.Parameters.Add("@Status", SqlDbType.VarChar, 20).Value = (object?)status ?? DBNull.Value;
        command.Parameters.Add("@SentBy", SqlDbType.NVarChar, 100).Value = (object?)sentBy ?? DBNull.Value;
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Updates the delivery status (sent, delivered, read, failed) of a message we sent.</summary>
    public async Task UpdateStatusAsync(string messageId, string status, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "UPDATE dbo.WhatsAppMessages SET Status = @Status WHERE MessageId = @MessageId AND Direction = 'out';", connection);
        command.Parameters.Add("@Status", SqlDbType.VarChar, 20).Value = status;
        command.Parameters.Add("@MessageId", SqlDbType.VarChar, 100).Value = messageId;
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>The newest messages first.</summary>
    public async Task<IReadOnlyList<WhatsAppMessageRow>> RecentAsync(int limit, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "SELECT TOP (@Limit) Id, WaId, Direction, Body, Status, SentBy, CreatedAt FROM dbo.WhatsAppMessages ORDER BY CreatedAt DESC, Id DESC;",
            connection);
        command.Parameters.Add("@Limit", SqlDbType.Int).Value = limit;

        var rows = new List<WhatsAppMessageRow>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new WhatsAppMessageRow(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetDateTime(6)));
        }
        return rows;
    }

    /// <summary>Active users with a mobile number, by name.</summary>
    public async Task<IReadOnlyList<WhatsAppRecipient>> RecipientsAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "SELECT Id, UserName, LTRIM(RTRIM(MobileNumber)) FROM dbo.Users WHERE IsActive = 1 AND MobileNumber IS NOT NULL AND LTRIM(RTRIM(MobileNumber)) <> N'' ORDER BY UserName;",
            connection);

        var recipients = new List<WhatsAppRecipient>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            recipients.Add(new WhatsAppRecipient(reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
        }
        return recipients;
    }
}
