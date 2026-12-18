using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Email to Users: search users, pick recipients or all active users, and send an email.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin", Policy = "PermEmail")]
[Route("Admin/Email")]
public sealed class AdminEmailController(
    EmailRecipientStore recipients,
    IEmailDeliveryClient delivery,
    ProviderSettingsStore providers,
    ILogger<AdminEmailController> logger) : Controller
{
    public sealed record SendRequest(int[]? UserIds, bool AllUsers, string? Subject, string? Message);

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Email to Users";
        ViewData["Active"] = "email";
        ViewData["ActiveCount"] = await recipients.ActiveCountAsync(ct);
        return View();
    }

    [HttpGet("Search")]
    public async Task<IActionResult> Search(string? q, CancellationToken ct)
    {
        var text = (q ?? string.Empty).Trim();
        if (text.Length < 2) return Json(Array.Empty<EmailRecipient>());
        if (text.Length > 100) text = text[..100];
        return Json(await recipients.SearchAsync(text, ct));
    }

    [HttpPost("Send")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send([FromBody] SendRequest request, CancellationToken ct)
    {
        var subject = (request.Subject ?? string.Empty).Trim();
        var message = (request.Message ?? string.Empty).Trim();
        if (subject.Length is < 1 or > 200)
            return BadRequest(new { error = "Enter a subject of 1 to 200 characters." });
        if (message.Length == 0)
            return BadRequest(new { error = "Write a message before sending." });
        if (message.Length > 100000)
            return BadRequest(new { error = "The message is too long. Keep it under 100,000 characters." });

        IReadOnlyList<EmailRecipient> list = request.AllUsers
            ? await recipients.AllActiveAsync(ct)
            : await recipients.ByIdsAsync((request.UserIds ?? []).Where(id => id > 0).ToArray(), ct);
        if (list.Count == 0)
            return BadRequest(new { error = "Choose at least one user, or choose send to all." });

        // Sending is blocked while email is switched off on Admin > Email Provider.
        var emailSettings = await providers.GetEmailAsync(ct);
        if (emailSettings is not null && !emailSettings.IsEnabled)
            return BadRequest(new { error = "Email sending is off. Turn it on at Admin > Email Provider." });

        // The body is HTML written in the Code tab. The preview shows the same HTML.
        var html = message;

        var result = await delivery.SendAsync(list.Select(r => r.Email).ToArray(), subject, html, ct);
        logger.LogInformation("Admin email to {Total} recipients: {Sent} sent, {Failed} failed", list.Count, result.Sent, result.Failed);

        return Json(new { total = list.Count, sent = result.Sent, failed = result.Failed, error = result.Error });
    }
}
