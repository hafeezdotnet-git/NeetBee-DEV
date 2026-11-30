using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Manage User Links: the links in the student dashboard sidebar.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/UserLinks")]
public sealed class AdminUserLinksController(SidebarLinkStore links, ILogger<AdminUserLinksController> logger) : Controller
{
    private static readonly Regex CssClassPattern = new(@"^[A-Za-z0-9_-]+( [A-Za-z0-9_-]+)*$", RegexOptions.CultureInvariant);

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Manage User Links";
        ViewData["Active"] = "links";
        ViewData["Notice"] = TempData["Notice"] as string;
        ViewData["Error"] = TempData["Error"] as string;
        return View(await links.GetAllAsync(ct));
    }

    /// <summary>Saves the name, description and class style from the Edit popup.</summary>
    [HttpPost("edit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, string name, string description, string cssClass, CancellationToken ct)
    {
        var cleanName = (name ?? string.Empty).Trim();
        var cleanDescription = (description ?? string.Empty).Trim();
        var cleanCss = string.Join(' ', (cssClass ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));

        string? error = null;
        if (cleanName.Length is 0 or > 60)
            error = "The link name must be 1 to 60 characters.";
        else if (cleanDescription.Length is 0 or > 120)
            error = "The description must be 1 to 120 characters.";
        else if (cleanCss.Length is 0 or > 60 || !CssClassPattern.IsMatch(cleanCss))
            error = "Class style can use letters, numbers, hyphens and underscores, separated by spaces.";

        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }

        var updated = await links.UpdateAsync(id ?? string.Empty, cleanName, cleanDescription, cleanCss, ct);
        logger.LogInformation("Admin edited sidebar link {LinkId}: {Updated}", id, updated);
        TempData[updated ? "Notice" : "Error"] = updated ? $"\"{cleanName}\" was saved." : "That link could not be found.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Enables or disables a link. The popup sends the new state.</summary>
    [HttpPost("toggle")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(string id, bool enabled, CancellationToken ct)
    {
        var changed = await links.SetEnabledAsync(id ?? string.Empty, enabled, ct);
        logger.LogInformation("Admin set sidebar link {LinkId} enabled={Enabled}: {Changed}", id, enabled, changed);
        TempData[changed ? "Notice" : "Error"] = !changed
            ? "That link could not be found."
            : enabled ? "The link is enabled. Students can see it." : "The link is disabled. Students can no longer see it.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Saves the display order typed in the Order box. Called from the page with fetch.</summary>
    [HttpPost("order")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Order(string id, int order, CancellationToken ct)
    {
        if (order < 0 || order > 100000) return BadRequest("Order must be between 0 and 100000.");
        var changed = await links.SetSortOrderAsync(id ?? string.Empty, order, ct);
        return changed ? Ok() : NotFound();
    }

    /// <summary>Deletes one link (the trash icon on its row).</summary>
    [HttpPost("delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var removed = await links.DeleteAsync(id ?? string.Empty, ct);
        logger.LogInformation("Admin deleted sidebar link {LinkId}: {Removed}", id, removed);
        TempData[removed ? "Notice" : "Error"] = removed ? "The link was deleted." : "That link could not be found.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Deletes every link ticked in the table.</summary>
    [HttpPost("delete-selected")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSelected(List<string>? ids, CancellationToken ct)
    {
        if (ids is null || ids.Count == 0)
        {
            TempData["Error"] = "Tick at least one link to delete.";
            return RedirectToAction(nameof(Index));
        }

        var removed = await links.DeleteManyAsync(ids, ct);
        logger.LogInformation("Admin deleted {Count} sidebar links", removed);
        TempData["Notice"] = $"{removed} link(s) deleted.";
        return RedirectToAction(nameof(Index));
    }
}
