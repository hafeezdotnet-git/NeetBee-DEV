using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>
/// Admin > Plans & Offers > Payments: member search (have they paid?), the payment list, recording a payment
/// received outside the site, and the data for reports. Reads dbo.PaymentTransactions, dbo.Users, dbo.UserPlans
/// and dbo.PaymentPlans (Database\049_payments_admin.sql).
/// </summary>
public sealed class PaymentAdminStore(IConfiguration configuration)
{
    public const int MaxRows = 500;
    public static readonly TimeSpan India = TimeSpan.FromHours(5.5);

    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    // The plan running now for a member: the highest one (by Payment Plans order) that has started and not ended.
    private const string CurrentPlanApply = """
        OUTER APPLY (
            SELECT TOP (1) up.PlanCode, pp.Name AS PlanName, up.ExpiresAt
            FROM dbo.UserPlans up
            JOIN dbo.PaymentPlans pp ON pp.PlanKey = up.PlanCode
            WHERE up.UserId = u.Id AND up.StartsAt <= SYSUTCDATETIME() AND (up.ExpiresAt IS NULL OR up.ExpiresAt > SYSUTCDATETIME())
            ORDER BY pp.SortOrder DESC, up.ExpiresAt DESC
        ) cp
        OUTER APPLY (
            SELECT COUNT(*) AS PaymentCount, ISNULL(SUM(t.Amount), 0) AS TotalPaid, MAX(COALESCE(t.PaidAt, t.CompletedAt, t.CreatedAt)) AS LastPaid
            FROM dbo.PaymentTransactions t WHERE t.UserId = u.Id AND t.Status = 'success'
        ) pay
        """;

    private const string MemberColumns = """
        u.Id, u.UserName, u.Email, u.MobileNumber, LTRIM(RTRIM(CONCAT(u.FirstName, ' ', u.LastName))), u.IsActive,
        pay.PaymentCount, pay.TotalPaid, pay.LastPaid, cp.PlanCode, cp.PlanName, cp.ExpiresAt
        """;

    /// <summary>Members whose user name, email, mobile or name contains the text, or whose id it is (up to 25).</summary>
    public async Task<IReadOnlyList<PaymentMember>> SearchMembersAsync(string text, CancellationToken ct)
    {
        var sql = $"""
            SELECT TOP (25) {MemberColumns}
            FROM dbo.Users u
            {CurrentPlanApply}
            WHERE u.UserName LIKE @Like OR u.Email LIKE @Like OR u.MobileNumber LIKE @Like
               OR CONCAT(u.FirstName, ' ', u.LastName) LIKE @Like OR u.Id = @Id
            ORDER BY CASE WHEN u.Email = @Text OR u.UserName = @Text OR u.MobileNumber = @Text THEN 0 ELSE 1 END, u.UserName;
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Like", SqlDbType.NVarChar, 300).Value = "%" + EscapeLike(text) + "%";
        command.Parameters.Add("@Text", SqlDbType.NVarChar, 256).Value = text;
        command.Parameters.Add("@Id", SqlDbType.Int).Value = int.TryParse(text, out var id) ? id : -1;
        return await ReadMembersAsync(command, ct);
    }

    public async Task<PaymentMember?> GetMemberAsync(int userId, CancellationToken ct)
    {
        var sql = $"SELECT {MemberColumns} FROM dbo.Users u {CurrentPlanApply} WHERE u.Id = @Id;";
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = userId;
        return (await ReadMembersAsync(command, ct)).FirstOrDefault();
    }

    /// <summary>Exactly one member by email, user name, mobile number or id; null when none or several match.</summary>
    public async Task<PaymentMember?> FindMemberExactAsync(string text, CancellationToken ct)
    {
        text = text.Trim();
        var sql = $"""
            SELECT TOP (2) {MemberColumns}
            FROM dbo.Users u
            {CurrentPlanApply}
            WHERE u.Email = @Text OR u.UserName = @Text OR u.MobileNumber = @Text OR u.Id = @Id;
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Text", SqlDbType.NVarChar, 256).Value = text;
        command.Parameters.Add("@Id", SqlDbType.Int).Value = int.TryParse(text, out var id) ? id : -1;
        var found = await ReadMembersAsync(command, ct);
        return found.Count == 1 ? found[0] : null;
    }

