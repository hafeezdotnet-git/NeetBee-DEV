using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>The member Feedback page: a star rating with an optional comment.</summary>
[Authorize]
public sealed class FeedbackController(FeedbackStore store, ILogger<FeedbackController> logger) : Controller
{
    private const string SentKey = "FeedbackSent";

    [HttpGet]
    public IActionResult Index()
    {
        ViewData["Sent"] = TempData[SentKey] is true;
        return View(new FeedbackForm());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(FeedbackForm form, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Challenge();

        // Browsers send each new line as two characters; count it as one, like the counter on the page.
        var comment = (form.Comment ?? string.Empty).Replace("\r\n", "\n").Trim();
        if (comment.Length > FeedbackOptions.MaxCommentLength)
            ModelState.AddModelError(nameof(form.Comment), $"Write up to {FeedbackOptions.MaxCommentLength} characters.");
        if (!string.IsNullOrEmpty(form.Category) && !FeedbackOptions.Categories.Contains(form.Category))
            ModelState.AddModelError(nameof(form.Category), "Choose a topic from the list.");

        if (!ModelState.IsValid) return View(form);

        try
        {
            await store.AddAsync(userId, form.Rating, form.Category, comment.Length == 0 ? null : comment, ct);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Feedback from user {UserId} was not saved. Has Database\\042_feedback.sql been run?", userId);
            ModelState.AddModelError(string.Empty, "Your feedback was not sent. Please try again in a few minutes.");
            return View(form);
        }

        logger.LogInformation("Feedback received from user {UserId}: {Rating} stars", userId, form.Rating);
        TempData[SentKey] = true;
        return RedirectToAction(nameof(Index));
    }
}
