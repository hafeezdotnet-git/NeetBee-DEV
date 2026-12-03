using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// Admin WhatsApp: the inbox of received and sent messages, and Compose to send text, an image, or an image with text
/// to all users, selected users, or one number.
/// </summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "PermMessages")]
[Route("Admin/WhatsApp")]
public sealed class AdminWhatsAppController(WhatsAppStore store, WhatsAppClient client, ProviderSettingsStore providers, ILogger<AdminWhatsAppController> logger) : Controller
{
    private const int MaxRecipientsPerSend = 1000;
    private const int MaxMessageLength = 1024;
    private const long MaxImageBytes = 5L * 1024 * 1024;
    private static readonly string[] AllowedImageTypes = ["image/jpeg", "image/png"];
    private static readonly TimeSpan GapBetweenSends = TimeSpan.FromMilliseconds(120);

    [HttpGet("Inbox")]
    public async Task<IActionResult> Inbox(CancellationToken cancellationToken)
    {
        ViewData["Active"] = "whatsapp";
        try
        {
            var rows = await store.RecentAsync(300, cancellationToken);
            return View(new WhatsAppInboxPage(rows, client.IsConfigured));
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "WhatsApp messages table unavailable. Run script 027.");
            return View(new WhatsAppInboxPage(Array.Empty<WhatsAppMessageRow>(), client.IsConfigured,
                "The WhatsApp messages table is not set up yet. Run script 027."));
        }
    }

    [HttpGet("Send")]
    public async Task<IActionResult> Send(CancellationToken cancellationToken)
    {
        ViewData["Active"] = "whatsapp";
        var recipients = await store.RecipientsAsync(cancellationToken);
        ViewData["Toast"] = TempData["WhatsAppResult"] as string;
        ViewData["CanSendImages"] = client.CanSendImages;
        return View(new WhatsAppSendPage(recipients, client.IsConfigured, TempData["WhatsAppError"] as string));
    }

    [HttpPost("Send"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(WhatsAppSendForm form, CancellationToken cancellationToken)
    {
        // Sending is blocked while SMS and WhatsApp are switched off on Admin > WhatsApp Provider.
        var messagingSettings = await providers.GetMessagingAsync(cancellationToken);
        if (messagingSettings is not null && !messagingSettings.IsEnabled)
        {
            TempData["Error"] = "SMS and WhatsApp sending is off. Turn it on at Admin > WhatsApp Provider.";
            return RedirectToAction(nameof(Inbox));
        }

        var message = (form.Message ?? string.Empty).Trim();
        var image = form.Image is { Length: > 0 } ? form.Image : null;

        // Who gets it: one typed number, or the chosen users (all, or the ticked ones).
        var destinations = new List<string>();
        var skipped = 0;
        string? error = null;

        if (form.Audience == "single")
        {
            var single = client.NormalizePhone(form.SingleNumber ?? string.Empty);
            if (single is null) error = "Enter a valid mobile number, for example 9876543210 or +919876543210.";
            else destinations.Add(single);
        }
        else
        {
            var everyone = await store.RecipientsAsync(cancellationToken);
            var chosen = form.Audience == "all"
                ? everyone
                : everyone.Where(r => form.UserIds.Contains(r.UserId)).ToList();
            foreach (var recipient in chosen)
            {
                var digits = client.NormalizePhone(recipient.MobileNumber);
                if (digits is null) skipped++;
                else destinations.Add(digits);
            }
        }

        error ??= ValidateCompose(message, image, destinations.Count);
        if (error is not null)
        {
            TempData["WhatsAppError"] = error;
            return RedirectToAction(nameof(Send));
        }

        // Upload the image once and reuse its id for every recipient.
        string? mediaId = null;
        if (image is not null)
        {
            using var buffer = new MemoryStream();
            await image.CopyToAsync(buffer, cancellationToken);
            var (uploadedId, uploadError) = await client.UploadImageAsync(buffer.ToArray(), image.FileName, image.ContentType, cancellationToken);
            if (uploadError is not null)
            {
                TempData["WhatsAppError"] = uploadError;
                return RedirectToAction(nameof(Send));
            }
            mediaId = uploadedId;
        }

        // The image template needs body text, so an image-only message sends a single full stop.
        var text = message.Length > 0 ? message : ".";
        var stored = image is null ? message : ("[image] " + message).Trim();
        var sentBy = User.Identity?.Name;
        var sent = 0;
        var failed = 0;

        foreach (var destination in destinations)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = await client.SendAsync(destination, text, mediaId, cancellationToken);
            await store.SaveAsync(destination, "out", stored, result.MessageId, result.Success ? "sent" : "failed", sentBy, cancellationToken);

            if (result.Success) sent++;
            else failed++;

            await Task.Delay(GapBetweenSends, cancellationToken);
        }

        logger.LogInformation("WhatsApp send by {User}: {Sent} sent, {Failed} failed, {Skipped} skipped, image {HasImage}",
            sentBy, sent, failed, skipped, image is not null);
        TempData["WhatsAppResult"] = $"Sent to {sent}. Failed: {failed}. Skipped (no valid number): {skipped}.";
        return RedirectToAction(nameof(Send));
    }

    private string? ValidateCompose(string message, IFormFile? image, int recipientCount)
    {
        if (!client.IsConfigured) return "WhatsApp is not configured yet. Set the WhatsApp settings first.";
        if (message.Length == 0 && image is null) return "Type a message or attach an image.";
        if (message.Length > MaxMessageLength) return $"Messages can be at most {MaxMessageLength} characters.";
        if (image is not null && !AllowedImageTypes.Contains(image.ContentType)) return "Images must be JPEG or PNG.";
        if (image is not null && image.Length > MaxImageBytes) return "Images must be 5 MB or smaller.";
        if (image is not null && !client.CanSendImages) return "Image messages are not set up yet. Set WhatsApp:ImageTemplateName first.";
        if (recipientCount == 0) return "Choose at least one recipient with a valid mobile number.";
        if (recipientCount > MaxRecipientsPerSend) return $"You can send to at most {MaxRecipientsPerSend} recipients at once.";
        return null;
    }
}
