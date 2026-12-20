using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>Admin > Payment Plans: edit the name, prices, badge and features of each plan. The member pages read these values.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/Plans")]
public sealed class AdminPlansController(PaymentPlanStore plans, PlanLinkStore planLinks, ILogger<AdminPlansController> logger) : Controller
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

    /// <summary>
    /// Adds a plan. Its code is made from the name (e.g. "Crash Course" -> crash-course). It is shown after the
    /// existing plans, counts as the highest plan, and gets the same menu links as the plan chosen in "copyLinksFrom".
    /// </summary>
    [HttpPost("Add")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(
        string? name, string? subtitle, string? headerText, int oldPrice, int price, string? features, string? copyLinksFrom,
        CancellationToken ct)
    {
        name = (name ?? string.Empty).Trim();
        subtitle = (subtitle ?? string.Empty).Trim();
        headerText = (headerText ?? string.Empty).Trim();
        var lines = (features ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (name.Length is < 1 or > 40) return FailAdd("Plan name must be 1 to 40 characters.");
        if (subtitle.Length > 120 || headerText.Length > 120) return FailAdd("Subtitle and card header must be 120 characters or fewer.");
        if (price < 0 || oldPrice < 0 || price > MaxPrice || oldPrice > MaxPrice)
            return FailAdd($"Prices must be between 0 and {MaxPrice:N0} rupees.");
        if (oldPrice < price) return FailAdd("The old price must be the same as or higher than the price.");
        if (lines.Length is < 1 or > MaxFeatures) return FailAdd($"Add between 1 and {MaxFeatures} features, one per line.");
        if (lines.Any(l => l.Length > MaxFeatureLength)) return FailAdd($"Each feature must be {MaxFeatureLength} characters or fewer.");

        try
        {
            var existing = await plans.ListAsync(ct);
            if (existing.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                return FailAdd($"A plan called \"{name}\" already exists.");

            var key = UniqueKey(name, existing.Select(p => p.Key));
            var sortOrder = existing.Count == 0 ? 10 : existing.Max(p => p.SortOrder) + 10;
            await plans.AddAsync(key, name, subtitle, headerText, oldPrice, price, lines, sortOrder, Actor, ct);

            var from = (copyLinksFrom ?? string.Empty).Trim().ToLowerInvariant();
            if (from == PlanLinkStore.FreeCode || existing.Any(p => string.Equals(p.Key, from, StringComparison.OrdinalIgnoreCase)))
                await planLinks.CopyLinksAsync(from, key, ct);

            logger.LogInformation("Payment plan {PlanKey} ({Name}) added by {Actor}, menu links copied from {From}", key, name, Actor, from);
            TempData["Notice"] = $"{name} added. It is on Plans and Pricing now, and has its own column on Plan Links" +
                                 (from.Length > 0 ? " with the same menu links as the plan you chose." : ".");
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            logger.LogError(ex, "Could not add payment plan {Name}", name);
            TempData["AddFailed"] = "1";
            TempData["Error"] = "The plan could not be added. Check the database connection and that migration 048 has run.";
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// The on/off switch on each plan card. An inactive plan is hidden from members' Plans and Pricing, Welcome and
    /// Checkout pages; members who already have it keep it until it ends. At least one plan must stay active.
    /// </summary>
    [HttpPost("SetActive")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(string? key, bool active, CancellationToken ct)
    {
        try
        {
            var plan = await plans.GetAsync(key ?? string.Empty, ct);
            if (plan is null) return Fail("That plan does not exist.");
            if (plan.IsActive == active) return RedirectToAction(nameof(Index));
            if (!active && (await plans.ListActiveAsync(ct)).Count <= 1)
                return Fail("Keep at least one plan active, so members have something to buy.");

            await plans.SetActiveAsync(plan.Key, active, Actor, ct);
            logger.LogInformation("Payment plan {PlanKey} switched {State} by {Actor}", plan.Key, active ? "on" : "off", Actor);
            TempData["Notice"] = active
                ? $"{plan.Name} is active. Members can see and buy it again."
                : $"{plan.Name} is inactive. Members no longer see it; anyone who already has it keeps it until it ends.";
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            logger.LogError(ex, "Could not switch payment plan {PlanKey}", key);
            TempData["Error"] = "The plan could not be switched. Run Database\\050_payment_plans_active.sql and try again.";
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Removes a plan and its Plan Links column. Refused while any member still has the plan.</summary>
    [HttpPost("Remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(string? key, CancellationToken ct)
    {
        try
        {
            var plan = await plans.GetAsync(key ?? string.Empty, ct);
            if (plan is null) return Fail("That plan does not exist.");
            if ((await plans.ListAsync(ct)).Count <= 1) return Fail("Keep at least one payment plan.");

            var members = await plans.ActiveMemberCountAsync(plan.Key, ct);
            if (members > 0)
                return Fail($"{plan.Name} cannot be removed: {members} member{(members == 1 ? " has" : "s have")} it now. " +
                            "Remove it after their plans end, or edit it instead.");

            await plans.DeleteAsync(plan.Key, ct);
            logger.LogWarning("Payment plan {PlanKey} ({Name}) removed by {Actor}", plan.Key, plan.Name, Actor);
            TempData["Notice"] = $"{plan.Name} removed. It is gone from Plans and Pricing and from Plan Links.";
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            logger.LogError(ex, "Could not remove payment plan {PlanKey}", key);
            TempData["Error"] = "The plan could not be removed. Check the database connection.";
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>"Crash Course 2027" -> "crash-course-2027" (at most 20 characters), made unique among the existing codes.</summary>
    private static string UniqueKey(string name, IEnumerable<string> existingKeys)
    {
        var taken = existingKeys.Select(k => k.ToLowerInvariant()).ToHashSet();
        taken.Add(PlanLinkStore.FreeCode);
        taken.Add("none");

        var slug = System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length == 0) slug = "plan";
        if (slug.Length > 20) slug = slug[..20].TrimEnd('-');

        var key = slug;
        for (var i = 2; taken.Contains(key); i++)
        {
            var suffix = "-" + i;
            key = (slug.Length + suffix.Length > 20 ? slug[..(20 - suffix.Length)] : slug) + suffix;
        }
        return key;
    }

    /// <summary>Like Fail, but reopens the "Add a New Plan" panel so the admin sees where the problem is.</summary>
    private IActionResult FailAdd(string message)
    {
        TempData["AddFailed"] = "1";
        return Fail(message);
    }

    private IActionResult Fail(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Index));
    }
}
