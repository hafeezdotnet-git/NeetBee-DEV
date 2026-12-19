using Microsoft.Data.SqlClient;
using System.Data;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Reads and writes the admin logins in dbo.AdminSubUsers.</summary>
public sealed class AdminSubUserStore(IConfiguration configuration)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    public async Task<IReadOnlyList<AdminSubUserRow>> ListAsync(CancellationToken ct)
    {
        const string sql = """
            SELECT Id, UserName, Email, Role, CanResetPassword, CanMessages, CanEmailUsers, IsActive, CreatedBy, CreatedUtc
            FROM dbo.AdminSubUsers
            ORDER BY UserName;
            """;

        var rows = new List<AdminSubUserRow>();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new AdminSubUserRow(
                reader.GetInt32(0), reader.GetString(1), reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                reader.GetString(3), reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6),
                reader.GetBoolean(7), reader.GetString(8), reader.GetDateTime(9)));
        }
        return rows;
    }

    public async Task<AdminSubUserLogin?> FindForLoginAsync(string userName, CancellationToken ct)
    {
        const string sql = """
            SELECT Id, UserName, PasswordHash, Role, CanResetPassword, CanMessages, CanEmailUsers, IsActive, Email
            FROM dbo.AdminSubUsers
            WHERE UserName = @UserName;
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@UserName", SqlDbType.NVarChar, 64).Value = userName;
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        return new AdminSubUserLogin(
            reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
            reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6), reader.GetBoolean(7),
            reader.IsDBNull(8) ? "" : reader.GetString(8));
    }

    /// <summary>Adds a user. Throws SqlException 2601/2627 when the user name is taken.</summary>
    public async Task CreateAsync(string userName, string email, string passwordHash, string role,
        bool canReset, bool canMessages, bool canEmail, string createdBy, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO dbo.AdminSubUsers (UserName, Email, PasswordHash, Role, CanResetPassword, CanMessages, CanEmailUsers, CreatedBy)
            VALUES (@UserName, @Email, @Hash, @Role, @Reset, @Messages, @EmailUsers, @By);
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@UserName", SqlDbType.NVarChar, 64).Value = userName;
        command.Parameters.Add("@Email", SqlDbType.NVarChar, 254).Value = email;
        command.Parameters.Add("@Hash", SqlDbType.NVarChar, 256).Value = passwordHash;
        command.Parameters.Add("@Role", SqlDbType.NVarChar, 16).Value = role;
        command.Parameters.Add("@Reset", SqlDbType.Bit).Value = canReset;
        command.Parameters.Add("@Messages", SqlDbType.Bit).Value = canMessages;
        command.Parameters.Add("@EmailUsers", SqlDbType.Bit).Value = canEmail;
        command.Parameters.Add("@By", SqlDbType.NVarChar, 64).Value = createdBy;
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> UpdatePasswordHashAsync(int id, string passwordHash, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("UPDATE dbo.AdminSubUsers SET PasswordHash = @Hash WHERE Id = @Id;", connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        command.Parameters.Add("@Hash", SqlDbType.NVarChar, 512).Value = passwordHash;
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<bool> SetActiveAsync(int id, bool active, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("UPDATE dbo.AdminSubUsers SET IsActive = @Active WHERE Id = @Id;", connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        command.Parameters.Add("@Active", SqlDbType.Bit).Value = active;
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("DELETE FROM dbo.AdminSubUsers WHERE Id = @Id;", connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }
}
