using Microsoft.Data.SqlClient;
using System.Data;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Finds the users who can receive an email from the Email to Users page.</summary>
public sealed class EmailRecipientStore(IConfiguration configuration)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    private const string HasEmail = "Email IS NOT NULL AND LTRIM(RTRIM(Email)) <> ''";

    public async Task<int> ActiveCountAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand($"SELECT COUNT(*) FROM dbo.Users WHERE IsActive = 1 AND {HasEmail};", connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    /// <summary>Every active user with an email address. This is what "send to all" uses.</summary>
    public async Task<IReadOnlyList<EmailRecipient>> AllActiveAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand($"SELECT Id, UserName, Email FROM dbo.Users WHERE IsActive = 1 AND {HasEmail} ORDER BY Id;", connection);
        return await ReadAsync(command, ct);
    }

    /// <summary>The users picked on the page, by id.</summary>
    public async Task<IReadOnlyList<EmailRecipient>> ByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand { Connection = connection };
        var names = new List<string>();
        var index = 0;
        foreach (var id in ids.Distinct())
        {
            var name = "@id" + index++;
            names.Add(name);
            command.Parameters.Add(name, SqlDbType.Int).Value = id;
        }
        command.CommandText = $"SELECT Id, UserName, Email FROM dbo.Users WHERE Id IN ({string.Join(", ", names)}) AND {HasEmail} ORDER BY Id;";
        return await ReadAsync(command, ct);
    }

    /// <summary>Search by user name, email or mobile number. At most 20 matches.</summary>
    public async Task<IReadOnlyList<EmailRecipient>> SearchAsync(string text, CancellationToken ct)
    {
        const string sql = """
            SELECT TOP (20) Id, UserName, Email
            FROM dbo.Users
            WHERE (UserName LIKE @Q OR Email LIKE @Q OR MobileNumber LIKE @Q) AND
                  Email IS NOT NULL AND LTRIM(RTRIM(Email)) <> ''
            ORDER BY UserName;
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Q", SqlDbType.NVarChar, 130).Value = "%" + text.Replace("%", "[%]").Replace("_", "[_]") + "%";
        return await ReadAsync(command, ct);
    }

    private static async Task<IReadOnlyList<EmailRecipient>> ReadAsync(SqlCommand command, CancellationToken ct)
    {
        var list = new List<EmailRecipient>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new EmailRecipient(reader.GetInt32(0), reader.GetString(1), reader.GetString(2).Trim()));
        }
        return list;
    }
}
