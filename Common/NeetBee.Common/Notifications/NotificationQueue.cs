using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace iTutor.Common.Notifications;

/// <summary>
/// Sends notifications after the request has finished. Use it for messages whose delivery does not change the result
/// (sign-in and sign-out alerts, welcome emails, payment receipts), so a slow mail server never delays the user.
/// Use <see cref="INotificationClient"/> when the caller must know whether the message was sent (one-time codes).
/// </summary>
public interface INotificationQueue
{
    /// <summary>Queues one notification and returns at once. A failed delivery is logged.</summary>
    void Enqueue(NotificationChannel channel, string recipient, NotificationType type, NotificationData data);
}

/// <summary>
/// In-memory queue and the background workers that empty it. On a normal shutdown, queued messages are sent first
/// (within the host's shutdown time); messages still waiting when the process is killed are lost.
/// </summary>
public sealed class NotificationQueue(IServiceScopeFactory scopes, ILogger<NotificationQueue> logger) : BackgroundService, INotificationQueue
{
    private const int Capacity = 1000;
    private const int Workers = 4;   // one slow delivery does not hold up the others

    private sealed record Item(NotificationChannel Channel, string Recipient, NotificationType Type, NotificationData Data);

    private readonly Channel<Item> queue = Channel.CreateBounded<Item>(Capacity);

    public void Enqueue(NotificationChannel channel, string recipient, NotificationType type, NotificationData data)
    {
        if (!queue.Writer.TryWrite(new Item(channel, recipient, type, data)))
            logger.LogError("{Type} {Channel} notification dropped: the queue is full or the service is stopping", type, channel);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, Workers).Select(_ => Task.Run(WorkAsync, CancellationToken.None)));

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        queue.Writer.TryComplete();   // the workers finish what is queued, then end
        return base.StopAsync(cancellationToken);
    }

    private async Task WorkAsync()
    {
        await foreach (var item in queue.Reader.ReadAllAsync())
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var client = scope.ServiceProvider.GetRequiredService<INotificationClient>();
                if (!await client.SendAsync(item.Channel, item.Recipient, item.Type, item.Data, CancellationToken.None))
                    logger.LogWarning("{Type} {Channel} notification was not sent", item.Type, item.Channel);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "{Type} {Channel} notification failed", item.Type, item.Channel);
            }
        }
    }
}
