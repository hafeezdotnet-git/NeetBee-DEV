using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using iTutor.NotificationService.Configuration;

namespace iTutor.NotificationService.Notifications;

/// <summary>
/// The SMS / WhatsApp provider settings saved on Admin > WhatsApp Provider (dbo.MessagingSettings). Read for every
/// message and cached for one minute. When the row or the database is unavailable, the Messaging section is used.
/// </summary>
public sealed class MessagingSettingsStore(
    IConfiguration configuration,
    IOptions<MessagingOptions> fallback,
    ILogger<MessagingSettingsStore> logger)
{
    private static readonly TimeSpan CacheTime = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim gate = new(1, 1);
    private MessagingOptions? cached;
    private DateTime cachedAtUtc = DateTime.MinValue;

    public async Task<MessagingOptions> GetAsync(CancellationToken cancellationToken)
    {
        if (IsFresh())
            return cached!;

        await gate.WaitAsync(cancellationToken);
        try
        {
            if (IsFresh())
                return cached!;

            var loaded = await LoadAsync(cancellationToken);
            if (loaded is null)
                return fallback.Value; // Not cached, so the database is tried again on the next message.

            cached = loaded;
            cachedAtUtc = DateTime.UtcNow;
            return loaded;
        }
        finally
        {
            gate.Release();
        }
    }

    private bool IsFresh() => cached is not null && DateTime.UtcNow - cachedAtUtc < CacheTime;

    private async Task<MessagingOptions?> LoadAsync(CancellationToken cancellationToken)
    {
        var connectionString = configuration.GetConnectionString("NeetBee");
        if (string.IsNullOrWhiteSpace(connectionString))
            return null;

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(
                "SELECT Provider, AccountSid, AuthToken, SmsFrom, WhatsAppFrom, BaseUrl, IsEnabled FROM dbo.MessagingSettings WHERE Id = 1;", connection);
            await using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
                return null;

            var defaults = fallback.Value;
            var storedToken = reader.GetString(2);
            return new MessagingOptions
            {
                Provider = reader.GetString(0),
                AccountSid = reader.GetString(1),
                // An empty stored token means the token from user secrets or environment is used.
                AuthToken = string.IsNullOrEmpty(storedToken) ? defaults.AuthToken : storedToken,
                SmsFrom = reader.GetString(3),
                WhatsAppFrom = reader.GetString(4),
                BaseUrl = reader.GetString(5),
                IsEnabled = reader.GetBoolean(6)
            };
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Messaging settings could not be read from the database. The Messaging configuration section is used.");
            return null;
        }
    }
}
