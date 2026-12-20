using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

[Authorize]
public sealed class DashboardController(IStudentProgressService progress, IPlannerService planner, IUserPlanService userPlans, ILogger<DashboardController> logger) : Controller
{
    /// <param name="signedIn">1 right after signing in (AccountController.RedirectAfterSignIn).</param>
    public async Task<IActionResult> Index(int signedIn = 0, CancellationToken cancellationToken = default)
    {
        // Members without a paid plan land on the Welcome page after signing in; they can still open the Dashboard.
        if (signedIn == 1 && await userPlans.GetPlanCodeAsync(User, cancellationToken) == "free")
        {
            return RedirectToAction("Welcome", "Study");
        }

        var userName = User.Identity?.Name ?? "Student";
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        logger.LogInformation("GET Dashboard/Index requested by {UserName}", userName);

        var studentProgress = await progress.GetAsync(userId, cancellationToken);

        // Study Planner summary for this member only. Null when there is no plan (or the planner tables are not created yet).
        var plannerSummary = int.TryParse(userId, out var memberId)
            ? await planner.GetDashboardSummaryAsync(memberId, cancellationToken)
            : null;

        return View(new MemberDashboardViewModel { UserName = userName, Progress = studentProgress, Planner = plannerSummary });
    }
}
