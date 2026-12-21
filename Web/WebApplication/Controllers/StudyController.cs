using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// The study pages linked from the dashboard sidebar. Each action renders a Razor view in Views/Study
/// inside the dashboard layout. Voice Q&amp;A data, saved progress and speech come from TutorialService.
/// </summary>
[Authorize]
public sealed class StudyController(ILogger<StudyController> logger, ITutorialClient tutorial, IAiawaazSpeechService aiawaaz, IConfiguration configuration, QuestionCache questionCache, RevisionLessonStore revisionLessons, PaymentPlanStore paymentPlans, TestAttemptStore testAttempts) : Controller
{
    /// <summary>Cookie that remembers the rows-per-page choice (set by voice-qa.js).</summary>
    private const string VoiceQaSizeCookie = "neetbee-vqa-size";

    /// <summary>
    /// Features: an overview of what NEETBee offers, shown as one picture.
    /// </summary>
    public IActionResult Features()
    {
        logger.LogInformation("GET Study/Features requested by {UserName}", User.Identity?.Name);
        return View();
    }

    /// <summary>
    /// Questions and answers only: the same questions as Voice Q&amp;A, shown with the correct answer and
    /// explanation, filtered by subject and year, with paging. No listening progress is recorded here.
    /// </summary>
    public async Task<IActionResult> QuestionBank(int page = 1, string? subject = null, int? year = null, int? size = null, bool answersOnly = false,
        CancellationToken cancellationToken = default)
    {
        if (await AccessTokenAsync() is not { } accessToken) return Challenge();

        var rows = VoiceQaFilter.NormalizeSize(size);

        try
        {
            var catalog = await questionCache.GetCatalogAsync(accessToken, cancellationToken);
            var knownSubject = catalog.Subjects.FirstOrDefault(s => string.Equals(s, subject, StringComparison.OrdinalIgnoreCase));
            var knownYear = year is not null && catalog.Years.Contains(year.Value) ? year : null;
            var filter = new VoiceQaFilter(knownSubject, knownYear, false, rows);

            var requestedPage = Math.Max(1, page);
            logger.LogInformation("GET Study/QuestionBank {Filter} page {Page} requested by {UserName}",
                filter.Describe(), requestedPage, User.Identity?.Name);

            // Answered from memory. A page number outside the list shows the nearest page instead.
            var (items, total, shownPage) = QuestionCache.Page(catalog, filter, requestedPage);
            return View(new QuestionBankPage(items, shownPage, rows, total, filter, catalog.Subjects, catalog.Years, answersOnly));
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Questions and answers could not load from the tutorial service");
            return View(new QuestionBankPage([], 1, rows, 0, new VoiceQaFilter(null, null, false, rows), [], [],
                LoadError: "Questions could not be loaded right now. Please try again in a moment."));
        }
    }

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

            var useAiawaaz = (configuration["AUDIO_VENDOR"] ?? "").Contains("aiawaaz", StringComparison.OrdinalIgnoreCase);
            IReadOnlyList<SpeechVoice> voices = meta.Voices;
            var speechEnabled = meta.SpeechConfigured;
            if (useAiawaaz)
            {
                voices = [];
                speechEnabled = false;
                try
                {
                    voices = await aiawaaz.GetEnglishVoicesAsync(cancellationToken);
                    speechEnabled = aiawaaz.IsConfigured && voices.Count > 0;
                }
                catch (HttpRequestException ex)
                {
                    logger.LogWarning(ex, "Aiawaaz voice list could not be loaded");
                }
            }
            return View(new VoiceQaPage(result.Questions, shownPage, rows, result.Total, filter,
                meta.Subjects, years, voices, speechEnabled,
                Resume: resume, AiawaazEnabled: useAiawaaz));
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
            var useAiawaaz = (configuration["AUDIO_VENDOR"] ?? "").Contains("aiawaaz", StringComparison.OrdinalIgnoreCase);
            var result = useAiawaaz
                ? await aiawaaz.SpeakAsync(request.Text ?? "", request.Voice ?? "", cancellationToken)
                : await tutorial.SpeakAsync(accessToken, request.Text ?? "", request.Voice ?? "", request.Rate, cancellationToken);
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

