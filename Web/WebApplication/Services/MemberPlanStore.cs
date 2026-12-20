using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>The plans one member has been enrolled in (dbo.UserPlans), newest first, with the payment that bought each.</summary>
public sealed class MemberPlanStore(IConfiguration configuration)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    public async Task<IReadOnlyList<EnrolledPlan>> EnrolledAsync(int userId, CancellationToken ct)
    {
        // PaymentTransactions.UserPlanId comes from Database\049_payments_admin.sql.
        const string sql = """
            SELECT up.Id, up.PlanCode, COALESCE(pp.Name, up.PlanCode) AS PlanName, up.StartsAt, up.ExpiresAt,
                   pay.Id AS PaymentId, pay.Amount
            FROM dbo.UserPlans up
            LEFT JOIN dbo.PaymentPlans pp ON pp.PlanKey = up.PlanCode
            OUTER APPLY (SELECT TOP (1) t.Id, t.Amount FROM dbo.PaymentTransactions t
                         WHERE t.UserPlanId = up.Id AND t.UserId = up.UserId ORDER BY t.Id DESC) pay
            WHERE up.UserId = @UserId
            ORDER BY up.StartsAt DESC, up.Id DESC;
            """;
        var rows = new List<EnrolledPlan>();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@UserId", SqlDbType.Int) { Value = userId });
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new EnrolledPlan(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                DateTime.SpecifyKind(reader.GetDateTime(3), DateTimeKind.Utc),
                reader.IsDBNull(4) ? null : DateTime.SpecifyKind(reader.GetDateTime(4), DateTimeKind.Utc),
                reader.IsDBNull(5) ? null : reader.GetInt64(5),
                reader.IsDBNull(6) ? null : reader.GetDecimal(6)));
        }
        return rows;
    }
}
