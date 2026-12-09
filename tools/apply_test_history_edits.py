"""Adds test history to the Performance Test (and Mock Test) pages. Safe to re-run.
Run from the repository root:  python tools/apply_test_history_edits.py"""
import io, os, sys

WEB = os.path.join(os.path.abspath(os.path.join(os.path.dirname(__file__), "..")), "Web", "WebApplication")


def patch(rel, marker, replacements):
    path = os.path.join(WEB, rel)
    raw = open(path, "rb").read()
    bom = raw.startswith(b"\xef\xbb\xbf")
    text = raw.decode("utf-8-sig")
    nl = "\r\n" if "\r\n" in text else "\n"
    if marker in text:
        print("already done:", rel)
        return
    for old, new in replacements:
        old, new = old.replace("\n", nl), new.replace("\n", nl)
        if old not in text:
            sys.exit("ANCHOR NOT FOUND in %s:\n%s" % (rel, old))
        text = text.replace(old, new, 1)
    with io.open(path, "w", encoding="utf-8-sig" if bom else "utf-8", newline="") as f:
        f.write(text)
    print("edited:", rel)


# ---------------------------------------------------------------- Program.cs
patch("Program.cs", "TestAttemptStore", [(
    "builder.Services.AddScoped<iTutor.Web.Services.RevisionLessonStore>();",
    "builder.Services.AddScoped<iTutor.Web.Services.RevisionLessonStore>();\n"
    "// Performance Test / Mock Test history (Database\\040_test_attempts.sql).\n"
    "builder.Services.AddScoped<iTutor.Web.Services.TestAttemptStore>();")])

# ---------------------------------------------------------------- MockTestSetup gets the history
patch("Models/MockTest.cs", "TestHistory? History", [(
    "public sealed record MockTestSetup(IReadOnlyList<int> Years, string? LoadError = null);",
    "public sealed record MockTestSetup(IReadOnlyList<int> Years, string? LoadError = null, TestHistory? History = null);")])

# ---------------------------------------------------------------- StudyController
patch("Controllers/StudyController.cs", "SaveTestAttempt", [
    ("using Microsoft.AspNetCore.Authentication;",
     "using System.Security.Claims;\nusing Microsoft.AspNetCore.Authentication;"),
    ("PaymentPlanStore paymentPlans) : Controller",
     "PaymentPlanStore paymentPlans, TestAttemptStore testAttempts) : Controller"),
    ('            return View("PerformanceTest", new MockTestSetup(years));',
     '            return View("PerformanceTest", new MockTestSetup(years, null, await LoadHistoryAsync(TestTypes.Performance, cancellationToken)));'),
    ('            return View("PerformanceTest", new MockTestSetup([], "Previous papers could not be loaded right now. Please try again in a moment."));',
     '            return View("PerformanceTest", new MockTestSetup([], "Previous papers could not be loaded right now. Please try again in a moment.",\n'
     '                await LoadHistoryAsync(TestTypes.Performance, cancellationToken)));'),
    ('                return View("PerformanceTest", new MockTestSetup(years, NoSubjectsMessage));',
     '                return View("PerformanceTest", new MockTestSetup(years, NoSubjectsMessage, await LoadHistoryAsync(TestTypes.Performance, cancellationToken)));'),
    ('                return View("PerformanceTest", new MockTestSetup(years, "No questions are available for this choice. Try another year."));',
     '                return View("PerformanceTest", new MockTestSetup(years, "No questions are available for this choice. Try another year.",\n'
     '                    await LoadHistoryAsync(TestTypes.Performance, cancellationToken)));'),
    ('    /// <summary>Shown when every subject switch is off.</summary>',
     '''    /// <summary>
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
            logger.LogError(ex, "Test attempt not saved for UserId {UserId}. Has Database\\\\040_test_attempts.sql been run?", userId);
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
            logger.LogWarning(ex, "Test history unavailable for UserId {UserId}. Run Database\\\\040_test_attempts.sql", userId);
            return new TestHistory([], "Your test history could not be loaded right now.");
        }
    }

    /// <summary>Shown when every subject switch is off.</summary>'''),
])