    /// <summary>
    /// Revision notes: pick a subject and year, then a lesson. The table lists the lessons (5, 10 or 25 per page);
    /// choosing a lesson shows just that lesson and its notes.
    /// </summary>
    public Task<IActionResult> RevisionNotes(string? subject = null, int? year = null, string? academicYear = null, int? lesson = null,
        int page = 1, int size = 5, CancellationToken cancellationToken = default) =>
        RenderLessonPageAsync("RevisionNotes", notes: false, subject, year, academicYear, lesson, page, size, cancellationToken);

    /// <summary>Complete notes: the same layout as Revision Notes, showing the full notes for each lesson.</summary>
    public Task<IActionResult> Notes(string? subject = null, int? year = null, string? academicYear = null, int? lesson = null,
        int page = 1, int size = 5, CancellationToken cancellationToken = default) =>
        RenderLessonPageAsync("Notes", notes: true, subject, year, academicYear, lesson, page, size, cancellationToken);

    /// <summary>The academic years offered on the Revision Notes and Notes pages.</summary>
    private static readonly string[] AcademicYears = ["I", "II"];

    private async Task<IActionResult> RenderLessonPageAsync(string viewName, bool notes, string? subject, int? year, string? academicYear,
        int? lesson, int page, int size, CancellationToken cancellationToken)
    {
        if (await AccessTokenAsync() is not { } accessToken) return Challenge();

        var pageSize = size is 5 or 10 or 25 ? size : 5;

        try
        {
            var catalog = await questionCache.GetCatalogAsync(accessToken, cancellationToken);
            var knownSubject = catalog.Subjects.FirstOrDefault(s => string.Equals(s, subject, StringComparison.OrdinalIgnoreCase));
            var knownYear = year is not null && catalog.Years.Contains(year.Value) ? year : null;
            var knownAcademicYear = AcademicYears.FirstOrDefault(a => string.Equals(a, academicYear, StringComparison.OrdinalIgnoreCase));

            IReadOnlyList<RevisionLesson> lessons = Array.Empty<RevisionLesson>();
            string? loadError = null;
            if (knownSubject is not null && knownYear is not null && knownAcademicYear is not null)
            {
                try
                {
                    lessons = notes
                        ? await revisionLessons.GetNotesAsync(knownSubject, knownYear.Value, knownAcademicYear, cancellationToken)
                        : await revisionLessons.GetRevisionAsync(knownSubject, knownYear.Value, knownAcademicYear, cancellationToken);
                }
                catch (SqlException ex)
                {
                    logger.LogWarning(ex, "{View} table unavailable. Run scripts 022 to 024.", viewName);
                    loadError = "Lessons are not set up yet.";
                }
            }

            var selected = lesson is null ? null : lessons.FirstOrDefault(l => l.Id == lesson);
            IReadOnlyList<RevisionLesson> visible = selected is null ? lessons : new[] { selected };
            var totalPages = Math.Max(1, (int)Math.Ceiling(visible.Count / (double)pageSize));
            var pageNumber = Math.Clamp(page, 1, totalPages);
            var rows = visible.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();

            return View(viewName, new RevisionNotesPage(catalog.Subjects, catalog.Years, knownSubject, knownYear, knownAcademicYear,
                selected, lessons, rows, pageNumber, pageSize, visible.Count, totalPages, loadError));
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "{View} could not load the question catalog from the tutorial service", viewName);
            return View(viewName, new RevisionNotesPage(Array.Empty<string>(), Array.Empty<int>(), null, null, null, null,
                Array.Empty<RevisionLesson>(), Array.Empty<RevisionLesson>(), 1, pageSize, 0, 1,
                "Subjects could not be loaded right now. Please try again in a moment."));
        }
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

    /// <summary>
    /// Mock tests: the NEET exam pattern and the choice of previous-paper years.
    /// </summary>
    public async Task<IActionResult> MockTests(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("GET Study/MockTests requested by {UserName}", User.Identity?.Name);
        if (await AccessTokenAsync() is not { } accessToken) return Challenge();

        try
        {
            var years = await tutorial.GetYearsAsync(accessToken, cancellationToken);
            return View(new MockTestSetup(years));
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Mock test years could not load from the tutorial service");
            return View(new MockTestSetup([], "Previous papers could not be loaded right now. Please try again in a moment."));
        }
    }

