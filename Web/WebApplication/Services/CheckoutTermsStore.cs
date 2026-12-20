using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>
/// The Checkout Terms and Conditions (dbo.CheckoutTerms, Database\051_checkout_terms.sql). Every save is a new
/// version; members see the newest. Until the script has run, the built-in terms below are shown.
/// </summary>
public sealed class CheckoutTermsStore(IConfiguration configuration, iTutor.Common.Caching.INeetBeeCache cache, ILogger<CheckoutTermsStore> logger)
{
    public static readonly CheckoutTermsVersion BuiltIn = new(0,
    [
        "Your plan gives access to NEET BEE content until the NEET 2027 exam.",
        "Payments are made in Indian Rupees (INR). Prices shown include applicable taxes.",
        "Access is tied to your account. Sharing your login details is not permitted.",
        "Refunds, cancellations and plan upgrades follow our refund policy.",
        "Content is for your personal study only and may not be copied or redistributed."
    ], "Built-in terms", "system", DateTime.MinValue);

    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    /// <summary>The terms members see now (cached). Falls back to the built-in terms if the table cannot be read.</summary>
    public async Task<CheckoutTermsVersion> GetCurrentAsync(CancellationToken ct)
    {
        try
        {
            return await cache.GetOrCreateAsync(WebCacheKeys.CheckoutTerms, async token =>
                (await ListAsync(1, token)).FirstOrDefault() ?? BuiltIn, WebCacheKeys.SettingsLifetime, ct);
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Checkout terms could not be read; showing the built-in terms. Has Database\\051_checkout_terms.sql run?");
            return BuiltIn;
        }
    }

    /// <summary>Newest versions first. Throws SqlException when the table does not exist.</summary>
    public async Task<IReadOnlyList<CheckoutTermsVersion>> ListAsync(int max, CancellationToken ct)
    {
        const string sql = """
            SELECT TOP (@Max) Version, Terms, ChangeNote, CreatedBy, CreatedUtc
            FROM dbo.CheckoutTerms ORDER BY Version DESC;
            """;
        var rows = new List<CheckoutTermsVersion>();
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@Max", SqlDbType.Int) { Value = max });
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new CheckoutTermsVersion(
                reader.GetInt32(0),
                TermsText.Split(reader.GetString(1)),
                reader.GetString(2),
                reader.GetString(3),
                DateTime.SpecifyKind(reader.GetDateTime(4), DateTimeKind.Utc)));
        }
        return rows;
    }

    /// <summary>One version, or null.</summary>
    public async Task<CheckoutTermsVersion?> GetAsync(int version, CancellationToken ct) =>
        (await ListAsync(int.MaxValue, ct)).FirstOrDefault(v => v.Version == version);

    /// <summary>Saves the terms as a new version and returns its number. Two admins saving at once cannot clash (key check in one transaction).</summary>
    public async Task<int> SaveAsync(IReadOnlyList<string> terms, string note, string actor, CancellationToken ct)
    {
        const string sql = """
            DECLARE @Next INT = (SELECT ISNULL(MAX(Version), 0) + 1 FROM dbo.CheckoutTerms WITH (UPDLOCK, HOLDLOCK));
            INSERT INTO dbo.CheckoutTerms (Version, Terms, ChangeNote, CreatedBy, CreatedUtc)
            VALUES (@Next, @Terms, @Note, @Actor, SYSUTCDATETIME());
            SELECT @Next;
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        int version;
        await using (var command = new SqlCommand(sql, connection, transaction))
        {
            command.Parameters.Add(new SqlParameter("@Terms", SqlDbType.NVarChar, -1) { Value = string.Join('\n', terms) });
            command.Parameters.Add(new SqlParameter("@Note", SqlDbType.NVarChar, 300) { Value = note });
            command.Parameters.Add(new SqlParameter("@Actor", SqlDbType.NVarChar, 100) { Value = actor });
            version = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
        }
        await transaction.CommitAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.CheckoutTerms, ct);
        return version;
    }
}
