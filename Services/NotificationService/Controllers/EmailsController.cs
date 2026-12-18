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
    ICustomEmailService emails,
    IOptions<NotificationApiOptions> apiOptions,
    IHostEnvironment environment,
    ILogger<EmailsController> logger) : ControllerBase
{
    public sealed record CustomEmailRequest(string[]? Recipients, string? Subject, string? HtmlBody);

    [HttpPost("custom")]
    public async Task<IActionResult> SendCustom([FromBody] CustomEmailRequest request, CancellationToken cancellationToken)
    {
        if (!CallerIsAllowed())
            return Problem(detail: "A valid X-Api-Key header is required.", statusCode: StatusCodes.Status401Unauthorized, title: "Not allowed");

        var result = await emails.SendAsync(request.Recipients, request.Subject, request.HtmlBody, cancellationToken);
        return result.Error is null
            ? Ok(new { sent = result.Sent, failed = result.Failed })
            : Problem(detail: result.Error, statusCode: StatusCodes.Status400BadRequest, title: "Email not sent");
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
