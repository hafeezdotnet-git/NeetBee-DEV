namespace iTutor.NotificationService.Email;

/// <summary>Result of a custom email. <see cref="Error"/> is set when nothing was sent because the request was not valid.</summary>
public sealed record CustomEmailResult(int Sent, int Failed, string? Error = null);

/// <summary>Checks and sends one custom email (any subject and HTML body) to a list of addresses.</summary>
public interface ICustomEmailService
{
    Task<CustomEmailResult> SendAsync(IEnumerable<string?>? recipients, string? subject, string? htmlBody, CancellationToken cancellationToken);
}

public sealed class CustomEmailService(IEmailSender email, ILogger<CustomEmailService> logger) : ICustomEmailService
{
    private const int MaxRecipientsPerCall = 500;

    public async Task<CustomEmailResult> SendAsync(IEnumerable<string?>? recipients, string? subject, string? htmlBody, CancellationToken cancellationToken)
    {
        var addresses = (recipients ?? [])
            .Select(r => r?.Trim() ?? string.Empty)
            .Where(r => r.Length is > 3 and <= 254 && r.Contains('@'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var title = (subject ?? string.Empty).Trim();
        var body = htmlBody ?? string.Empty;

        if (addresses.Count == 0)
            return new CustomEmailResult(0, 0, "No valid email addresses were given.");
        if (addresses.Count > MaxRecipientsPerCall)
            return new CustomEmailResult(0, 0, $"Send at most {MaxRecipientsPerCall} recipients per call.");
        if (title.Length is < 1 or > 200)
            return new CustomEmailResult(0, 0, "Subject must be 1 to 200 characters.");
        if (body.Trim().Length == 0 || body.Length > 500_000)
            return new CustomEmailResult(0, 0, "The message body is required and must be under 500,000 characters.");

        var sent = 0;
        var failed = 0;
        foreach (var address in addresses)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await email.SendAsync(address, title, body, cancellationToken)) sent++;
            else failed++;
        }

        logger.LogInformation("Custom email: {Sent} sent, {Failed} failed", sent, failed);
        return new CustomEmailResult(sent, failed);
    }
}
