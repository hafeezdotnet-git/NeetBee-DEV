using System.Net.Http.Json;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Sends email through the notification service, in batches, with the shared API key.</summary>
public sealed class EmailDeliveryClient(HttpClient http, IConfiguration configuration, ILogger<EmailDeliveryClient> logger) : IEmailDeliveryClient
{
    private const int BatchSize = 500;

    private sealed record SendResponse(int Sent, int Failed);

    public async Task<EmailSendResult> SendAsync(IReadOnlyList<string> recipients, string subject, string htmlBody, CancellationToken ct)
    {
        var apiKey = configuration["NotificationService:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogError("NotificationService:ApiKey is not set, so no email can be sent");
            return new EmailSendResult(0, recipients.Count, "NotificationService:ApiKey is not set.");
        }

        var sent = 0;
        var failed = 0;
        string? error = null;

        for (var start = 0; start < recipients.Count; start += BatchSize)
        {
            var batch = recipients.Skip(start).Take(BatchSize).ToArray();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "api/emails/custom")
                {
                    Content = JsonContent.Create(new { recipients = batch, subject, htmlBody })
                };
                request.Headers.Add("X-Api-Key", apiKey);

                using var response = await http.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    logger.LogWarning("Email batch rejected with status {Status}", (int)response.StatusCode);
                    failed += batch.Length;
                    error = $"The notification service returned {(int)response.StatusCode}.";
                    continue;
                }

                var result = await response.Content.ReadFromJsonAsync<SendResponse>(cancellationToken: ct);
                sent += result?.Sent ?? 0;
                failed += result?.Failed ?? 0;
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning(ex, "Email batch could not reach the notification service");
                failed += batch.Length;
                error = "The notification service could not be reached.";
            }
        }

        return new EmailSendResult(sent, failed, error);
    }
}
