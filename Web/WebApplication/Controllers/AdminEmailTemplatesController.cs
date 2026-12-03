using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Admin email templates: a grid of templates, a View popup to read or edit one, and delete.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/Templates")]
public sealed class AdminEmailTemplatesController(
    EmailTemplateStore templates,
    ILogger<AdminEmailTemplatesController> logger) : Controller
{
    private string Actor => User.Identity?.Name ?? "admin";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Manage Message Templates";
        ViewData["Active"] = "templates";
        var rows = await templates.ListAsync(ct);
        return View(rows);
    }

    /// <summary>Loads one template for the View popup.</summary>
    [HttpGet("Details/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var template = await templates.GetAsync(id, ct);
        if (template is null) return NotFound();
        return Json(new { id = template.Id, name = template.Name, subject = template.Subject, html = template.HtmlContent, sms = template.SmsText });
    }

    [HttpPost("Save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(int id, string? name, string? subject, string? htmlContent, string? smsText, CancellationToken ct)
    {
        name = (name ?? string.Empty).Trim();
        subject = (subject ?? string.Empty).Trim();
        htmlContent ??= string.Empty;
        smsText = (smsText ?? string.Empty).Trim();

        if (name.Length is < 1 or > 100) return Fail("Name must be 1 to 100 characters.");
        if (subject.Length is < 1 or > 200) return Fail("Subject must be 1 to 200 characters.");
        if (htmlContent.Trim().Length == 0 || htmlContent.Length > 500_000) return Fail("HTML content is required and must be under 500,000 characters.");
        if (smsText.Length > 320) return Fail("SMS text must be 320 characters or fewer.");
        string? sms = smsText.Length == 0 ? null : smsText;

        try
        {
            if (id == 0)
            {
                await templates.InsertAsync(name, subject, htmlContent, sms, Actor, ct);
                TempData["Notice"] = "Template created.";
            }
            else if (await templates.UpdateAsync(id, name, subject, htmlContent, sms, Actor, ct))
            {
                TempData["Notice"] = "Template saved.";
            }
            else
            {
                TempData["Error"] = "That template no longer exists.";
            }
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return Fail("Another template already uses that name.");
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost("Toggle/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id, bool active, CancellationToken ct)
    {
        var changed = await templates.SetActiveAsync(id, active, ct);
        TempData[changed ? "Notice" : "Error"] = !changed
            ? "That template no longer exists."
            : active ? "Template is active." : "Template is inactive.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("Delete/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var deleted = await templates.DeleteAsync(id, ct);
        if (deleted)
        {
            logger.LogInformation("Email template {Id} deleted by {Actor}", id, Actor);
            TempData["Notice"] = "Template deleted.";
        }
        else
        {
            TempData["Error"] = "That template no longer exists.";
        }
        return RedirectToAction(nameof(Index));
    }

    private IActionResult Fail(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Index));
    }
}
