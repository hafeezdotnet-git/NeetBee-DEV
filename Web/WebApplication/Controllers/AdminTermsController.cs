using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// Admin > Terms & Conditions: edit the terms shown on the member Checkout page, with a live preview.
/// Every save is a new version; the history below the editor shows what changed and can restore an old version.
/// </summary>
[Authorize(AuthenticationSchemes = AdminController.Scheme, Roles = "Admin")]
[Authorize(AuthenticationSchemes = AdminController.Scheme, Policy = "AdminFull")]
[Route("Admin/Terms")]
public sealed class AdminTermsController(CheckoutTermsStore terms, ILogger<AdminTermsController> logger) : Controller
{
    private const int HistoryShown = 50;
    private string Actor => User.Identity?.Name ?? "admin";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Title"] = "Terms & Conditions";
        ViewData["Active"] = "terms";

        IReadOnlyList<CheckoutTermsVersion> versions;
        var ready = true;
        try
        {
            // One extra so the oldest shown version can still say what changed.
            versions = await terms.ListAsync(HistoryShown + 1, ct);
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "dbo.CheckoutTerms could not be read");
            versions = [];
            ready = false;
        }

        var history = new List<CheckoutTermsHistoryItem>();
        for (var i = 0; i < Math.Min(versions.Count, HistoryShown); i++)
        {
            var now = versions[i].Terms;
            IReadOnlyList<string> before = i + 1 < versions.Count ? versions[i + 1].Terms : Array.Empty<string>();
            history.Add(new CheckoutTermsHistoryItem(
                versions[i],
                now.Except(before, StringComparer.Ordinal).ToList(),
                before.Except(now, StringComparer.Ordinal).ToList(),
                i == 0));
        }

        return View(new AdminTermsViewModel
        {
            Current = versions.FirstOrDefault() ?? CheckoutTermsStore.BuiltIn,
            History = history,
            TableReady = ready
        });
    }

    [HttpPost("Save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string? text, string? note, CancellationToken ct)
    {
        var lines = TermsText.Split(text);
        note = (note ?? string.Empty).Trim();

        if (lines.Count == 0) return Keep(text, note, "Add at least one term.");
        if (lines.Count > TermsText.MaxTerms) return Keep(text, note, $"Keep it to {TermsText.MaxTerms} terms or fewer.");
        if (lines.Any(l => l.Length > TermsText.MaxTermLength)) return Keep(text, note, $"Each term must be {TermsText.MaxTermLength} characters or fewer.");
        if (note.Length > 300) return Keep(text, note, "The change note must be 300 characters or fewer.");

        try
        {
            var current = await terms.GetCurrentAsync(ct);
            if (current.Version > 0 && current.Terms.SequenceEqual(lines, StringComparer.Ordinal))
                return Keep(text, note, "Nothing changed, so no new version was saved.");

            var version = await terms.SaveAsync(lines, note, Actor, ct);
            logger.LogInformation("Checkout terms version {Version} saved by {Actor}", version, Actor);
            TempData["Notice"] = $"Version {version} saved. Members see these terms on the Checkout page now.";
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Could not save checkout terms");
            TempData["Error"] = "The terms could not be saved. Run Database\\051_checkout_terms.sql and try again.";
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Makes an old version current again by saving its terms as a new version (history is never rewritten).</summary>
    [HttpPost("Restore")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(int version, CancellationToken ct)
    {
        try
        {
            var old = await terms.GetAsync(version, ct);
            if (old is null) return Fail("That version does not exist.");
            var current = await terms.GetCurrentAsync(ct);
            if (current.Terms.SequenceEqual(old.Terms, StringComparer.Ordinal)) return Fail($"Version {version} is the same as the current terms.");

            var saved = await terms.SaveAsync(old.Terms, $"Restored version {version}.", Actor, ct);
            logger.LogInformation("Checkout terms version {Old} restored as version {New} by {Actor}", version, saved, Actor);
            TempData["Notice"] = $"Version {version} restored as version {saved}. Members see it now.";
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Could not restore checkout terms version {Version}", version);
            TempData["Error"] = "The version could not be restored. Check the database connection.";
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Like Fail, but keeps what the admin typed so it is back in the editor.</summary>
    private IActionResult Keep(string? text, string? note, string message)
    {
        TempData["DraftText"] = text;
        TempData["DraftNote"] = note;
        return Fail(message);
    }

    private IActionResult Fail(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Index));
    }
}