    /// <summary>
    /// Builds a NEET-pattern test from questions picked at random from previous papers, optionally for one year.
    /// </summary>
    public async Task<IActionResult> StartMockTest(int? year, string[]? subjects, bool subjectsSet = false, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("GET Study/StartMockTest year {Year} requested by {UserName}", year, User.Identity?.Name);
        if (await AccessTokenAsync() is not { } accessToken) return Challenge();

        try
        {
            var years = await tutorial.GetYearsAsync(accessToken, cancellationToken);
            var chosenYear = year is not null && years.Contains(year.Value) ? year : null;
            var chosen = SelectSections(NeetPattern.Sections, subjects, subjectsSet);
            if (chosen.Count == 0)
            {
                return View("MockTests", new MockTestSetup(years, NoSubjectsMessage));
            }

            var (questions, warnings) = await PickQuestionsAsync(accessToken, chosen, chosenYear, cancellationToken);

            if (questions.Count == 0)
            {
                return View("MockTests", new MockTestSetup(years, "No questions are available for this choice. Try another year."));
            }

            var scope = chosenYear is null ? "All Previous Papers" : $"{chosenYear} Paper";
            return View("MockTestRun", new MockTestRun(questions, scope, warnings));
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Mock test questions could not load from the tutorial service");
            return View("MockTests", new MockTestSetup([], "Questions could not be loaded right now. Please try again in a moment."));
        }
    }

    /// <summary>
    /// Performance test: the setup page, with five random questions from each subject.
    /// </summary>
    public async Task<IActionResult> PerformanceTest(CancellationToken cancellationToken = default)
    {
        logger.LogInformation("GET Study/PerformanceTest requested by {UserName}", User.Identity?.Name);
        if (await AccessTokenAsync() is not { } accessToken) return Challenge();

        try
        {
            var years = await tutorial.GetYearsAsync(accessToken, cancellationToken);
            return View("PerformanceTest", new MockTestSetup(years, null, await LoadHistoryAsync(TestTypes.Performance, cancellationToken)));
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Performance test years could not load from the tutorial service");
            return View("PerformanceTest", new MockTestSetup([], "Previous papers could not be loaded right now. Please try again in a moment.",
                await LoadHistoryAsync(TestTypes.Performance, cancellationToken)));
        }
    }

    /// <summary>
    /// Builds a performance test: five questions per subject, optionally from one year.
    /// </summary>
    public async Task<IActionResult> StartPerformanceTest(int? year, string[]? subjects, bool subjectsSet = false, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("GET Study/StartPerformanceTest year {Year} requested by {UserName}", year, User.Identity?.Name);
        if (await AccessTokenAsync() is not { } accessToken) return Challenge();

        try
        {
            var years = await tutorial.GetYearsAsync(accessToken, cancellationToken);
            var chosenYear = year is not null && years.Contains(year.Value) ? year : null;
            var chosen = SelectSections(NeetPattern.PerformanceSections, subjects, subjectsSet);
            if (chosen.Count == 0)
            {
                return View("PerformanceTest", new MockTestSetup(years, NoSubjectsMessage, await LoadHistoryAsync(TestTypes.Performance, cancellationToken)));
            }

            var (questions, warnings) = await PickQuestionsAsync(accessToken, chosen, chosenYear, cancellationToken);

            if (questions.Count == 0)
            {
                return View("PerformanceTest", new MockTestSetup(years, "No questions are available for this choice. Try another year.",
                    await LoadHistoryAsync(TestTypes.Performance, cancellationToken)));
            }

            var scope = chosenYear is null ? "All Previous Papers" : $"{chosenYear} Paper";
            return View("MockTestRun", new MockTestRun(questions, scope, warnings, "Performance Test",
                NeetPattern.PerformanceMinutes, "PerformanceTest"));
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Performance test questions could not load from the tutorial service");
            return View("PerformanceTest", new MockTestSetup([], "Questions could not be loaded right now. Please try again in a moment."));
        }
    }

    /// <summary>
    /// Saves a submitted Performance Test or Mock Test to the member's history (sent by mock-test.js).
    /// The browser only sends which option was chosen; the marks are worked out here from the question bank.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTestAttempt([FromBody] SaveTestAttemptRequest request, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
        if (!ModelState.IsValid) return BadRequest(new { error = "The test result was not complete, so it was not saved." });
        var testType = TestTypes.Normalize(request.TestType);
        if (testType is null) return BadRequest(new { error = "Unknown test type." });
        if (await AccessTokenAsync() is not { } accessToken) return Unauthorized();

