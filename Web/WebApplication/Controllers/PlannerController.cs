using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace iTutor.Web.Controllers;

/// <summary>
/// The Study Planner page (My Plan, Study Schedule, Targets, Progress, Settings). The page loads its data from
/// <see cref="PlannerApiController"/>, which only ever returns the signed-in member's own plan.
/// </summary>
[Authorize]
public sealed class PlannerController(ILogger<PlannerController> logger) : Controller
{
    private static readonly string[] Tabs = ["plan", "schedule", "targets", "progress", "settings"];

    public IActionResult Index(string? tab = null)
    {
        logger.LogInformation("GET Planner/Index requested by {UserName}", User.Identity?.Name);
        ViewData["PlannerTab"] = Tabs.Contains(tab, StringComparer.OrdinalIgnoreCase) ? tab!.ToLowerInvariant() : "plan";
        return View();
    }
}
