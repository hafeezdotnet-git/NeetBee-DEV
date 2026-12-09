using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Reads and saves the email and SMS / WhatsApp provider settings used by the NotificationService.</summary>
public sealed class ProviderSettingsStore(IConfiguration configuration, iTutor.Common.Caching.INeetBeeCache cache)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    /// <summary>Email settings without the password (cached; cleared whenever they are saved).</summary>
    public Task<EmailProviderSettings?> GetEmailAsync(CancellationToken ct) =>
        cache.GetOrCreateAsync<EmailProviderSettings?>(WebCacheKeys.EmailProvider, LoadEmailAsync, WebCacheKeys.SettingsLifetime, ct);

    private async Task<EmailProviderSettings?> LoadEmailAsync(CancellationToken ct)
    {
        const string sql = """
            SELECT Host, Port, UseSsl, UserName, FromAddress, FromName,
                   CASE WHEN LEN([Password]) > 0 THEN 1 ELSE 0 END, ModifiedBy, ModifiedUtc, IsEnabled
            FROM dbo.EmailSettings WHERE Id = 1;
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return new EmailProviderSettings(
            reader.GetString(0),
            reader.GetInt32(1),
            reader.GetBoolean(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetInt32(6) == 1,
            reader.IsDBNull(7) ? null : reader.GetString(7),
            reader.GetDateTime(8),
            reader.GetBoolean(9));
    }

    /// <summary>Saves the email settings. An empty <paramref name="newPassword"/> keeps the saved password.</summary>
    public async Task SaveEmailAsync(EmailProviderSettings settings, string? newPassword, string actor, CancellationToken ct)
    {
        const string sql = """
            UPDATE dbo.EmailSettings
            SET Host = @Host, Port = @Port, UseSsl = @UseSsl, UserName = @UserName,
                FromAddress = @FromAddress, FromName = @FromName,
                [Password] = CASE WHEN @Password = N'' THEN [Password] ELSE @Password END,
                ModifiedBy = @Actor, ModifiedUtc = SYSUTCDATETIME()
            WHERE Id = 1;
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Host", settings.Host);
        command.Parameters.AddWithValue("@Port", settings.Port);
        command.Parameters.AddWithValue("@UseSsl", settings.UseSsl);
        command.Parameters.AddWithValue("@UserName", settings.UserName);
        command.Parameters.AddWithValue("@FromAddress", settings.FromAddress);
        command.Parameters.AddWithValue("@FromName", settings.FromName);
        command.Parameters.AddWithValue("@Password", newPassword ?? string.Empty);
        command.Parameters.AddWithValue("@Actor", actor);
        await command.ExecuteNonQueryAsync(ct);
        await ForgetAsync(ct);
    }

    /// <summary>SMS / WhatsApp settings without the auth token (cached; cleared whenever they are saved).</summary>
    public Task<MessagingProviderSettings?> GetMessagingAsync(CancellationToken ct) =>
        cache.GetOrCreateAsync<MessagingProviderSettings?>(WebCacheKeys.MessagingProvider, LoadMessagingAsync, WebCacheKeys.SettingsLifetime, ct);

    private async Task<MessagingProviderSettings?> LoadMessagingAsync(CancellationToken ct)
    {
        const string sql = """
            SELECT Provider, AccountSid, SmsFrom, WhatsAppFrom, BaseUrl,
                   CASE WHEN LEN(AuthToken) > 0 THEN 1 ELSE 0 END, ModifiedBy, ModifiedUtc, IsEnabled
            FROM dbo.MessagingSettings WHERE Id = 1;
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return new MessagingProviderSettings(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetInt32(5) == 1,
            reader.IsDBNull(6) ? null : reader.GetString(6),
            reader.GetDateTime(7),
            reader.GetBoolean(8));
    }

    /// <summary>Saves the provider settings. An empty <paramref name="newAuthToken"/> keeps the saved token.</summary>
    public async Task SaveMessagingAsync(MessagingProviderSettings settings, string? newAuthToken, string actor, CancellationToken ct)
    {
        const string sql = """
            UPDATE dbo.MessagingSettings
            SET Provider = @Provider, AccountSid = @AccountSid, SmsFrom = @SmsFrom, WhatsAppFrom = @WhatsAppFrom,
                BaseUrl = @BaseUrl,
                AuthToken = CASE WHEN @AuthToken = N'' THEN AuthToken ELSE @AuthToken END,
                ModifiedBy = @Actor, ModifiedUtc = SYSUTCDATETIME()
            WHERE Id = 1;
            """;
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Provider", settings.Provider);
        command.Parameters.AddWithValue("@AccountSid", settings.AccountSid);
        command.Parameters.AddWithValue("@SmsFrom", settings.SmsFrom);
        command.Parameters.AddWithValue("@WhatsAppFrom", settings.WhatsAppFrom);
        command.Parameters.AddWithValue("@BaseUrl", settings.BaseUrl);
        command.Parameters.AddWithValue("@AuthToken", newAuthToken ?? string.Empty);
        command.Parameters.AddWithValue("@Actor", actor);
        await command.ExecuteNonQueryAsync(ct);
        await ForgetAsync(ct);
    }

    /// <summary>Turns email sending on or off. Returns false when the settings row is missing.</summary>
    public async Task<bool> SetEmailEnabledAsync(bool enabled, string actor, CancellationToken ct)
    {
        const string sql = "UPDATE dbo.EmailSettings SET IsEnabled = @Enabled, ModifiedBy = @Actor, ModifiedUtc = SYSUTCDATETIME() WHERE Id = 1;";
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Enabled", enabled);
        command.Parameters.AddWithValue("@Actor", actor);
        var changed = await command.ExecuteNonQueryAsync(ct) > 0;
        await ForgetAsync(ct);
        return changed;
    }

    /// <summary>Turns SMS and WhatsApp sending on or off. Returns false when the settings row is missing.</summary>
    public async Task<bool> SetMessagingEnabledAsync(bool enabled, string actor, CancellationToken ct)
    {
        const string sql = "UPDATE dbo.MessagingSettings SET IsEnabled = @Enabled, ModifiedBy = @Actor, ModifiedUtc = SYSUTCDATETIME() WHERE Id = 1;";
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Enabled", enabled);
        command.Parameters.AddWithValue("@Actor", actor);
        var changed = await command.ExecuteNonQueryAsync(ct) > 0;
        await ForgetAsync(ct);
        return changed;
    }

    /// <summary>Clears the cached provider settings after a save.</summary>
    private async Task ForgetAsync(CancellationToken ct)
    {
        await cache.RemoveAsync(WebCacheKeys.EmailProvider, ct);
        await cache.RemoveAsync(WebCacheKeys.MessagingProvider, ct);
    }
}
