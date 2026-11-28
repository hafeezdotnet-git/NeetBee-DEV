using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// The study pages linked from the dashboard sidebar. Each action renders a Razor view in Views/Study
/// inside the dashboard layout. Voice Q&amp;A data, saved progress and speech come from TutorialService.
/// </summary>
[Authorize]
public sealed class StudyController(ILogger<StudyController> logger, TutorialClient tutorial) : Controller
{
    /// <summary>Cookie that remembers the rows-per-page choice (set by voice-qa.js).</summary>
    private const string VoiceQaSizeCookie = "neetbee-vqa-size";

    /// <summary>
    /// Voice Q&amp;A: questions and answers that can be read aloud, filtered by subject and year.
    /// <paramref name="all"/> shows every matching question on one page instead of paging.
    /// Without a <paramref name="page"/>, the page opens where the user left off (the next question not yet heard).
    /// </summary>
    public async Task<IActionResult> VoiceQa(int? page = null, string? subject = null, int? year = null, bool all = false,
        int? size = null, CancellationToken cancellationToken = default)
    {
        if (await AccessTokenAsync() is not { } accessToken) return Challenge();

        // Rows per page: from the URL, else the remembered choice, else the default. Only offered sizes are accepted.
        var cookieSize = int.TryParse(Request.Cookies[VoiceQaSizeCookie], out var remembered) ? remembered : (int?)null;
        var rows = VoiceQaFilter.NormalizeSize(size ?? cookieSize);

        try
        {
            var meta = await tutorial.GetMetaAsync(accessToken, cancellationToken);

            // Only known subjects and years are accepted; anything else means "all".
            var knownSubject = meta.Subjects.FirstOrDefault(s => string.Equals(s, subject, StringComparison.OrdinalIgnoreCase));
            var years = await tutorial.GetYearsAsync(accessToken, cancellationToken);
            var knownYear = year is not null && years.Contains(year.Value) ? year : null;
            var filter = new VoiceQaFilter(knownSubject, knownYear, all, rows);

            VoiceQaResume? resume = null;
            if (await tutorial.GetProgressAsync(accessToken, filter, cancellationToken) is { } progress)
            {
                resume = new VoiceQaResume(progress.LastHeardNumber, progress.Total, rows, all);
            }

            var requestedPage = page ?? resume?.NextPage ?? 1;
            logger.LogInformation("GET Study/VoiceQa {Filter} page {Page} all {ShowAll} resume {Resume} requested by {UserName}",
                filter.Describe(), requestedPage, all, resume?.NextNumber, User.Identity?.Name);

            int? pageSize = all ? null : rows;
            var result = await tutorial.GetQuestionsAsync(accessToken, filter, requestedPage, pageSize, cancellationToken);

            // A page number outside the list (typed in, or after a filter change) shows the nearest page instead.
            var totalPages = all ? 1 : Math.Max(1, (int)Math.Ceiling(result.Total / (double)rows));
            var shownPage = Math.Clamp(requestedPage, 1, totalPages);
            if (shownPage != requestedPage)
            {
                result = await tutorial.GetQuestionsAsync(accessToken, filter, shownPage, pageSize, cancellationToken);
            }

            return View(new VoiceQaPage(result.Questions, shownPage, rows, result.Total, filter,
                meta.Subjects, years, meta.Voices, meta.SpeechConfigured, Resume: resume));
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Voice Q&A could not load from the tutorial service");
            return View(new VoiceQaPage([], 1, rows, 0, new VoiceQaFilter(null, null, all, rows),
                [], [], [], false,
                LoadError: "Questions could not be loaded right now. Please try again in a moment."));
        }
    }

