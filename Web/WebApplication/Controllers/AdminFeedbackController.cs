using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>User Feedback: read and delete the ratings and comments members send. Full admins only.</summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin", Policy = "AdminFull")]
[Route("Admin/Feedback")]
public sealed class AdminFeedbackController(FeedbackStore store, ILogger<AdminFeedbackController> logger) : Controller
{
    private const int PageSize = 20;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int? rating, int page = 1, CancellationToken ct = default)
    {
        var query = (q ?? string.Empty).Trim();
        if (query.Length > 100) query = query[..100];
        if (rating is < 1 or > 5) rating = null;

        try
        {
            return View(await store.ListAsync(query, rating, page, PageSize, ct));
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Feedback could not be loaded.");
            return View(new FeedbackListView
            {
                Query = query,
                Rating = rating,
                Error = "Feedback could not be loaded. Check that the database is running and that Database\\042_feedback.sql has been run."
            });
        }
    }

    /// <summary>Deletes one entry, then returns to the same page and filters.</summary>
    [HttpPost("delete/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, string? q, int? rating, int page = 1, CancellationToken ct = default)
    {
        try
        {
            var removed = await store.DeleteAsync(id, ct);
            logger.LogInformation("Admin {Admin} deleted feedback {FeedbackId}: {Removed}", User.Identity?.Name, id, removed);
            TempData[removed ? "Notice" : "Error"] = removed ? "The feedback was deleted." : "That feedback was already deleted.";
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Feedback {FeedbackId} could not be deleted.", id);
            TempData["Error"] = "The feedback was not deleted. Please try again.";
        }
        return RedirectToAction(nameof(Index), new { q, rating, page });
    }
}