# ---------------------------------------------------------------- Performance Test page: history section
patch("Views/Study/PerformanceTest.cshtml", "_TestHistory", [
    ('<link rel="stylesheet" href="/css/neetbee-study-dark.css?v=1">',
     '<link rel="stylesheet" href="/css/neetbee-study-dark.css?v=1">\n    <link rel="stylesheet" href="/css/neetbee-test-history.css?v=1">'),
    ("    </div>\n</div>\n\n@section Scripts {",
     "    </div>\n\n    <partial name=\"_TestHistory\" model=\"Model.History ?? iTutor.Web.Models.TestHistory.Empty\" />\n</div>\n\n@section Scripts {"),
])

# ---------------------------------------------------------------- test screen: tell mock-test.js where to save
patch("Views/Study/MockTestRun.cshtml", "data-save-url", [
    ('<link rel="stylesheet" href="/css/neetbee-mock-result.css?v=1">',
     '<link rel="stylesheet" href="/css/neetbee-mock-result.css?v=1">\n    <link rel="stylesheet" href="/css/neetbee-test-history.css?v=1">'),
    ('<script src="/js/mock-test.js?v=4"></script>', '<script src="/js/mock-test.js?v=5"></script>'),
    ('<div class="mt-page mr-page" id="mt-root" data-minutes="@Model.Minutes">',
     '<div class="mt-page mr-page" id="mt-root" data-minutes="@Model.Minutes"\n'
     '     data-test-type="@(Model.SetupAction == "PerformanceTest" ? "Performance" : "Mock")" data-scope="@Model.Scope"\n'
     '     data-save-url="@Url.Action("SaveTestAttempt", "Study")">\n'
     '    @Html.AntiForgeryToken()'),
])

# ---------------------------------------------------------------- mock-test.js: save on submit
patch("wwwroot/js/mock-test.js", "saveAttempt", [
    ("""    function submit() {
        if (phase !== "test") return;
        if (timer) clearInterval(timer);
        showSummary();
    }""",
     """    function submit() {
        if (phase !== "test") return;
        if (timer) clearInterval(timer);
        showSummary();
        saveAttempt();
    }

    // Saves this sitting to the member's test history. The server marks the answers itself.
    function saveAttempt() {
        var url = root.getAttribute("data-save-url");
        var tokenEl = root.querySelector('input[name="__RequestVerificationToken"]');
        if (!url || !tokenEl || questions.length === 0) return;

        var note = $("th-saved");
        if (!note) {
            note = el("p", "th-saved");
            note.id = "th-saved";
            var copy = summary.querySelector(".rs-hero-copy");
            (copy || summary).appendChild(note);
        }
        note.className = "th-saved";
        note.textContent = "Saving your result to your test history...";

        fetch(url, {
            method: "POST",
            credentials: "same-origin",
            headers: { "Content-Type": "application/json", "Accept": "application/json", "RequestVerificationToken": tokenEl.value },
            body: JSON.stringify({
                testType: root.getAttribute("data-test-type") || "Mock",
                scope: root.getAttribute("data-scope") || "Test",
                durationSeconds: Math.max(0, totalSeconds - Math.max(timeLeft, 0)),
                answers: questions.map(function (q, i) {
                    return { questionId: q.id, chosenIndex: answers[i] === undefined ? null : answers[i] };
                })
            })
        }).then(function (res) {
            return res.json().catch(function () { return {}; }).then(function (data) {
                if (!res.ok) throw new Error(data.error || "Your result could not be saved to your test history.");
                return data;
            });
        }).then(function (data) {
            note.textContent = "\\u2713 Saved to your test history. ";
            if (data.url) {
                var link = el("a", "", "View saved result");
                link.href = data.url;
                note.appendChild(link);
            }
        }).catch(function (err) {
            note.className = "th-saved is-error";
            note.textContent = err.message;
        });
    }"""),
])
print("done")
