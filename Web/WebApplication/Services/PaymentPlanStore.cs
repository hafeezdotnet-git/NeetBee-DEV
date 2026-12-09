using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Reads and writes payment plans in dbo.PaymentPlans (Database\035_payment_plans.sql).</summary>
public sealed class PaymentPlanStore(IConfiguration configuration, iTutor.Common.Caching.INeetBeeCache cache)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    private const string SelectColumns = """
        SELECT PlanKey, Name, Subtitle, HeaderText, OldPriceRupees, PriceRupees, IsFeatured, Features, UpgradeToKey, SortOrder
        FROM dbo.PaymentPlans
        """;

    /// <summary>Every plan in display order (cached; cleared whenever a plan is saved).</summary>
    public Task<IReadOnlyList<PaymentPlanRow>> ListAsync(CancellationToken ct) =>
        cache.GetOrCreateAsync<IReadOnlyList<PaymentPlanRow>>(WebCacheKeys.PaymentPlans, LoadAllAsync, WebCacheKeys.SettingsLifetime, ct);

    private async Task<IReadOnlyList<PaymentPlanRow>> LoadAllAsync(CancellationToken ct)
    {
        var rows = new List<PaymentPlanRow>();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(SelectColumns + " ORDER BY SortOrder, PlanKey;", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) rows.Add(Read(reader));
        return rows;
    }

    /// <summary>One plan by key, or null when it does not exist (from the cached list).</summary>
    public async Task<PaymentPlanRow?> GetAsync(string key, CancellationToken ct) =>
        (await ListAsync(ct)).FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Updates the editable fields of one plan. Only one plan can carry the "Most popular" badge.</summary>
    public async Task<bool> UpdateAsync(
        string key, string name, string subtitle, int oldPrice, int price, bool featured,
        IReadOnlyList<string> features, string actor, CancellationToken ct)
    {
        const string clearFeatured = "UPDATE dbo.PaymentPlans SET IsFeatured = 0 WHERE PlanKey <> @Key AND @Featured = 1;";
        const string update = """
            UPDATE dbo.PaymentPlans
            SET Name = @Name, Subtitle = @Subtitle, OldPriceRupees = @OldPrice, PriceRupees = @Price,
                IsFeatured = @Featured, Features = @Features, ModifiedBy = @Actor, ModifiedUtc = SYSUTCDATETIME()
            WHERE PlanKey = @Key;
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        await using (var clear = new SqlCommand(clearFeatured, connection, transaction))
        {
            clear.Parameters.Add(new SqlParameter("@Key", SqlDbType.NVarChar, 20) { Value = key });
            clear.Parameters.Add(new SqlParameter("@Featured", SqlDbType.Bit) { Value = featured });
            await clear.ExecuteNonQueryAsync(ct);
        }

        int changed;
        await using (var command = new SqlCommand(update, connection, transaction))
        {
            command.Parameters.Add(new SqlParameter("@Key", SqlDbType.NVarChar, 20) { Value = key });
            command.Parameters.Add(new SqlParameter("@Name", SqlDbType.NVarChar, 40) { Value = name });
            command.Parameters.Add(new SqlParameter("@Subtitle", SqlDbType.NVarChar, 120) { Value = subtitle });
            command.Parameters.Add(new SqlParameter("@OldPrice", SqlDbType.Int) { Value = oldPrice });
            command.Parameters.Add(new SqlParameter("@Price", SqlDbType.Int) { Value = price });
            command.Parameters.Add(new SqlParameter("@Featured", SqlDbType.Bit) { Value = featured });
            command.Parameters.Add(new SqlParameter("@Features", SqlDbType.NVarChar, -1) { Value = string.Join('\n', features) });
            command.Parameters.Add(new SqlParameter("@Actor", SqlDbType.NVarChar, 100) { Value = actor });
            changed = await command.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.PaymentPlans, ct);
        return changed > 0;
    }

    private static PaymentPlanRow Read(SqlDataReader reader)
    {
        var features = reader.GetString(7)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new PaymentPlanRow(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetInt32(4),
            reader.GetInt32(5),
            reader.GetBoolean(6),
            features,
            reader.IsDBNull(8) ? null : reader.GetString(8),
            reader.GetInt32(9));
    }
}
