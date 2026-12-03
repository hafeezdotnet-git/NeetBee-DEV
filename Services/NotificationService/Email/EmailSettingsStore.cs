using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using iTutor.NotificationService.Configuration;

namespace iTutor.NotificationService.Email;

/// <summary>
/// The SMTP settings saved on the Admin > Email Provider page (dbo.EmailSettings). Read for every send,
/// cached for one minute. When the row or the database is unavailable, the Email section of configuration is used.
/// </summary>
public sealed class EmailSettingsStore(
    IConfiguration configuration,
    IOptions<EmailOptions> fallback,
    ILogger<EmailSettingsStore> logger)
{
    private static readonly TimeSpan CacheTime = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim gate = new(1, 1);
    private EmailOptions? cached;
    private DateTime cachedAtUtc = DateTime.MinValue;

    public async Task<EmailOptions> GetAsync(CancellationToken cancellationToken)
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
                return fallback.Value; // Not cached, so the database is tried again on the next send.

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

    private async Task<EmailOptions?> LoadAsync(CancellationToken cancellationToken)
    {
        var connectionString = configuration.GetConnectionString("NeetBee");
        if (string.IsNullOrWhiteSpace(connectionString))
            return null;

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(
                "SELECT Host, Port, UseSsl, UserName, [Password], FromAddress, FromName, IsEnabled FROM dbo.EmailSettings WHERE Id = 1;", connection);
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
                return null;

            var defaults = fallback.Value;
            var storedPassword = reader.GetString(4);
            return new EmailOptions
            {
                Host = reader.GetString(0),
                Port = reader.GetInt32(1),
                UseSsl = reader.GetBoolean(2),
                UserName = reader.GetString(3),
                // An empty stored password means the password from user secrets or environment is used.
                Password = string.IsNullOrEmpty(storedPassword) ? defaults.Password : storedPassword,
                FromAddress = reader.GetString(5),
                FromName = reader.GetString(6),
                IsEnabled = reader.GetBoolean(7)
            };
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Email settings could not be read from the database. The Email configuration section is used.");
            return null;
        }
    }
}
