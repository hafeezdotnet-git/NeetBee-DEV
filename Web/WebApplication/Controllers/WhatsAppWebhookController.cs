using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// WhatsApp Cloud API webhook at /api/whatsapp/webhook.
/// GET: Meta sends hub.mode, hub.verify_token and hub.challenge once to check the URL; the challenge is echoed back.
/// POST: Meta sends incoming messages and delivery status updates, signed with the app secret (X-Hub-Signature-256).
/// Settings: WhatsApp:VerifyToken and WhatsApp:AppSecret (environment variables WhatsApp__VerifyToken and WhatsApp__AppSecret).
/// Incoming text messages and status updates are saved to dbo.WhatsAppMessages (script 027).
/// </summary>
[ApiController]
[Route("api/whatsapp/webhook")]
[AllowAnonymous]
public sealed class WhatsAppWebhookController(
    IConfiguration configuration,
    WhatsAppStore store,
    ILogger<WhatsAppWebhookController> logger) : ControllerBase
{
    [HttpGet]
    public IActionResult Verify(
        [FromQuery(Name = "hub.mode")] string? mode,
        [FromQuery(Name = "hub.verify_token")] string? verifyToken,
        [FromQuery(Name = "hub.challenge")] string? challenge)
    {
        var expected = configuration["WhatsApp:VerifyToken"];
        var tokenMatches = !string.IsNullOrEmpty(expected)
            && verifyToken is not null
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(verifyToken), Encoding.UTF8.GetBytes(expected));

        if (mode == "subscribe" && tokenMatches && challenge is not null)
        {
            logger.LogInformation("WhatsApp webhook verified");
            return Content(challenge, "text/plain", Encoding.UTF8);
        }

        logger.LogWarning("WhatsApp webhook verification failed");
        return StatusCode(StatusCodes.Status403Forbidden);
    }

    [HttpPost]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, cancellationToken);
        var body = buffer.ToArray();

        var secret = configuration["WhatsApp:AppSecret"];
        if (string.IsNullOrEmpty(secret) || !IsValidSignature(body, Request.Headers["X-Hub-Signature-256"].ToString(), secret))
        {
            logger.LogWarning("WhatsApp webhook rejected: missing or invalid signature");
            return StatusCode(StatusCodes.Status401Unauthorized);
        }

        using var document = JsonDocument.Parse(body);
        if (document.RootElement.TryGetProperty("entry", out var entries) && entries.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in entries.EnumerateArray())
            {
                if (!entry.TryGetProperty("changes", out var changes) || changes.ValueKind != JsonValueKind.Array) continue;
                foreach (var change in changes.EnumerateArray())
                {
                    if (!change.TryGetProperty("value", out var value)) continue;
                    await SaveIncomingAsync(value, cancellationToken);
                    await SaveStatusesAsync(value, cancellationToken);
                }
            }
        }

        return Ok();
    }

    private async Task SaveIncomingAsync(JsonElement value, CancellationToken cancellationToken)
    {
        if (!value.TryGetProperty("messages", out var messages) || messages.ValueKind != JsonValueKind.Array) return;

        foreach (var message in messages.EnumerateArray())
        {
            var from = message.TryGetProperty("from", out var f) ? f.GetString() : null;
            var id = message.TryGetProperty("id", out var i) ? i.GetString() : null;
            var type = message.TryGetProperty("type", out var t) ? t.GetString() : null;
            var text = type == "text" && message.TryGetProperty("text", out var textObject) && textObject.TryGetProperty("body", out var b)
                ? b.GetString()
                : null;

            if (string.IsNullOrEmpty(from)) continue;

            try
            {
                await store.SaveAsync(from, "in", text ?? $"[{type ?? "message"}]", id, null, null, cancellationToken);
            }
            catch (SqlException ex)
            {
                logger.LogError(ex, "Could not save an incoming WhatsApp message");
            }
        }
    }

    private async Task SaveStatusesAsync(JsonElement value, CancellationToken cancellationToken)
    {
        if (!value.TryGetProperty("statuses", out var statuses) || statuses.ValueKind != JsonValueKind.Array) return;

        foreach (var status in statuses.EnumerateArray())
        {
            var id = status.TryGetProperty("id", out var i) ? i.GetString() : null;
            var state = status.TryGetProperty("status", out var s) ? s.GetString() : null;
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(state)) continue;

            try
            {
                await store.UpdateStatusAsync(id, state, cancellationToken);
            }
            catch (SqlException ex)
            {
                logger.LogError(ex, "Could not save a WhatsApp delivery status");
            }
        }
    }

    private static bool IsValidSignature(byte[] body, string header, string secret)
    {
        const string prefix = "sha256=";
        if (!header.StartsWith(prefix, StringComparison.Ordinal)) return false;

        byte[] received;
        try
        {
            received = Convert.FromHexString(header[prefix.Length..].Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
        return received.Length == expected.Length && CryptographicOperations.FixedTimeEquals(received, expected);
    }
}