    /// <summary>Saves the last question the user finished hearing for the given subject/year filter.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VoiceQaProgress([FromBody] VoiceQaProgressRequest request, CancellationToken cancellationToken)
    {
        if (await AccessTokenAsync() is not { } accessToken) return Unauthorized();
        if (request.QuestionId <= 0) return BadRequest();

        // TutorialService checks the subject and year against its own lists.
        var filter = new VoiceQaFilter(request.Subject, request.Year, false);
        await tutorial.SaveProgressAsync(accessToken, filter, request.QuestionId, cancellationToken);
        return NoContent();
    }

    /// <summary>Clears the saved progress for the given subject/year filter, so listening starts from question 1.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VoiceQaProgressReset([FromBody] VoiceQaProgressRequest request, CancellationToken cancellationToken)
    {
        if (await AccessTokenAsync() is not { } accessToken) return Unauthorized();

        var filter = new VoiceQaFilter(request.Subject, request.Year, false);
        await tutorial.ResetProgressAsync(accessToken, filter, cancellationToken);
        logger.LogInformation("Voice Q&A progress reset for {Filter} by {UserName}", filter.Describe(), User.Identity?.Name);
        return NoContent();
    }

    /// <summary>
    /// Returns MP3 audio for one piece of text in the chosen Azure voice, read from TutorialService.
    /// 503 means Azure is not configured, so the page uses browser speech instead.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Speak([FromBody] SpeakRequest request, CancellationToken cancellationToken)
    {
        if (await AccessTokenAsync() is not { } accessToken) return Unauthorized();

        try
        {
            var result = await tutorial.SpeakAsync(accessToken, request.Text ?? "", request.Voice ?? "", request.Rate, cancellationToken);
            if (result.Audio is null) return StatusCode(result.StatusCode);

            return File(result.Audio, "audio/mpeg");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Speech request could not reach the tutorial service");
            return StatusCode(StatusCodes.Status502BadGateway);
        }
    }

    public IActionResult Courses()
    {
        logger.LogInformation("GET Study/Courses requested by {UserName}", User.Identity?.Name);
        return View();
    }

    public IActionResult PreviousYearPapers()
    {
        logger.LogInformation("GET Study/PreviousYearPapers requested by {UserName}", User.Identity?.Name);
        return View();
    }

    public IActionResult McqPractice()
    {
        logger.LogInformation("GET Study/McqPractice requested by {UserName}", User.Identity?.Name);
        return View();
    }

    public IActionResult MockTests()
    {
        logger.LogInformation("GET Study/MockTests requested by {UserName}", User.Identity?.Name);
        return View();
    }

    public IActionResult AudioLearning()
    {
        logger.LogInformation("GET Study/AudioLearning requested by {UserName}", User.Identity?.Name);
        return View();
    }

    public IActionResult Pricing()
    {
        logger.LogInformation("GET Study/Pricing requested by {UserName}", User.Identity?.Name);
        return View();
    }

    public IActionResult Checkout(string? plan)
    {
        var key = (plan ?? "premium").ToLowerInvariant();
        if (key is not ("starter" or "premium" or "advance")) key = "premium";
        logger.LogInformation("GET Study/Checkout ({Plan}) requested by {UserName}", key, User.Identity?.Name);
        return View("Checkout", key);
    }

    public IActionResult Performance() => ComingSoon("Performance");

    public IActionResult SavedQuestions() => ComingSoon("Saved Questions");

    public IActionResult Achievements() => ComingSoon("Achievements");

    public IActionResult Settings() => ComingSoon("Settings");

    public IActionResult HelpSupport() => ComingSoon("Help & Support");

    /// <summary>The access token saved in the session cookie. The cookie check refreshes it before it expires.</summary>
    private Task<string?> AccessTokenAsync() => HttpContext.GetTokenAsync("access_token");

    /// <summary>Shows a placeholder page for a sidebar link whose content is not built yet.</summary>
    private ViewResult ComingSoon(string title)
    {
        logger.LogInformation("GET Study page '{Title}' requested by {UserName} (placeholder)", title, User.Identity?.Name);
        ViewData["Title"] = title;
        return View("ComingSoon");
    }
}
