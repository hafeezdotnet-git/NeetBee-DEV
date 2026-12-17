using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Offers shown to visitors and members, managed in Admin > Offers &amp; Ads (dbo.Offers, script 043), and their history (dbo.OfferHistory, script 044).</summary>
public sealed class OfferStore(IConfiguration configuration, iTutor.Common.Caching.INeetBeeCache cache, ILogger<OfferStore> logger)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    /// <summary>Every offer, newest first, without the image bytes (cached; cleared whenever an offer changes).</summary>
    public Task<IReadOnlyList<Offer>> ListAsync(CancellationToken ct) =>
        cache.GetOrCreateAsync<IReadOnlyList<Offer>>(WebCacheKeys.Offers, LoadAsync, WebCacheKeys.SettingsLifetime, ct);

    /// <summary>The offers to show on a date. Empty if the table is unavailable, so pages keep working.</summary>
    public async Task<IReadOnlyList<Offer>> LiveAsync(DateOnly today, bool signedIn, CancellationToken ct)
    {
        try
        {
            return (await ListAsync(ct)).Where(o => o.IsLiveOn(today) && o.IsFor(signedIn)).ToList();
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Offers could not be loaded; none are shown. Has Database\\043_offers.sql been run?");
            return [];
        }
    }

    public async Task<Offer?> GetAsync(int id, CancellationToken ct) =>
        (await ListAsync(ct)).FirstOrDefault(o => o.Id == id);

    public async Task<OfferImage?> GetImageAsync(int id, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            "SELECT ImageData, ImageType FROM dbo.Offers WHERE Id = @Id AND ImageData IS NOT NULL;", connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new OfferImage((byte[])reader.GetValue(0), reader.GetString(1)) : null;
    }

    /// <summary>
    /// Adds the offer (Id 0, before null) or updates it, and records it in the history. A null image keeps the current one.
    /// False: the offer no longer exists.
    /// </summary>
    public async Task<bool> SaveAsync(Offer offer, Offer? before, OfferImage? image, string actor, CancellationToken ct)
    {
        const string insert = """
            INSERT INTO dbo.Offers (Title, Placement, Audience, Device, ContentType, ImageData, ImageType, LinkUrl, HtmlContent,
                                    Width, Height, StartDate, EndDate, IsActive, UpdatedBy)
            VALUES (@Title, @Placement, @Audience, @Device, @ContentType, @ImageData, @ImageType, @LinkUrl, @HtmlContent,
                    @Width, @Height, @StartDate, @EndDate, @IsActive, @UpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """;
        const string update = """
            UPDATE dbo.Offers
            SET Title = @Title, Placement = @Placement, Audience = @Audience, Device = @Device, ContentType = @ContentType,
                ImageData = CASE WHEN @ContentType = 'html' THEN NULL ELSE COALESCE(@ImageData, ImageData) END,
                ImageType = CASE WHEN @ContentType = 'html' THEN NULL ELSE COALESCE(@ImageType, ImageType) END,
                LinkUrl = @LinkUrl, HtmlContent = @HtmlContent, Width = @Width, Height = @Height,
                StartDate = @StartDate, EndDate = @EndDate, IsActive = @IsActive,
                UpdatedBy = @UpdatedBy, UpdatedUtc = SYSUTCDATETIME()
            WHERE Id = @Id;
            SELECT CASE WHEN @@ROWCOUNT > 0 THEN @Id ELSE 0 END;
            """;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using var command = new SqlCommand(offer.Id == 0 ? insert : update, connection, transaction);
        var p = command.Parameters;
        p.Add("@Id", SqlDbType.Int).Value = offer.Id;
        p.Add("@Title", SqlDbType.NVarChar, OfferOptions.MaxTitleLength).Value = offer.Title;
        p.Add("@Placement", SqlDbType.VarChar, 20).Value = offer.Placement;
        p.Add("@Audience", SqlDbType.VarChar, 20).Value = offer.Audience;
        p.Add("@Device", SqlDbType.VarChar, 20).Value = offer.Device;
        p.Add("@ContentType", SqlDbType.VarChar, 10).Value = offer.ContentType;
        p.Add("@ImageData", SqlDbType.VarBinary, -1).Value = (object?)image?.Data ?? DBNull.Value;
        p.Add("@ImageType", SqlDbType.VarChar, 20).Value = (object?)image?.ContentType ?? DBNull.Value;
        p.Add("@LinkUrl", SqlDbType.NVarChar, OfferOptions.MaxLinkLength).Value = (object?)offer.LinkUrl ?? DBNull.Value;
        p.Add("@HtmlContent", SqlDbType.NVarChar, -1).Value = (object?)offer.HtmlContent ?? DBNull.Value;
        p.Add("@Width", SqlDbType.Int).Value = offer.Width;
        p.Add("@Height", SqlDbType.Int).Value = offer.Height;
        p.Add("@StartDate", SqlDbType.Date).Value = offer.StartDate.ToDateTime(TimeOnly.MinValue);
        p.Add("@EndDate", SqlDbType.Date).Value = offer.EndDate.ToDateTime(TimeOnly.MinValue);
        p.Add("@IsActive", SqlDbType.Bit).Value = offer.IsActive;
        p.Add("@UpdatedBy", SqlDbType.NVarChar, 100).Value = Short(actor, 100);

        var id = (int)(await command.ExecuteScalarAsync(ct))!;
        if (id == 0) return false;

        await AddHistoryAsync(connection, transaction, offer with { Id = id }, before is null ? "Added" : "Edited",
            before is null ? null : Describe(before, offer, image is not null), actor, ct);
        await transaction.CommitAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.Offers, ct);
        return true;
    }

    public Task<bool> SetActiveAsync(Offer offer, bool active, string actor, CancellationToken ct) =>
        ExecuteAsync("UPDATE dbo.Offers SET IsActive = @IsActive, UpdatedBy = @Actor, UpdatedUtc = SYSUTCDATETIME() WHERE Id = @Id;",
            offer, active, active ? "Enabled" : "Disabled", actor, ct);

    public Task<bool> DeleteAsync(Offer offer, string actor, CancellationToken ct) =>
        ExecuteAsync("DELETE FROM dbo.Offers WHERE Id = @Id;", offer, false, "Deleted", actor, ct);

    private async Task<bool> ExecuteAsync(string sql, Offer offer, bool active, string action, string actor, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = offer.Id;
        command.Parameters.Add("@IsActive", SqlDbType.Bit).Value = active;
        command.Parameters.Add("@Actor", SqlDbType.NVarChar, 100).Value = Short(actor, 100);
        var changed = await command.ExecuteNonQueryAsync(ct) > 0;
        if (changed) await AddHistoryAsync(connection, transaction, offer, action, null, actor, ct);
        await transaction.CommitAsync(ct);
        await cache.RemoveAsync(WebCacheKeys.Offers, ct);
        return changed;
    }

    /// <summary>One page of the history, newest first, for every offer or for one.</summary>
    public async Task<OfferHistoryView> HistoryAsync(int? offerId, int page, int pageSize, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            SELECT OfferId, Action, Title, Placement, Audience, Device, Width, Height, StartDate, EndDate, Changes, ChangedBy, ChangedUtc
            FROM dbo.OfferHistory
            WHERE @OfferId IS NULL OR OfferId = @OfferId
            ORDER BY Id DESC
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
            """, connection);
        command.Parameters.Add("@OfferId", SqlDbType.Int).Value = (object?)offerId ?? DBNull.Value;
        command.Parameters.Add("@Skip", SqlDbType.Int).Value = (page - 1) * pageSize;
        command.Parameters.Add("@Take", SqlDbType.Int).Value = pageSize + 1;   // one extra row shows that there is a next page

        var rows = new List<OfferHistoryRow>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new OfferHistoryRow(
                reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5),
                reader.GetInt32(6), reader.GetInt32(7),
                DateOnly.FromDateTime(reader.GetDateTime(8)), DateOnly.FromDateTime(reader.GetDateTime(9)),
                reader.IsDBNull(10) ? null : reader.GetString(10),
                reader.IsDBNull(11) ? null : reader.GetString(11),
                reader.GetDateTime(12)));
        }
        return new OfferHistoryView(rows.Take(pageSize).ToList(), offerId, page, rows.Count > pageSize);
    }

    /// <summary>Adds a history row in the same transaction. Does nothing until script 044 has created the table.</summary>
    private static async Task AddHistoryAsync(
        SqlConnection connection, SqlTransaction transaction, Offer offer, string action, string? changes, string actor, CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            IF OBJECT_ID(N'dbo.OfferHistory', N'U') IS NOT NULL
                INSERT INTO dbo.OfferHistory (OfferId, Action, Title, Placement, Audience, Device, Width, Height, StartDate, EndDate, Changes, ChangedBy)
                VALUES (@OfferId, @Action, @Title, @Placement, @Audience, @Device, @Width, @Height, @StartDate, @EndDate, @Changes, @ChangedBy);
            """, connection, transaction);
        var p = command.Parameters;
        p.Add("@OfferId", SqlDbType.Int).Value = offer.Id;
        p.Add("@Action", SqlDbType.VarChar, 20).Value = action;
        p.Add("@Title", SqlDbType.NVarChar, OfferOptions.MaxTitleLength).Value = offer.Title;
        p.Add("@Placement", SqlDbType.VarChar, 20).Value = offer.Placement;
        p.Add("@Audience", SqlDbType.VarChar, 20).Value = offer.Audience;
        p.Add("@Device", SqlDbType.VarChar, 20).Value = offer.Device;
        p.Add("@Width", SqlDbType.Int).Value = offer.Width;
        p.Add("@Height", SqlDbType.Int).Value = offer.Height;
        p.Add("@StartDate", SqlDbType.Date).Value = offer.StartDate.ToDateTime(TimeOnly.MinValue);
        p.Add("@EndDate", SqlDbType.Date).Value = offer.EndDate.ToDateTime(TimeOnly.MinValue);
        p.Add("@Changes", SqlDbType.NVarChar, 1000).Value = changes is null ? DBNull.Value : Short(changes, 1000);
        p.Add("@ChangedBy", SqlDbType.NVarChar, 100).Value = Short(actor, 100);
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>What an edit changed, for example "Dates: 17 Dec 2026 – 24 Dec 2026 → 17 Dec 2026 – 31 Dec 2026".</summary>
    private static string Describe(Offer before, Offer after, bool newImage)
    {
        static string Dates(Offer o) => $"{o.StartDate:dd MMM yyyy} – {o.EndDate:dd MMM yyyy}";
        static string Position(Offer o) => OfferOptions.Placement(o.Placement)?.Label ?? o.Placement;

        var changes = new List<string>();
        void Compare(string name, string a, string b)
        {
            if (a != b) changes.Add($"{name}: {a} → {b}");
        }
        Compare("Name", before.Title, after.Title);
        Compare("Dates", Dates(before), Dates(after));
        Compare("Position", Position(before), Position(after));
        Compare("Shown to", OfferOptions.AudienceLabel(before.Audience), OfferOptions.AudienceLabel(after.Audience));
        Compare("Device", OfferOptions.DeviceLabel(before.Device), OfferOptions.DeviceLabel(after.Device));
        Compare("Size", $"{before.Width} × {before.Height}", $"{after.Width} × {after.Height}");
        Compare("Enabled", before.IsActive ? "yes" : "no", after.IsActive ? "yes" : "no");
        Compare("Content", before.ContentType, after.ContentType);
        if (newImage && before.ContentType == after.ContentType) changes.Add("New image");
        if (before.ContentType == after.ContentType && before.HtmlContent != after.HtmlContent) changes.Add("HTML changed");
        if (before.ContentType == after.ContentType && before.LinkUrl != after.LinkUrl) changes.Add("Link changed");
        return changes.Count == 0 ? "No changes" : string.Join("; ", changes);
    }

    private static string Short(string text, int max) => text.Length > max ? text[..max] : text;

    private async Task<IReadOnlyList<Offer>> LoadAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            SELECT Id, Title, Placement, Audience, Device, ContentType, LinkUrl, HtmlContent, Width, Height,
                   StartDate, EndDate, IsActive, UpdatedUtc
            FROM dbo.Offers ORDER BY Id DESC;
            """, connection);

        var list = new List<Offer>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new Offer(
                reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetInt32(8), reader.GetInt32(9),
                DateOnly.FromDateTime(reader.GetDateTime(10)), DateOnly.FromDateTime(reader.GetDateTime(11)),
                reader.GetBoolean(12), reader.GetDateTime(13)));
        }
        return list;
    }
}
