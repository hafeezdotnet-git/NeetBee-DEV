using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Reads and writes payment plans in dbo.PaymentPlans (Database\035_payment_plans.sql).</summary>
public sealed class PaymentPlanStore(IConfiguration configuration, iTutor.Common.Caching.INeetBeeCache cache)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    // IsActive comes from Database\050_payment_plans_active.sql. Until that script has run, every plan reads as active.
    private const string SelectSql = """
        IF COL_LENGTH('dbo.PaymentPlans', 'IsActive') IS NULL
            SELECT PlanKey, Name, Subtitle, HeaderText, OldPriceRupees, PriceRupees, IsFeatured, Features, UpgradeToKey, SortOrder,
                   CAST(1 AS bit) AS IsActive
            FROM dbo.PaymentPlans ORDER BY SortOrder, PlanKey;
        ELSE
            EXEC (N'SELECT PlanKey, Name, Subtitle, HeaderText, OldPriceRupees, PriceRupees, IsFeatured, Features, UpgradeToKey, SortOrder, IsActive
                    FROM dbo.PaymentPlans ORDER BY SortOrder, PlanKey;');
        """;

    /// <summary>Every plan in display order (cached; cleared whenever a plan is saved).</summary>
    public Task<IReadOnlyList<PaymentPlanRow>> ListAsync(CancellationToken ct) =>
        cache.GetOrCreateAsync<IReadOnlyList<PaymentPlanRow>>(WebCacheKeys.PaymentPlans, LoadAllAsync, WebCacheKeys.SettingsLifetime, ct);

    private async Task<IReadOnlyList<PaymentPlanRow>> LoadAllAsync(CancellationToken ct)
    {
        var rows = new List<PaymentPlanRow>();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(SelectSql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) rows.Add(Read(reader));
        return rows;
    }

    /// <summary>Only the plans members can see and buy (switched on in Admin > Payment Plans).</summary>
    public async Task<IReadOnlyList<PaymentPlanRow>> ListActiveAsync(CancellationToken ct) =>
        (await ListAsync(ct)).Where(p => p.IsActive).ToList();

    /// <summary>Switches a plan on or off. Needs Database\050_payment_plans_active.sql.</summary>
    public async Task<bool> SetActiveAsync(string key, bool active, string actor, CancellationToken ct)
    {
        const string sql = """
            UPDATE dbo.PaymentPlans SET IsActive = @Active, ModifiedBy = @Actor, ModifiedUtc = SYSUTCDATETIME()
            WHERE PlanKey = @Key;
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@Key", SqlDbType.NVarChar, 20) { Value = key });
        command.Parameters.Add(new SqlParameter("@Active", SqlDbType.Bit) { Value = active });
        command.Parameters.Add(new SqlParameter("@Actor", SqlDbType.NVarChar, 100) { Value = actor });
        var changed = await command.ExecuteNonQueryAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.PaymentPlans, ct);
        return changed > 0;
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

    /// <summary>Adds a plan. Throws SqlException 2627 when the plan code is already used.</summary>
    public async Task AddAsync(
        string key, string name, string subtitle, string headerText, int oldPrice, int price,
        IReadOnlyList<string> features, int sortOrder, string actor, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO dbo.PaymentPlans (PlanKey, Name, Subtitle, HeaderText, OldPriceRupees, PriceRupees, IsFeatured, Features, UpgradeToKey, SortOrder, ModifiedBy, ModifiedUtc)
            VALUES (@Key, @Name, @Subtitle, @Header, @OldPrice, @Price, 0, @Features, NULL, @Sort, @Actor, SYSUTCDATETIME());
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@Key", SqlDbType.NVarChar, 20) { Value = key });
        command.Parameters.Add(new SqlParameter("@Name", SqlDbType.NVarChar, 40) { Value = name });
        command.Parameters.Add(new SqlParameter("@Subtitle", SqlDbType.NVarChar, 120) { Value = subtitle });
        command.Parameters.Add(new SqlParameter("@Header", SqlDbType.NVarChar, 120) { Value = headerText });
        command.Parameters.Add(new SqlParameter("@OldPrice", SqlDbType.Int) { Value = oldPrice });
        command.Parameters.Add(new SqlParameter("@Price", SqlDbType.Int) { Value = price });
        command.Parameters.Add(new SqlParameter("@Features", SqlDbType.NVarChar, -1) { Value = string.Join('\n', features) });
        command.Parameters.Add(new SqlParameter("@Sort", SqlDbType.Int) { Value = sortOrder });
        command.Parameters.Add(new SqlParameter("@Actor", SqlDbType.NVarChar, 100) { Value = actor });
        await command.ExecuteNonQueryAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.PaymentPlans, ct);
    }

    /// <summary>How many members have this plan now (not expired). Zero when dbo.UserPlans does not exist.</summary>
    public async Task<int> ActiveMemberCountAsync(string key, CancellationToken ct)
    {
        const string sql = """
            IF OBJECT_ID('dbo.UserPlans', 'U') IS NULL SELECT 0;
            ELSE SELECT COUNT(DISTINCT UserId) FROM dbo.UserPlans
                 WHERE PlanCode = @Key AND (ExpiresAt IS NULL OR ExpiresAt > SYSUTCDATETIME());
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@Key", SqlDbType.NVarChar, 20) { Value = key });
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct) ?? 0);
    }

    /// <summary>
    /// Removes a plan, its menu links (dbo.SidebarLinkPlans) and any "upgrade to" pointing at it.
    /// The caller checks first that no member still has the plan.
    /// </summary>
    public async Task<bool> DeleteAsync(string key, CancellationToken ct)
    {
        const string sql = """
            IF OBJECT_ID('dbo.SidebarLinkPlans', 'U') IS NOT NULL
                DELETE FROM dbo.SidebarLinkPlans WHERE PlanCode = @Key;
            UPDATE dbo.PaymentPlans SET UpgradeToKey = NULL WHERE UpgradeToKey = @Key;
            DELETE FROM dbo.PaymentPlans WHERE PlanKey = @Key;
            SELECT @@ROWCOUNT;
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        int removed;
        await using (var command = new SqlCommand(sql, connection, transaction))
        {
            command.Parameters.Add(new SqlParameter("@Key", SqlDbType.NVarChar, 20) { Value = key });
            removed = Convert.ToInt32(await command.ExecuteScalarAsync(ct) ?? 0);
        }
        await transaction.CommitAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.PaymentPlans, ct);
        await cache.RemoveAsync(WebCacheKeys.PlanLinks, ct);
        return removed > 0;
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
            reader.GetInt32(9),
            reader.GetBoolean(10));
    }
}