    /// <summary>Payments matching the filter, newest first (at most <see cref="MaxRows"/> + 1, so the caller can tell there are more).</summary>
    public async Task<IReadOnlyList<PaymentRow>> ListAsync(PaymentFilter filter, int maxRows, CancellationToken ct)
    {
        var where = new List<string>();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand { Connection = connection };

        if (filter.UserId is { } userId)
        {
            where.Add("t.UserId = @UserId");
            command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
        }
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            where.Add("(u.UserName LIKE @Like OR u.Email LIKE @Like OR u.MobileNumber LIKE @Like OR CONCAT(u.FirstName, ' ', u.LastName) LIKE @Like OR t.GatewayReference LIKE @Like OR CAST(t.Id AS varchar(20)) = @Text)");
            command.Parameters.Add("@Like", SqlDbType.NVarChar, 300).Value = "%" + EscapeLike(filter.Search.Trim()) + "%";
            command.Parameters.Add("@Text", SqlDbType.NVarChar, 100).Value = filter.Search.Trim();
        }
        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            where.Add("t.Status = @Status");
            command.Parameters.Add("@Status", SqlDbType.VarChar, 20).Value = filter.Status;
        }
        if (!string.IsNullOrWhiteSpace(filter.Plan))
        {
            where.Add("t.PlanCode = @Plan");
            command.Parameters.Add("@Plan", SqlDbType.NVarChar, 20).Value = filter.Plan;
        }
        if (!string.IsNullOrWhiteSpace(filter.Method))
        {
            where.Add("t.Method = @Method");
            command.Parameters.Add("@Method", SqlDbType.VarChar, 20).Value = filter.Method;
        }
        // India dates -> UTC range on the date the money was received (or the attempt, for unpaid ones).
        if (filter.From is { } from)
        {
            where.Add("COALESCE(t.PaidAt, t.CreatedAt) >= @From");
            command.Parameters.Add("@From", SqlDbType.DateTime2).Value = from.ToDateTime(TimeOnly.MinValue) - India;
        }
        if (filter.To is { } to)
        {
            where.Add("COALESCE(t.PaidAt, t.CreatedAt) < @To");
            command.Parameters.Add("@To", SqlDbType.DateTime2).Value = to.AddDays(1).ToDateTime(TimeOnly.MinValue) - India;
        }

        command.Parameters.Add("@Max", SqlDbType.Int).Value = maxRows;
        command.CommandText = $"""
            SELECT TOP (@Max)
                t.Id, t.UserId, u.UserName, u.Email, u.MobileNumber, LTRIM(RTRIM(CONCAT(u.FirstName, ' ', u.LastName))),
                t.PlanCode, pp.Name, t.Amount, t.Currency, t.Method, t.MethodDetail, t.Status, t.Description, t.Gateway,
                t.GatewayReference, t.FailureReason, t.CreatedAt, COALESCE(t.PaidAt, CASE WHEN t.Status = 'success' THEN t.CompletedAt END),
                t.RecordedBy, t.Notes, up.StartsAt, up.ExpiresAt
            FROM dbo.PaymentTransactions t
            JOIN dbo.Users u ON u.Id = t.UserId
            LEFT JOIN dbo.PaymentPlans pp ON pp.PlanKey = t.PlanCode
            LEFT JOIN dbo.UserPlans up ON up.Id = t.UserPlanId
            {(where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "")}
            ORDER BY COALESCE(t.PaidAt, t.CreatedAt) DESC, t.Id DESC;
            """;

        var rows = new List<PaymentRow>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new PaymentRow(
                reader.GetInt64(0), reader.GetInt32(1), reader.GetString(2), reader.GetString(3), Str(reader, 4), NullIfEmpty(Str(reader, 5)),
                Str(reader, 6), Str(reader, 7), reader.GetDecimal(8), reader.GetString(9).Trim(), reader.GetString(10), Str(reader, 11),
                reader.GetString(12), Str(reader, 13), reader.GetString(14), Str(reader, 15), Str(reader, 16),
                reader.GetDateTime(17), Date(reader, 18), Str(reader, 19), Str(reader, 20), Date(reader, 21), Date(reader, 22)));
        }
        return rows;
    }

    public async Task<PaymentSummary> SummaryAsync(CancellationToken ct)
    {
        const string sql = """
            SELECT ISNULL(SUM(CASE WHEN Status = 'success' THEN Amount END), 0),
                   COUNT(CASE WHEN Status = 'success' THEN 1 END),
                   COUNT(DISTINCT CASE WHEN Status = 'success' THEN UserId END),
                   ISNULL(SUM(CASE WHEN Status = 'success' AND COALESCE(PaidAt, CompletedAt, CreatedAt) >= @MonthStart THEN Amount END), 0),
                   COUNT(CASE WHEN Status = 'failed' THEN 1 END)
            FROM dbo.PaymentTransactions;
            """;
        var nowIndia = DateTime.UtcNow + India;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@MonthStart", SqlDbType.DateTime2).Value = new DateTime(nowIndia.Year, nowIndia.Month, 1) - India;
        await using var reader = await command.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return new PaymentSummary(reader.GetDecimal(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetDecimal(3), reader.GetInt32(4));
    }

    /// <summary>True when a payment with this reference (UTR, cheque number...) is already recorded.</summary>
    public async Task<bool> ReferenceExistsAsync(string reference, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.PaymentTransactions WHERE GatewayReference = @Ref AND Status = 'success';", connection);
        command.Parameters.Add("@Ref", SqlDbType.VarChar, 100).Value = reference;
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct)) > 0;
    }

    /// <summary>
    /// Records money received outside the site and gives the member the plan from <paramref name="paidUtc"/> until
    /// <paramref name="validUntilUtc"/> (null = no end date). Both rows are written in one transaction. Returns the payment id.
    /// </summary>
    public async Task<long> RecordAsync(
        int userId, PaymentPlanRow plan, decimal amount, string method, string? reference, DateTime paidUtc, DateTime? validUntilUtc,
        string? notes, string actor, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        int userPlanId;
        await using (var grant = new SqlCommand("""
            INSERT INTO dbo.UserPlans (UserId, PlanCode, StartsAt, ExpiresAt) VALUES (@UserId, @Plan, @Starts, @Expires);
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """, connection, transaction))
        {
            grant.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
            grant.Parameters.Add("@Plan", SqlDbType.VarChar, 20).Value = plan.Key;
            grant.Parameters.Add("@Starts", SqlDbType.DateTime2).Value = paidUtc;
            grant.Parameters.Add("@Expires", SqlDbType.DateTime2).Value = (object?)validUntilUtc ?? DBNull.Value;
            userPlanId = Convert.ToInt32(await grant.ExecuteScalarAsync(ct));
        }

        long paymentId;
        await using (var pay = new SqlCommand("""
            INSERT INTO dbo.PaymentTransactions
                (UserId, Amount, Currency, Method, Status, Description, MethodDetail, Gateway, GatewayReference,
                 CreatedAt, UpdatedAt, CompletedAt, PlanCode, PaidAt, RecordedBy, Notes, UserPlanId)
            VALUES
                (@UserId, @Amount, 'INR', @Method, 'success', @Description, @Detail, 'manual', @Ref,
                 SYSUTCDATETIME(), SYSUTCDATETIME(), SYSUTCDATETIME(), @Plan, @PaidAt, @By, @Notes, @UserPlanId);
            SELECT CAST(SCOPE_IDENTITY() AS bigint);
            """, connection, transaction))
        {
            pay.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
            pay.Parameters.Add(new SqlParameter("@Amount", SqlDbType.Decimal) { Precision = 12, Scale = 2, Value = amount });
            pay.Parameters.Add("@Method", SqlDbType.VarChar, 20).Value = method;
            pay.Parameters.Add("@Description", SqlDbType.NVarChar, 200).Value = $"{plan.Name} plan";
            pay.Parameters.Add("@Detail", SqlDbType.NVarChar, 64).Value = $"Recorded by admin ({PaymentLabels.Method(method)})";
            pay.Parameters.Add("@Ref", SqlDbType.VarChar, 100).Value = (object?)reference ?? DBNull.Value;
            pay.Parameters.Add("@Plan", SqlDbType.NVarChar, 20).Value = plan.Key;
            pay.Parameters.Add("@PaidAt", SqlDbType.DateTime2).Value = paidUtc;
            pay.Parameters.Add("@By", SqlDbType.NVarChar, 100).Value = actor;
            pay.Parameters.Add("@Notes", SqlDbType.NVarChar, 400).Value = (object?)notes ?? DBNull.Value;
            pay.Parameters.Add("@UserPlanId", SqlDbType.Int).Value = userPlanId;
            paymentId = Convert.ToInt64(await pay.ExecuteScalarAsync(ct));
        }

        await transaction.CommitAsync(ct);
        return paymentId;
    }

    private static async Task<IReadOnlyList<PaymentMember>> ReadMembersAsync(SqlCommand command, CancellationToken ct)
    {
        var list = new List<PaymentMember>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new PaymentMember(
                reader.GetInt32(0), reader.GetString(1), reader.GetString(2), Str(reader, 3), NullIfEmpty(Str(reader, 4)), reader.GetBoolean(5),
                reader.GetInt32(6), reader.GetDecimal(7), Date(reader, 8), Str(reader, 9), Str(reader, 10), Date(reader, 11)));
        }
        return list;
    }

    private static string? Str(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetValue(i).ToString();
    private static DateTime? Date(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDateTime(i);
    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string EscapeLike(string s) => s.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
}
