using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// Admin > Plan Links: tick which member sidebar links each payment plan shows (No plan, Starter, Premium, Advance),
/// and edit the Welcome page that members without a paid plan see after signing in.
/// </summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/PlanLinks")]
public sealed class AdminPlanLinksController(SidebarLinkStore links, PlanLinkStore planLinks, ILogger<AdminPlanLinksController> logger) : Controller
{
    private string Actor => User.Identity?.Name ?? "admin";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Plan Links";
        ViewData["Active"] = "plan-links";

        var model = new AdminPlanLinksViewModel { Welcome = await planLinks.GetWelcomeAsync(ct), Plans = await planLinks.PlansAsync(ct) };
        try
        {
            model.Links = await links.GetAllAsync(ct);
            model.Matrix = await planLinks.GetAsync(ct);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Could not load sidebar links for Plan Links");
            model.LoadError = "The links could not be loaded. Check the database connection.";
        }
        return View("~/Views/AdminPlanLinks/Index.cshtml", model);
    }

    [HttpPost("Save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(CancellationToken ct)
    {
        var form = Request.Form;
        IReadOnlyList<SidebarLink> all;
        try
        {
            all = await links.GetAllAsync(ct);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Could not load sidebar links while saving Plan Links");
            return Fail("The links could not be loaded. Check the database connection.");
        }

        // Only ids that really exist are saved, whatever the form sends.
        var known = all.Select(l => l.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var listed = form["links"].Where(id => id is not null && known.Contains(id)).Select(id => id!).Distinct().ToList();
        var ticked = (await planLinks.PlansAsync(ct)).ToDictionary(
            p => p.Code,
            p => (IReadOnlySet<string>)form["plan_" + p.Code].Where(id => id is not null && known.Contains(id)).Select(id => id!).ToHashSet(StringComparer.OrdinalIgnoreCase));

        try
        {
            await planLinks.SaveAsync(listed, ticked, ct);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Could not save Plan Links");
            return Fail("The plan links could not be saved. Check that Database\\046_sidebar_link_plans.sql has been run.");
        }

        logger.LogInformation("Plan links saved by {Actor}", Actor);
        TempData["Notice"] = "Plan links saved. Members see the new menu within two minutes (or when they sign in again).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("SaveWelcome")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveWelcome(string? heading, string? message, string? buttonText, CancellationToken ct)
    {
        heading = (heading ?? "").Trim();
        message = (message ?? "").Trim();
        buttonText = (buttonText ?? "").Trim();

        if (heading.Length is < 1 or > 120) return Fail("The heading must be 1 to 120 characters.");
        if (message.Length is < 1 or > 2000) return Fail("The message must be 1 to 2,000 characters.");
        if (buttonText.Length is < 1 or > 40) return Fail("The button text must be 1 to 40 characters.");

        try
        {
            await planLinks.SaveWelcomeAsync(new WelcomePageText(heading, message, buttonText), Actor, ct);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Could not save the Welcome page");
            return Fail("The Welcome page could not be saved. Check that Database\\046_sidebar_link_plans.sql has been run.");
        }

        logger.LogInformation("Welcome page text saved by {Actor}", Actor);
        TempData["Notice"] = "Welcome page saved.";
        return RedirectToAction(nameof(Index), null, "welcome-page");
    }

    private IActionResult Fail(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Index));
    }
}
