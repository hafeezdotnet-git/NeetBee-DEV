using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>
/// Which member sidebar links each payment plan shows (dbo.SidebarLinkPlans), and the text of the Welcome page
/// for members without a paid plan (dbo.WelcomePage). Both from Database\046_sidebar_link_plans.sql and
/// edited in Admin > Plan Links. Links are hidden from the menu, and PlanAccessFilter blocks the pages too.
/// </summary>
public sealed class PlanLinkStore(
    IConfiguration configuration, iTutor.Common.Caching.INeetBeeCache cache, PaymentPlanStore paymentPlans, ILogger<PlanLinkStore> logger)
{
    /// <summary>Plan code for members who have not paid.</summary>
    public const string FreeCode = "free";

    /// <summary>Used when dbo.PaymentPlans cannot be read.</summary>
    private static readonly IReadOnlyList<PlanColumn> DefaultPlans =
        [new("starter", "Starter"), new("premium", "Premium"), new("advance", "Advance")];

    /// <summary>
    /// The plan columns of Admin > Plan Links: "No plan (free)" first, then every plan in Admin > Payment Plans in its
    /// display order. Adding or removing a payment plan adds or removes its column.
    /// </summary>
    public async Task<IReadOnlyList<PlanColumn>> PlansAsync(CancellationToken ct)
    {
        IReadOnlyList<PlanColumn> paid;
        try
        {
            paid = (await paymentPlans.ListAsync(ct)).Select(p => new PlanColumn(p.Key.ToLowerInvariant(), p.Name)).ToList();
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Payment plans could not be read for Plan Links; using the built-in plans");
            paid = DefaultPlans;
        }
        return [new PlanColumn(FreeCode, "No plan (free)"), .. paid];
    }

    /// <summary>
    /// Gives a new plan the same menu links as another plan (or "free"). Links that every plan sees need no rows.
    /// </summary>
    public async Task CopyLinksAsync(string fromCode, string toCode, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            IF OBJECT_ID('dbo.SidebarLinkPlans', 'U') IS NOT NULL
                INSERT INTO dbo.SidebarLinkPlans (LinkId, PlanCode)
                SELECT s.LinkId, @To FROM dbo.SidebarLinkPlans s
                WHERE s.PlanCode = @From
                  AND NOT EXISTS (SELECT 1 FROM dbo.SidebarLinkPlans x WHERE x.LinkId = s.LinkId AND x.PlanCode = @To);
            """, connection);
        command.Parameters.Add("@From", SqlDbType.VarChar, 20).Value = fromCode;
        command.Parameters.Add("@To", SqlDbType.VarChar, 20).Value = toCode;
        await command.ExecuteNonQueryAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.PlanLinks, ct);
    }

    public static readonly WelcomePageText DefaultWelcome = new(
        "Welcome to NEETBee!",
        "You are on the free plan. Explore the pages in your menu, then choose a plan to unlock courses, notes, MCQ practice, mock tests, audio learning and more.",
        "Choose a plan");

    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    /// <summary>
    /// Link id -> plans that show it. Null when the table does not exist yet (script 046 not run),
    /// in which case every plan sees every enabled link, as before.
    /// </summary>
    public async Task<PlanLinkMatrix?> GetAsync(CancellationToken ct)
    {
        try
        {
            var matrix = await cache.GetOrCreateAsync<PlanLinkMatrix>(WebCacheKeys.PlanLinks, LoadAsync, WebCacheKeys.SettingsLifetime, ct);
            return matrix.Available ? matrix : null;
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Could not read dbo.SidebarLinkPlans; showing every link to every plan");
            return null;
        }
    }

    /// <summary>True when the link should be in the menu for this plan. A link with no rows shows for every plan.</summary>
    public static bool Shows(PlanLinkMatrix? matrix, string linkId, string planCode) =>
        matrix is null
        || !matrix.Plans.TryGetValue(linkId, out var plans)
        || plans.Contains(planCode);

    private async Task<PlanLinkMatrix> LoadAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);

        await using (var exists = new SqlCommand("SELECT CASE WHEN OBJECT_ID('dbo.SidebarLinkPlans', 'U') IS NULL THEN 0 ELSE 1 END;", connection))
        {
            if ((int)(await exists.ExecuteScalarAsync(ct) ?? 0) == 0)
                return new PlanLinkMatrix(false, new Dictionary<string, List<string>>());
        }

        var plans = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        await using var command = new SqlCommand("SELECT LinkId, PlanCode FROM dbo.SidebarLinkPlans;", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var linkId = reader.GetString(0);
            if (!plans.TryGetValue(linkId, out var list)) plans[linkId] = list = [];
            list.Add(reader.GetString(1).ToLowerInvariant());
        }
        return new PlanLinkMatrix(true, plans);
    }

    /// <summary>
    /// Replaces the plans of every link listed in <paramref name="linkIds"/> with the ticked ones.
    /// A listed link with nothing ticked is kept with no plan, so it is hidden from every plan's menu.
    /// </summary>
    public async Task SaveAsync(IReadOnlyCollection<string> linkIds, IReadOnlyDictionary<string, IReadOnlySet<string>> ticked, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        await using (var delete = new SqlCommand("DELETE FROM dbo.SidebarLinkPlans WHERE LinkId = @LinkId;", connection, transaction))
        {
            var p = delete.Parameters.Add("@LinkId", SqlDbType.VarChar, 40);
            foreach (var id in linkIds) { p.Value = id; await delete.ExecuteNonQueryAsync(ct); }
        }

        await using (var insert = new SqlCommand("INSERT INTO dbo.SidebarLinkPlans (LinkId, PlanCode) VALUES (@LinkId, @PlanCode);", connection, transaction))
        {
            var linkParam = insert.Parameters.Add("@LinkId", SqlDbType.VarChar, 40);
            var planParam = insert.Parameters.Add("@PlanCode", SqlDbType.VarChar, 20);
            foreach (var (planCode, ids) in ticked)
            {
                foreach (var id in ids.Where(linkIds.Contains))
                {
                    linkParam.Value = id;
                    planParam.Value = planCode;
                    await insert.ExecuteNonQueryAsync(ct);
                }
            }
        }

        // A link with nothing ticked needs one marker row, otherwise "no rows" would mean "show to everyone".
        await using (var marker = new SqlCommand("""
            IF NOT EXISTS (SELECT 1 FROM dbo.SidebarLinkPlans WHERE LinkId = @LinkId)
                INSERT INTO dbo.SidebarLinkPlans (LinkId, PlanCode) VALUES (@LinkId, 'none');
            """, connection, transaction))
        {
            var p = marker.Parameters.Add("@LinkId", SqlDbType.VarChar, 40);
            foreach (var id in linkIds) { p.Value = id; await marker.ExecuteNonQueryAsync(ct); }
        }

        await transaction.CommitAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.PlanLinks, ct);
    }

    /// <summary>The Welcome page text, or the built-in text when the table is missing.</summary>
    public async Task<WelcomePageText> GetWelcomeAsync(CancellationToken ct)
    {
        try
        {
            return await cache.GetOrCreateAsync<WelcomePageText>(WebCacheKeys.WelcomePage, LoadWelcomeAsync, WebCacheKeys.SettingsLifetime, ct);
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Could not read dbo.WelcomePage; using the built-in Welcome text");
            return DefaultWelcome;
        }
    }

    private async Task<WelcomePageText> LoadWelcomeAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            IF OBJECT_ID('dbo.WelcomePage', 'U') IS NOT NULL
                SELECT Heading, Message, ButtonText FROM dbo.WelcomePage WHERE Id = 1;
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? new WelcomePageText(reader.GetString(0), reader.GetString(1), reader.GetString(2))
            : DefaultWelcome;
    }

    public async Task SaveWelcomeAsync(WelcomePageText text, string actor, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            UPDATE dbo.WelcomePage SET Heading = @Heading, Message = @Message, ButtonText = @Button,
                ModifiedBy = @Actor, ModifiedUtc = SYSUTCDATETIME()
            WHERE Id = 1;
            IF @@ROWCOUNT = 0
                INSERT INTO dbo.WelcomePage (Id, Heading, Message, ButtonText, ModifiedBy)
                VALUES (1, @Heading, @Message, @Button, @Actor);
            """, connection);
        command.Parameters.Add("@Heading", SqlDbType.NVarChar, 120).Value = text.Heading;
        command.Parameters.Add("@Message", SqlDbType.NVarChar, 2000).Value = text.Message;
        command.Parameters.Add("@Button", SqlDbType.NVarChar, 40).Value = text.ButtonText;
        command.Parameters.Add("@Actor", SqlDbType.NVarChar, 100).Value = actor;
        await command.ExecuteNonQueryAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.WelcomePage, ct);
    }
}
