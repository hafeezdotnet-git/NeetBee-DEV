using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Admin > Payment Plans: edit the name, prices, badge and features of each plan. The member pages read these values.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/Plans")]
public sealed class AdminPlansController(PaymentPlanStore plans, ILogger<AdminPlansController> logger) : Controller
{
    private const int MaxFeatures = 12;
    private const int MaxFeatureLength = 120;
    private const int MaxPrice = 100_000;

    private string Actor => User.Identity?.Name ?? "admin";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Payment Plans";
        ViewData["Active"] = "plans";
        return View(await plans.ListAsync(ct));
    }

    [HttpPost("Save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(
        string key, string? name, string? subtitle, int oldPrice, int price, bool featured, string? features,
        CancellationToken ct)
    {
        name = (name ?? string.Empty).Trim();
        subtitle = (subtitle ?? string.Empty).Trim();
        var lines = (features ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (await plans.GetAsync(key ?? string.Empty, ct) is null) return Fail("That plan does not exist.");
        if (name.Length is < 1 or > 40) return Fail("Plan name must be 1 to 40 characters.");
        if (subtitle.Length > 120) return Fail("Subtitle must be 120 characters or fewer.");
        if (price < 0 || oldPrice < 0 || price > MaxPrice || oldPrice > MaxPrice)
            return Fail($"Prices must be between 0 and {MaxPrice:N0} rupees.");
        if (oldPrice < price) return Fail("The old price must be the same as or higher than the price.");
        if (lines.Length is < 1 or > MaxFeatures) return Fail($"Add between 1 and {MaxFeatures} features, one per line.");
        if (lines.Any(l => l.Length > MaxFeatureLength)) return Fail($"Each feature must be {MaxFeatureLength} characters or fewer.");

        try
        {
            if (await plans.UpdateAsync(key!, name, subtitle, oldPrice, price, featured, lines, Actor, ct))
            {
                TempData["Notice"] = $"{name} saved. The member pages now show these values.";
            }
            else
            {
                TempData["Error"] = "That plan no longer exists.";
            }
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            logger.LogError(ex, "Could not save payment plan {PlanKey}", key);
            TempData["Error"] = "The plan could not be saved. Check the database connection and that migration 035 has run.";
        }

        return RedirectToAction(nameof(Index));
    }

    private IActionResult Fail(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Index));
    }
}
