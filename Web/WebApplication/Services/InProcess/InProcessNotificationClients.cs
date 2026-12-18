using iTutor.Common.Notifications;
using iTutor.NotificationService.Email;
using iTutor.NotificationService.Notifications;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Three-tier mode: sends notifications (codes, alerts, receipts) through the notification business layer directly.</summary>
public sealed class InProcessNotificationClient(
    INotificationService notifications, ILogger<InProcessNotificationClient> logger) : INotificationClient
{
    public async Task<bool> SendAsync(NotificationChannel channel, string recipient, NotificationType type, NotificationData data, CancellationToken cancellationToken)
    {
        try
        {
            return await notifications.SendAsync(channel, recipient, type, data, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "A {Type} {Channel} notification could not be sent", type, channel);
            return false;
        }
    }
}

/// <summary>Three-tier mode: sends admin emails through the notification business layer directly, in batches.</summary>
public sealed class InProcessEmailDeliveryClient(ICustomEmailService emails) : IEmailDeliveryClient
{
    private const int BatchSize = 500;

    public async Task<EmailSendResult> SendAsync(IReadOnlyList<string> recipients, string subject, string htmlBody, CancellationToken ct)
    {
        var sent = 0;
        var failed = 0;
        string? error = null;

        foreach (var batch in recipients.Chunk(BatchSize))
        {
            var result = await emails.SendAsync(batch, subject, htmlBody, ct);
            sent += result.Sent;
            failed += result.Error is null ? result.Failed : batch.Length;
            error = result.Error ?? error;
        }

        return new EmailSendResult(sent, failed, error);
    }
}
