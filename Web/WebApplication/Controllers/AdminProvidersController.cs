using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Admin Email Provider and WhatsApp Provider pages. The NotificationService reads these settings from the database.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/Providers")]
public sealed partial class AdminProvidersController(
    ProviderSettingsStore store,
    ILogger<AdminProvidersController> logger) : Controller
{
    private string Actor => User.Identity?.Name ?? "admin";

    [HttpGet("Email")]
    public async Task<IActionResult> Email(CancellationToken ct)
    {
        ViewData["Title"] = "Email Provider";
        ViewData["Active"] = "email-provider";
        var settings = await store.GetEmailAsync(ct);
        if (settings is null)
            TempData["Error"] = "The email settings row is missing. Run Database\\028_email_settings.sql.";
        return View(settings);
    }

    [HttpPost("Email/Save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveEmail(
        string host, int port, bool useSsl, string userName, string password, string fromAddress, string fromName, CancellationToken ct)
    {
        host = (host ?? string.Empty).Trim();
        userName = (userName ?? string.Empty).Trim();
        fromAddress = (fromAddress ?? string.Empty).Trim();
        fromName = (fromName ?? string.Empty).Trim();

        if (host.Length is < 1 or > 200) return FailEmail("Host is required and must be under 200 characters.");
        if (port is < 1 or > 65535) return FailEmail("Port must be between 1 and 65535.");
        if (userName.Length > 256) return FailEmail("User name must be under 256 characters.");
        if ((password ?? string.Empty).Length > 256) return FailEmail("Password must be under 256 characters.");
        if (fromAddress.Length is < 3 or > 256 || !EmailAddressPattern().IsMatch(fromAddress))
            return FailEmail("From address must be a valid email address.");
        if (fromName.Length is < 1 or > 200) return FailEmail("From name is required and must be under 200 characters.");

        var settings = new EmailProviderSettings(host, port, useSsl, userName, fromAddress, fromName, false, null, DateTime.UtcNow, true);
        await store.SaveEmailAsync(settings, password, Actor, ct);
        logger.LogInformation("Email provider settings saved by {Actor} (host {Host}, port {Port})", Actor, host, port);
        TempData["Notice"] = "Email settings saved. The next email uses them, within about a minute.";
        return RedirectToAction(nameof(Email));
    }

    [HttpGet("WhatsApp")]
    public async Task<IActionResult> WhatsApp(CancellationToken ct)
    {
        ViewData["Title"] = "WhatsApp Provider";
        ViewData["Active"] = "whatsapp-provider";
        var settings = await store.GetMessagingAsync(ct);
        if (settings is null)
            TempData["Error"] = "The messaging settings row is missing. Run Database\\029_messaging_settings.sql.";
        return View(settings);
    }

    [HttpPost("WhatsApp/Save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveWhatsApp(
        string provider, string accountSid, string authToken, string smsFrom, string whatsAppFrom, string baseUrl, CancellationToken ct)
    {
        provider = (provider ?? string.Empty).Trim();
        accountSid = (accountSid ?? string.Empty).Trim();
        smsFrom = (smsFrom ?? string.Empty).Trim();
        whatsAppFrom = (whatsAppFrom ?? string.Empty).Trim();
        baseUrl = (baseUrl ?? string.Empty).Trim();

        if (provider is not ("Stub" or "Twilio")) return FailWhatsApp("Provider must be Stub or Twilio.");
        if (accountSid.Length > 100) return FailWhatsApp("Account SID is too long.");
        if ((authToken ?? string.Empty).Length > 100) return FailWhatsApp("Auth token is too long.");
        if (provider == "Twilio" && !AccountSidPattern().IsMatch(accountSid))
            return FailWhatsApp("Twilio Account SID must start with AC followed by 32 letters or digits.");
        if (smsFrom.Length > 0 && !PhonePattern().IsMatch(smsFrom)) return FailWhatsApp("SMS sender must be in +country number form, e.g. +919876543210.");
        if (whatsAppFrom.Length > 0 && !PhonePattern().IsMatch(whatsAppFrom)) return FailWhatsApp("WhatsApp sender must be in +country number form.");
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return FailWhatsApp("Base URL must be an https address, e.g. https://api.twilio.com/.");

        var settings = new MessagingProviderSettings(provider, accountSid, smsFrom, whatsAppFrom, baseUrl, false, null, DateTime.UtcNow, true);
        await store.SaveMessagingAsync(settings, authToken, Actor, ct);
        logger.LogInformation("Messaging provider settings saved by {Actor} (provider {Provider})", Actor, provider);
        TempData["Notice"] = "WhatsApp and SMS settings saved. The next message uses them, within about a minute.";
        return RedirectToAction(nameof(WhatsApp));
    }

    [HttpPost("Email/Enabled")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetEmailEnabled(bool enabled, CancellationToken ct)
    {
        if (!await store.SetEmailEnabledAsync(enabled, Actor, ct))
        {
            TempData["Error"] = "The email settings row is missing. Run Database\\028_email_settings.sql.";
            return RedirectToAction(nameof(Email));
        }
        logger.LogInformation("Email sending {State} by {Actor}", enabled ? "enabled" : "disabled", Actor);
        TempData["Notice"] = enabled ? "Email sending is on." : "Email sending is off. No emails will be sent.";
        return RedirectToAction(nameof(Email));
    }

    [HttpPost("WhatsApp/Enabled")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetMessagingEnabled(bool enabled, CancellationToken ct)
    {
        if (!await store.SetMessagingEnabledAsync(enabled, Actor, ct))
        {
            TempData["Error"] = "The messaging settings row is missing. Run Database\\029_messaging_settings.sql.";
            return RedirectToAction(nameof(WhatsApp));
        }
        logger.LogInformation("SMS and WhatsApp sending {State} by {Actor}", enabled ? "enabled" : "disabled", Actor);
        TempData["Notice"] = enabled ? "SMS and WhatsApp sending is on." : "SMS and WhatsApp sending is off. No messages will be sent.";
        return RedirectToAction(nameof(WhatsApp));
    }

    private IActionResult FailEmail(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Email));
    }

    private IActionResult FailWhatsApp(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(WhatsApp));
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailAddressPattern();

    [GeneratedRegex(@"^AC[A-Za-z0-9]{32}$")]
    private static partial Regex AccountSidPattern();

    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex PhonePattern();
}
