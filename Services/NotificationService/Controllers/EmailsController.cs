using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using iTutor.NotificationService.Configuration;
using iTutor.NotificationService.Email;

namespace iTutor.NotificationService.Controllers;

/// <summary>
/// Sends a custom email (any subject and HTML body) to a list of addresses. Internal endpoint for the web app:
/// it needs the shared key in X-Api-Key, so an end user cannot use it.
/// </summary>
[ApiController]
[Route("api/emails")]
public sealed class EmailsController(
    IEmailSender email,
    IOptions<NotificationApiOptions> apiOptions,
    IHostEnvironment environment,
    ILogger<EmailsController> logger) : ControllerBase
{
    public sealed record CustomEmailRequest(string[]? Recipients, string? Subject, string? HtmlBody);

    private const int MaxRecipientsPerCall = 500;

    [HttpPost("custom")]
    public async Task<IActionResult> SendCustom([FromBody] CustomEmailRequest request, CancellationToken cancellationToken)
    {
        if (!CallerIsAllowed())
            return Problem(detail: "A valid X-Api-Key header is required.", statusCode: StatusCodes.Status401Unauthorized, title: "Not allowed");

        var recipients = (request.Recipients ?? [])
            .Select(r => r?.Trim() ?? string.Empty)
            .Where(r => r.Length is > 3 and <= 254 && r.Contains('@'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var subject = (request.Subject ?? string.Empty).Trim();
        var body = request.HtmlBody ?? string.Empty;

        if (recipients.Count == 0)
            return Problem(detail: "No valid email addresses were given.", statusCode: StatusCodes.Status400BadRequest, title: "Email not sent");
        if (recipients.Count > MaxRecipientsPerCall)
            return Problem(detail: $"Send at most {MaxRecipientsPerCall} recipients per call.", statusCode: StatusCodes.Status400BadRequest, title: "Email not sent");
        if (subject.Length is < 1 or > 200)
            return Problem(detail: "Subject must be 1 to 200 characters.", statusCode: StatusCodes.Status400BadRequest, title: "Email not sent");
        if (body.Trim().Length == 0 || body.Length > 500_000)
            return Problem(detail: "The message body is required and must be under 500,000 characters.", statusCode: StatusCodes.Status400BadRequest, title: "Email not sent");

        var sent = 0;
        var failed = 0;
        foreach (var address in recipients)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await email.SendAsync(address, subject, body, cancellationToken)) sent++;
            else failed++;
        }

        logger.LogInformation("Custom email: {Sent} sent, {Failed} failed", sent, failed);
        return Ok(new { sent, failed });
    }

    private bool CallerIsAllowed()
    {
        var expected = apiOptions.Value.ApiKey;
        if (string.IsNullOrEmpty(expected))
        {
            if (environment.IsDevelopment())
            {
                logger.LogWarning("NotificationApi:ApiKey is not set. Development only: accepting the call without a key.");
                return true;
            }
            logger.LogError("NotificationApi:ApiKey is not set, so every call is rejected. Set NotificationApi__ApiKey.");
            return false;
        }

        var given = Request.Headers[NotificationApiOptions.HeaderName].FirstOrDefault() ?? string.Empty;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected));
    }
}
