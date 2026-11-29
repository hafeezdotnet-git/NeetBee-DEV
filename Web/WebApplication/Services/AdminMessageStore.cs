using Microsoft.Data.SqlClient;
using System.Data;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Reads the Users table and stores every admin message in the NEET_BEE database.</summary>
public sealed class AdminMessageStore(IConfiguration configuration, ILogger<AdminMessageStore> logger)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    /// <summary>Email (when the text has @) or mobile digits. At most 10 matches.</summary>
    public async Task<IReadOnlyList<UserMatch>> SearchUsersAsync(string query, CancellationToken ct)
    {
        var text = query.Trim();
        var isEmail = text.Contains('@');
        var email = text.ToLowerInvariant();
        var digits = new string(text.Where(char.IsDigit).ToArray());
        if (!isEmail && digits.Length == 0)
            return [];

        const string sql = """
            SELECT TOP (10) Id, UserName, Email, MobileNumber
            FROM dbo.Users
            WHERE (@IsEmail = 1 AND Email = @Email) OR (@IsEmail = 0 AND MobileNumber = @Digits)
            ORDER BY Id;
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@IsEmail", SqlDbType.Bit).Value = isEmail;
        command.Parameters.Add("@Email", SqlDbType.NVarChar, 256).Value = email;
        command.Parameters.Add("@Digits", SqlDbType.NVarChar, 20).Value = digits;
        return await ReadUsersAsync(command, ct);
    }

    public async Task<IReadOnlyList<UserMatch>> UsersByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
            return [];

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        var names = new List<string>();
        await using var command = new SqlCommand { Connection = connection };
        var i = 0;
        foreach (var id in ids)
        {
            var name = "@Id" + i++;
            names.Add(name);
            command.Parameters.Add(name, SqlDbType.Int).Value = id;
        }
        command.CommandText = $"SELECT Id, UserName, Email, MobileNumber FROM dbo.Users WHERE Id IN ({string.Join(",", names)}) ORDER BY Id;";
        return await ReadUsersAsync(command, ct);
    }

    public async Task<IReadOnlyList<UserMatch>> AllActiveUsersAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("SELECT Id, UserName, Email, MobileNumber FROM dbo.Users WHERE IsActive = 1 ORDER BY Id;", connection);
        return await ReadUsersAsync(command, ct);
    }

    public async Task<int> ActiveUserCountAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.Users WHERE IsActive = 1;", connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    /// <summary>Stores one send: a batch row and one recipient row per user, in a single transaction.</summary>
    public async Task<long> SaveBatchAsync(string audience, string subject, string body, string sentBy, IReadOnlyList<UserMatch> recipients, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        long batchId;
        await using (var insertBatch = new SqlCommand(
            "INSERT INTO dbo.AdminMessageBatches (Audience, Subject, Body, SentBy, RecipientCount) OUTPUT INSERTED.Id VALUES (@Audience, @Subject, @Body, @SentBy, @Count);",
            connection, transaction))
        {
            insertBatch.Parameters.Add("@Audience", SqlDbType.VarChar, 16).Value = audience;
            insertBatch.Parameters.Add("@Subject", SqlDbType.NVarChar, 150).Value = subject;
            insertBatch.Parameters.Add("@Body", SqlDbType.NVarChar, -1).Value = body;
            insertBatch.Parameters.Add("@SentBy", SqlDbType.NVarChar, 64).Value = sentBy;
            insertBatch.Parameters.Add("@Count", SqlDbType.Int).Value = recipients.Count;
            batchId = Convert.ToInt64(await insertBatch.ExecuteScalarAsync(ct));
        }

        await using (var insertRecipient = new SqlCommand(
            "INSERT INTO dbo.AdminMessageRecipients (BatchId, UserId, UserName, Email) VALUES (@BatchId, @UserId, @UserName, @Email);",
            connection, transaction))
        {
            var pBatch = insertRecipient.Parameters.Add("@BatchId", SqlDbType.BigInt);
            var pUser = insertRecipient.Parameters.Add("@UserId", SqlDbType.Int);
            var pName = insertRecipient.Parameters.Add("@UserName", SqlDbType.NVarChar, 64);
            var pEmail = insertRecipient.Parameters.Add("@Email", SqlDbType.NVarChar, 256);
            pBatch.Value = batchId;
            foreach (var r in recipients)
            {
                pUser.Value = r.Id;
                pName.Value = r.UserName;
                pEmail.Value = r.Email;
                await insertRecipient.ExecuteNonQueryAsync(ct);
            }
        }

        await transaction.CommitAsync(ct);
        return batchId;
    }

    public async Task<IReadOnlyList<BatchSummary>> RecentBatchesAsync(int take, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "SELECT TOP (@Take) Id, Audience, Subject, RecipientCount, SentBy, CreatedUtc FROM dbo.AdminMessageBatches ORDER BY CreatedUtc DESC, Id DESC;",
            connection);
        command.Parameters.Add("@Take", SqlDbType.Int).Value = take;

        var list = new List<BatchSummary>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new BatchSummary(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.GetInt32(3), reader.GetString(4), reader.GetDateTime(5)));
        }
        return list;
    }

    /// <summary>Messages sent to one student, newest first. Empty if the tables are not there yet.</summary>
    public async Task<IReadOnlyList<AdminInboxMessage>> ForUserAsync(string userName, int take, CancellationToken ct)
    {
        try
        {
            await using var connection = new SqlConnection(ConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new SqlCommand(
                @"SELECT TOP (@Take) b.Id, b.Subject, b.Body, b.SentBy, b.CreatedUtc
                  FROM dbo.AdminMessageRecipients r
                  JOIN dbo.AdminMessageBatches b ON b.Id = r.BatchId
                  WHERE r.UserName = @UserName
                  ORDER BY b.CreatedUtc DESC, b.Id DESC;",
                connection);
            command.Parameters.Add("@Take", SqlDbType.Int).Value = take;
            command.Parameters.Add("@UserName", SqlDbType.NVarChar, 64).Value = userName;

            var list = new List<AdminInboxMessage>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                list.Add(new AdminInboxMessage(
                    reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                    reader.GetString(3), reader.GetDateTime(4)));
            }
            return list;
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Admin messages unavailable for {UserName}; run 012_admin_messages.sql.", userName);
            return Array.Empty<AdminInboxMessage>();
        }
    }

    /// <summary>Looks up users by user name in one query, for the inbox's email and mobile columns.</summary>
    public async Task<IReadOnlyDictionary<string, UserMatch>> ByUserNamesAsync(IReadOnlyCollection<string> userNames, CancellationToken ct)
    {
        var result = new Dictionary<string, UserMatch>(StringComparer.OrdinalIgnoreCase);
        var names = userNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0)
            return result;

        var placeholders = string.Join(",", names.Select((_, i) => $"@N{i}"));
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            $"SELECT Id, UserName, Email, MobileNumber FROM dbo.Users WHERE UserName IN ({placeholders});",
            connection);
        for (var i = 0; i < names.Count; i++)
            command.Parameters.Add($"@N{i}", SqlDbType.NVarChar, 100).Value = names[i];

        foreach (var user in await ReadUsersAsync(command, ct))
            result[user.UserName] = user;
        return result;
    }

    /// <summary>Message batches sent to users, newest first, with an optional filter and paging.</summary>
    public async Task<(IReadOnlyList<SentBatch> Items, int Total)> SearchBatchesAsync(
        string? query, string? audience, DateTime? since, int page, int pageSize, CancellationToken ct)
    {
        var text = (query ?? string.Empty).Trim();
        var pattern = text.Length == 0 ? null : "%" + text.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";

        const string sql = """
            SELECT Id, Audience, Subject, Body, RecipientCount, SentBy, CreatedUtc, COUNT(*) OVER () AS TotalCount
            FROM dbo.AdminMessageBatches
            WHERE (@Audience IS NULL OR Audience = @Audience)
              AND (@Since IS NULL OR CreatedUtc >= @Since)
              AND (@Pattern IS NULL OR Subject LIKE @Pattern OR Body LIKE @Pattern OR SentBy LIKE @Pattern)
            ORDER BY CreatedUtc DESC, Id DESC
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Audience", SqlDbType.VarChar, 10).Value = (object?)audience ?? DBNull.Value;
        command.Parameters.Add("@Since", SqlDbType.DateTime2).Value = (object?)since ?? DBNull.Value;
        command.Parameters.Add("@Pattern", SqlDbType.NVarChar, 210).Value = (object?)pattern ?? DBNull.Value;
        command.Parameters.Add("@Skip", SqlDbType.Int).Value = Math.Max(0, (page - 1) * pageSize);
        command.Parameters.Add("@Take", SqlDbType.Int).Value = pageSize;

        var items = new List<SentBatch>();
        var total = 0;
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            total = reader.GetInt32(7);
            items.Add(new SentBatch(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetInt32(4), reader.GetString(5), reader.GetDateTime(6)));
        }
        return (items, total);
    }

    /// <summary>Totals for the Sent Messages cards.</summary>
    public async Task<SentStats> BatchStatsAsync(CancellationToken ct)
    {
        var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        const string sql = """
            SELECT (SELECT COUNT(*) FROM dbo.AdminMessageBatches),
                   (SELECT COUNT(DISTINCT UserId) FROM dbo.AdminMessageRecipients),
                   (SELECT COUNT(*) FROM dbo.AdminMessageBatches WHERE CreatedUtc >= @MonthStart);
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@MonthStart", SqlDbType.DateTime2).Value = monthStart;
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return new SentStats(0, 0, 0);
        return new SentStats(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2));
    }

    /// <summary>Deletes sent batches and their recipient rows. Students stop seeing those messages.</summary>
    public async Task<int> DeleteBatchesAsync(IReadOnlyCollection<long> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
            return 0;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        using var deleteRecipients = new SqlCommand("DELETE FROM dbo.AdminMessageRecipients WHERE BatchId = @Id;", connection, tx);
        using var deleteBatch = new SqlCommand("DELETE FROM dbo.AdminMessageBatches WHERE Id = @Id;", connection, tx);
        var recipientId = deleteRecipients.Parameters.Add("@Id", SqlDbType.BigInt);
        var batchId = deleteBatch.Parameters.Add("@Id", SqlDbType.BigInt);

        var removed = 0;
        foreach (var id in ids.Distinct())
        {
            recipientId.Value = id;
            batchId.Value = id;
            await deleteRecipients.ExecuteNonQueryAsync(ct);
            removed += await deleteBatch.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return removed;
    }

    /// <summary>Records a file attached to a sent message batch.</summary>
    public async Task AddAttachmentAsync(long batchId, string fileName, string storedName, string contentType, long sizeBytes, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "INSERT INTO dbo.AdminMessageAttachments (BatchId, FileName, StoredName, ContentType, SizeBytes) VALUES (@BatchId, @FileName, @StoredName, @ContentType, @SizeBytes);",
            connection);
        command.Parameters.Add("@BatchId", SqlDbType.BigInt).Value = batchId;
        command.Parameters.Add("@FileName", SqlDbType.NVarChar, 260).Value = fileName;
        command.Parameters.Add("@StoredName", SqlDbType.VarChar, 80).Value = storedName;
        command.Parameters.Add("@ContentType", SqlDbType.VarChar, 100).Value = contentType;
        command.Parameters.Add("@SizeBytes", SqlDbType.BigInt).Value = sizeBytes;
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<IReadOnlyList<UserMatch>> ReadUsersAsync(SqlCommand command, CancellationToken ct)
    {
        var list = new List<UserMatch>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new UserMatch(
                reader.GetInt32(0), reader.GetString(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3)));
        }
        return list;
    }
}
