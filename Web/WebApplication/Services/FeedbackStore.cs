using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Member feedback with a star rating (dbo.UserFeedback, script 042).</summary>
public sealed class FeedbackStore(IConfiguration configuration)
{
    private const string FilterSql = """
        WHERE (@Rating IS NULL OR f.Rating = @Rating)
          AND (@Query = N'' OR u.UserName LIKE @Like ESCAPE N'\' OR u.Email LIKE @Like ESCAPE N'\'
               OR f.Category LIKE @Like ESCAPE N'\' OR f.Comment LIKE @Like ESCAPE N'\')
        """;

    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    public async Task AddAsync(int userId, int rating, string category, string? comment, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "INSERT INTO dbo.UserFeedback (UserId, Rating, Category, Comment) VALUES (@UserId, @Rating, @Category, @Comment);", connection);
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
        command.Parameters.Add("@Rating", SqlDbType.TinyInt).Value = (byte)rating;
        command.Parameters.Add("@Category", SqlDbType.NVarChar, 40).Value = category;
        command.Parameters.Add("@Comment", SqlDbType.NVarChar, FeedbackOptions.MaxCommentLength).Value = (object?)comment ?? DBNull.Value;
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>One page of feedback, newest first. A page past the end returns the last page.</summary>
    public async Task<FeedbackListView> ListAsync(string query, int? rating, int page, int pageSize, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);

        var stars = new int[5];
        int filtered;
        await using (var totals = new SqlCommand($"""
            SELECT Rating, COUNT(*) FROM dbo.UserFeedback GROUP BY Rating;

            SELECT COUNT(*) FROM dbo.UserFeedback f JOIN dbo.Users u ON u.Id = f.UserId
            {FilterSql};
            """, connection))
        {
            AddFilter(totals, query, rating);
            await using var reader = await totals.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                stars[reader.GetByte(0) - 1] = reader.GetInt32(1);
            await reader.NextResultAsync(ct);
            await reader.ReadAsync(ct);
            filtered = reader.GetInt32(0);
        }

        var pageCount = Math.Max(1, (int)Math.Ceiling(filtered / (double)pageSize));
        var current = Math.Clamp(page, 1, pageCount);

        var items = new List<FeedbackRow>();
        await using (var command = new SqlCommand($"""
            SELECT f.Id, u.UserName, u.Email, f.Rating, f.Category, f.Comment, f.CreatedUtc
            FROM dbo.UserFeedback f JOIN dbo.Users u ON u.Id = f.UserId
            {FilterSql}
            ORDER BY f.Id DESC
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
            """, connection))
        {
            AddFilter(command, query, rating);
            command.Parameters.Add("@Skip", SqlDbType.Int).Value = (current - 1) * pageSize;
            command.Parameters.Add("@Take", SqlDbType.Int).Value = pageSize;
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                items.Add(new FeedbackRow(
                    reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetByte(3),
                    reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetDateTime(6)));
            }
        }

        return new FeedbackListView
        {
            Items = items, StarCounts = stars, FilteredCount = filtered,
            Page = current, PageSize = pageSize, Query = query, Rating = rating
        };
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("DELETE FROM dbo.UserFeedback WHERE Id = @Id;", connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }

    private static void AddFilter(SqlCommand command, string query, int? rating)
    {
        // %, _ and [ typed in the search box are searched for as themselves.
        var escaped = query.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[");
        command.Parameters.Add("@Rating", SqlDbType.TinyInt).Value = rating is { } r ? (object)(byte)r : DBNull.Value;
        command.Parameters.Add("@Query", SqlDbType.NVarChar, 100).Value = query;
        command.Parameters.Add("@Like", SqlDbType.NVarChar, 210).Value = $"%{escaped}%";
    }
}