        try
        {
            var catalog = await questionCache.GetCatalogAsync(accessToken, cancellationToken);
            var byId = catalog.Questions.GroupBy(q => q.Id).ToDictionary(g => g.Key, g => g.First());

            var answers = new List<TestAttemptAnswer>();
            foreach (var sent in request.Answers)
            {
                if (!byId.TryGetValue(sent.QuestionId, out var question)) continue;
                int? chosen = sent.ChosenIndex is { } c && c >= 0 && c < question.Options.Count ? c : null;
                answers.Add(new TestAttemptAnswer(answers.Count + 1, question.Id, question.Subject, chosen,
                    question.CorrectIndex, chosen == question.CorrectIndex));
            }
            if (answers.Count == 0) return BadRequest(new { error = "None of the questions in this test were found." });

            var id = await testAttempts.SaveAsync(userId, testType, request.Scope.Trim(), request.DurationSeconds, answers, cancellationToken);
            logger.LogInformation("{TestType} test attempt {AttemptId} saved for UserId {UserId}: {Count} questions",
                testType, id, userId, answers.Count);
            return Json(new { id, url = Url.Action(nameof(TestAttempt), "Study", new { id }) });
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Test attempt not saved: questions could not load from the tutorial service");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Your result could not be saved right now." });
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Test attempt not saved for UserId {UserId}. Has Database\\040_test_attempts.sql been run?", userId);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Your result could not be saved to history right now." });
        }
    }

    /// <summary>One attempt from the member's history: marks by subject and a question-by-question review.</summary>
    public async Task<IActionResult> TestAttempt(int id, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("GET Study/TestAttempt {AttemptId} requested by {UserName}", id, User.Identity?.Name);
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Challenge();

        (TestAttemptSummary Attempt, IReadOnlyList<TestAttemptAnswer> Answers)? found;
        try
        {
            found = await testAttempts.GetAttemptAsync(userId, id, cancellationToken);
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Test attempt {AttemptId} could not be read", id);
            return NotFound();
        }
        if (found is not { } attempt) return NotFound();   // not this member's attempt

        IReadOnlyDictionary<int, VoiceQuestion> byId = new Dictionary<int, VoiceQuestion>();
        string? notice = null;
        if (await AccessTokenAsync() is { } accessToken)
        {
            try
            {
                var catalog = await questionCache.GetCatalogAsync(accessToken, cancellationToken);
                byId = catalog.Questions.GroupBy(q => q.Id).ToDictionary(g => g.Key, g => g.First());
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning(ex, "Question text for test attempt {AttemptId} could not load", id);
                notice = "The question text could not be loaded right now, so only your answers are shown.";
            }
        }

        var items = attempt.Answers.Select(a => new TestAttemptReviewItem(a, byId.GetValueOrDefault(a.QuestionId))).ToList();
        return View(new TestAttemptDetail(attempt.Attempt, items, notice));
    }

    /// <summary>The member's saved attempts of one test type. An unavailable history table never breaks the page.</summary>
    private async Task<TestHistory> LoadHistoryAsync(string testType, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return TestHistory.Empty;
        try
        {
            return new TestHistory(await testAttempts.GetHistoryAsync(userId, testType, 50, cancellationToken));
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Test history unavailable for UserId {UserId}. Run Database\\040_test_attempts.sql", userId);
            return new TestHistory([], "Your test history could not be loaded right now.");
        }
    }

    /// <summary>Shown when every subject switch is off.</summary>
    private const string NoSubjectsMessage = "Turn on at least one subject to create a test.";

    /// <summary>
    /// The sections to build. When the form was sent with subject switches, only the switched-on subjects are used.
    /// Without the switches (a direct link), every subject is used.
    /// </summary>
    private static List<(string Subject, int Questions)> SelectSections(
        IEnumerable<(string Subject, int Questions)> all, string[]? subjects, bool subjectsSet)
    {
        if (!subjectsSet) return all.ToList();

        var wanted = subjects ?? Array.Empty<string>();
        return all.Where(s => wanted.Contains(s.Subject, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// Picks random questions for each subject in the given sections, from all years or one year.
    /// </summary>
    private async Task<(List<MockTestQuestion> Questions, List<string> Warnings)> PickQuestionsAsync(
        string accessToken,
        IEnumerable<(string Subject, int Questions)> sections,
        int? chosenYear,
        CancellationToken cancellationToken)
    {
        var catalog = await questionCache.GetCatalogAsync(accessToken, cancellationToken);
        var warnings = new List<string>();
        var questions = new List<MockTestQuestion>();

        foreach (var (subject, wanted) in sections)
        {
            var name = catalog.Subjects.FirstOrDefault(s => string.Equals(s, subject, StringComparison.OrdinalIgnoreCase)) ?? subject;
            var pool = QuestionCache.Filter(catalog, new VoiceQaFilter(name, chosenYear, false));

            var shuffled = pool.ToArray();
            Random.Shared.Shuffle(shuffled);
            var picked = shuffled.Take(wanted).ToList();

            if (picked.Count < wanted)
            {
                var forYear = chosenYear is null ? string.Empty : $" for {chosenYear}";
                warnings.Add($"Only {picked.Count} of {wanted} {subject} questions are available{forYear}.");
            }

            foreach (var q in picked)
            {
                questions.Add(new MockTestQuestion(questions.Count + 1, q.Id, q.Subject, q.Topic, q.Year, q.Text,
                    q.Options, q.CorrectIndex, q.Explanation));
            }
        }

        return (questions, warnings);
    }

    public IActionResult AudioLearning()
    {
        logger.LogInformation("GET Study/AudioLearning requested by {UserName}", User.Identity?.Name);
        return View();
    }

    /// <summary>
    /// Welcome page for members without a paid plan: the text set in Admin > Plan Links, the links their free plan
    /// includes, and the plans with prices. Members on "No plan" land here after signing in (see DashboardController).
    /// </summary>
    public async Task<IActionResult> Welcome(
        [FromServices] PlanLinkStore planLinks, [FromServices] SidebarLinkStore sidebarLinks, [FromServices] IUserPlanService userPlans,
        CancellationToken ct)
    {
        logger.LogInformation("GET Study/Welcome requested by {UserName}", User.Identity?.Name);

        var matrix = await planLinks.GetAsync(ct);
        var freeLinks = (await sidebarLinks.GroupedVisibleAsync(ct, id => PlanLinkStore.Shows(matrix, id, "free")))
            .SelectMany(g => g.Items)
            .Where(l => !string.Equals(l.Id, "welcome", StringComparison.OrdinalIgnoreCase))
            .ToList();

        IReadOnlyList<PaymentPlanRow> plans;
        try
        {
            plans = await paymentPlans.ListActiveAsync(ct);
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Payment plans unavailable for the Welcome page");
            plans = [];
        }

        return View(new WelcomeViewModel
        {
            Text = await planLinks.GetWelcomeAsync(ct),
            FreeLinks = freeLinks,
            Plans = plans,
            PlanCode = await userPlans.GetPlanCodeAsync(User, ct)
        });
    }

    /// <summary>
    /// Shown instead of a page the member's plan does not include (see PlanAccessFilter): what the page is and which
    /// plans unlock it. If the plan now includes the page (e.g. they just upgraded), it opens the page instead.
    /// </summary>
    public async Task<IActionResult> Locked(string? page, [FromServices] PlanAccessService access, [FromServices] SidebarLinkStore sidebarLinks, CancellationToken ct)
    {
        var link = (await sidebarLinks.GetAllAsync(ct)).FirstOrDefault(l => string.Equals(l.Id, page, StringComparison.OrdinalIgnoreCase));
        if (link is null) return RedirectToAction(nameof(Pricing));

        var plan = await access.GetAsync(User, ct);
        if (plan.Can(link.Controller, link.Action)) return RedirectToAction(link.Action, link.Controller);

        var allowed = plan.PlansFor(link.Id);
        IReadOnlyList<PaymentPlanRow> plans = [];
        string currentName = "Free";
        try
        {
            var active = await paymentPlans.ListActiveAsync(ct);
            plans = active.Where(p => allowed.Count == 0 || allowed.Contains(p.Key, StringComparer.OrdinalIgnoreCase)).ToList();
            if (plan.PlanCode != PlanLinkStore.FreeCode)
                currentName = (await paymentPlans.GetAsync(plan.PlanCode, ct))?.Name ?? plan.PlanCode;
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Locked page: plans could not be read");
        }

        logger.LogInformation("GET Study/Locked ({LinkId}) requested by {UserName}", link.Id, User.Identity?.Name);
        return View(new LockedPageViewModel
        {
            Link = link,
            CurrentPlanName = currentName,
            IsFree = plan.PlanCode == PlanLinkStore.FreeCode,
            Plans = plans
        });
    }

    /// <summary>
    /// My Plans: the member's current plan, every plan they have been enrolled in, and all their payments.
    /// Only the signed-in member's own records are read.
    /// </summary>
    public async Task<IActionResult> MyPlans(
        [FromServices] MemberPlanStore memberPlans, [FromServices] PaymentAdminStore payments, [FromServices] IUserPlanService userPlans,
        CancellationToken ct)
    {
        logger.LogInformation("GET Study/MyPlans requested by {UserName}", User.Identity?.Name);
        var planCode = await userPlans.GetPlanCodeAsync(User, ct);
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return View(new MyPlansViewModel { PlanCode = planCode, Loaded = false });

        try
        {
            var now = DateTime.UtcNow;
            var enrolled = await memberPlans.EnrolledAsync(userId, ct);
            var paid = await payments.ListAsync(new PaymentFilter { UserId = userId }, 200, ct);
            var active = await paymentPlans.ListActiveAsync(ct);
            var current = planCode == PlanLinkStore.FreeCode ? null : await paymentPlans.GetAsync(planCode, ct);
            return View(new MyPlansViewModel
            {
                PlanCode = planCode,
                CurrentPlan = current,
                CurrentEnrolment = enrolled.FirstOrDefault(e => e.PlanCode == planCode && e.State(now) == "active"),
                Enrolled = enrolled,
                Payments = paid,
                Upgrades = active.Where(p => p.PriceRupees > (current?.PriceRupees ?? 0) && p.Key != planCode).ToList()
            });
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "My Plans could not be loaded for {UserName}", User.Identity?.Name);
            return View(new MyPlansViewModel { PlanCode = planCode, Loaded = false });
        }
    }

    /// <summary>
    /// The result of a payment: /Study/PaymentResult/{id} shows "Payment successful", "Payment failed" or
    /// "Payment processing" for one of the signed-in member's own payments (anyone else's id gives 404).
    /// /Study/PaymentResult?preview=success (or failed, pending) shows a labelled sample, no real payment.
    /// The payment gateway should send members here when a payment ends.
    /// </summary>
    public async Task<IActionResult> PaymentResult(long? id, string? preview, [FromServices] PaymentAdminStore payments, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(preview))
        {
            var status = preview.ToLowerInvariant() is "failed" or "pending" ? preview.ToLowerInvariant() : "success";
            PaymentPlanRow? samplePlan = null;
            try { samplePlan = (await paymentPlans.ListActiveAsync(ct)).OrderByDescending(p => p.IsFeatured).FirstOrDefault(); }
            catch (SqlException ex) { logger.LogWarning(ex, "Payment preview: plans could not be read"); }
            var now = DateTime.UtcNow;
            var sample = new PaymentRow(0, 0, User.Identity?.Name ?? "member", "", null, null,
                samplePlan?.Key ?? "premium", samplePlan?.Name ?? "Premium", samplePlan?.PriceRupees ?? 299, "INR", "upi", "UPI",
                status, "Preview", "preview", status == "failed" ? null : "PREVIEW-0000",
                status == "failed" ? "The bank declined the payment. No money was taken." : null,
                now, status == "success" ? now : null, null, null,
                status == "success" ? now : null, status == "success" ? now.AddYears(1) : null);
            return View(new PaymentResultViewModel { Payment = sample, Plan = samplePlan, IsPreview = true });
        }

        if (id is null || !int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return RedirectToAction(nameof(MyPlans));
        var payment = (await payments.ListAsync(new PaymentFilter { UserId = userId }, 500, ct)).FirstOrDefault(p => p.Id == id);
        if (payment is null) return NotFound();

        PaymentPlanRow? plan = null;
        if (payment.PlanCode is { Length: > 0 } code)
        {
            try { plan = await paymentPlans.GetAsync(code, ct); }
            catch (SqlException ex) { logger.LogWarning(ex, "Payment result: plan {Plan} could not be read", code); }
        }
        logger.LogInformation("GET Study/PaymentResult/{Id} ({Status}) requested by {UserName}", payment.Id, payment.Status, User.Identity?.Name);
        return View(new PaymentResultViewModel { Payment = payment, Plan = plan });
    }

    public async Task<IActionResult> Pricing(CancellationToken ct)
    {
        logger.LogInformation("GET Study/Pricing requested by {UserName}", User.Identity?.Name);
        return View(await paymentPlans.ListActiveAsync(ct));
    }

    public async Task<IActionResult> Checkout(string? plan, [FromServices] CheckoutTermsStore checkoutTerms, CancellationToken ct)
    {
        var key = (plan ?? "premium").ToLowerInvariant();
        // A plan switched off in Admin > Payment Plans cannot be bought: fall back to Premium, then to any active plan.
        var active = await paymentPlans.ListActiveAsync(ct);
        var row = active.FirstOrDefault(p => p.Key == key)
                  ?? active.FirstOrDefault(p => p.Key == "premium")
                  ?? active.FirstOrDefault();
        if (row is null) return RedirectToAction(nameof(Pricing));
        logger.LogInformation("GET Study/Checkout ({Plan}) requested by {UserName}", row.Key, User.Identity?.Name);
        ViewData["CheckoutTerms"] = await checkoutTerms.GetCurrentAsync(ct);
        return View("Checkout", row);
    }

    public IActionResult Performance() => View();

    public IActionResult SavedQuestions() => View();

    public IActionResult Achievements() => View();

    /// <summary>
    /// Settings: the Profile section shows the signed-in member's own saved details, read with their access token,
    /// so one member can never see another member's data.
    /// </summary>
    public async Task<IActionResult> Settings(
        [FromServices] IIdentityClient identity, [FromServices] IUserPlanService userPlans, CancellationToken ct)
    {
        var model = new MemberSettingsViewModel
        {
            UserName = User.Identity?.Name ?? string.Empty,
            PlanCode = await userPlans.GetPlanCodeAsync(User, ct)
        };
        if (model.PlanCode != "free")
        {
            try { model.PlanName = (await paymentPlans.GetAsync(model.PlanCode, ct))?.Name; }
            catch (SqlException ex) { logger.LogWarning(ex, "Settings: plan name could not be read"); }
        }

        var accessToken = await HttpContext.GetTokenAsync("access_token");
        if (string.IsNullOrEmpty(accessToken))
        {
            model.LoadError = "Your session has expired. Please sign in again to see your profile.";
            return View(model);
        }

        var profile = await identity.GetProfileAsync(accessToken, ct);
        if (profile.Ok && profile.Value is not null)
        {
            model.Profile = profile.Value;
        }
        else
        {
            logger.LogWarning("Settings: profile could not be loaded for {UserName}: {Error}", User.Identity?.Name, profile.Error);
            model.LoadError = "Your profile could not be loaded right now. Please refresh the page.";
        }
        return View(model);
    }

    /// <summary>Saves the signed-in member's own profile from Settings > Profile (JSON from settings.js).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveProfile([FromBody] ProfileInput input, [FromServices] IIdentityClient identity, CancellationToken ct)
    {
        var accessToken = await HttpContext.GetTokenAsync("access_token");
        if (string.IsNullOrEmpty(accessToken))
            return Json(new { ok = false, error = "Your session has expired. Please sign in again." });

        var clean = new ProfileInput(
            (input.MobileNumber ?? "").Trim(), (input.FirstName ?? "").Trim(), (input.LastName ?? "").Trim(), (input.Gender ?? "").Trim(),
            (input.Address ?? "").Trim(), (input.City ?? "").Trim(), (input.State ?? "").Trim(), (input.Pin ?? "").Trim());
        var saved = await identity.UpdateProfileAsync(accessToken, clean, ct);
        if (!saved.Ok)
            return Json(new { ok = false, error = saved.Error ?? "Your details were not saved. Please try again." });

        logger.LogInformation("Profile updated from Settings by {UserName}", User.Identity?.Name);
        return Json(new { ok = true });
    }

    public IActionResult HelpSupport() => View();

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
