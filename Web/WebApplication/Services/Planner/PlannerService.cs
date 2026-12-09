using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>Study Planner business logic. Every method works only on the signed-in member's own plan.</summary>
public interface IPlannerService
{
    Task<IReadOnlyList<CatalogueChapterDto>> GetCatalogueAsync(CancellationToken ct);
    Task<PlannerOverviewDto> GetOverviewAsync(int userId, CancellationToken ct);
    Task<PlannerOverviewDto> CreatePlanAsync(int userId, CreatePlanRequest request, CancellationToken ct);
    Task<PlannerOverviewDto> UpdateSettingsAsync(int userId, UpdatePlanSettingsRequest request, CancellationToken ct);
    Task<PlannerOverviewDto> RegenerateAsync(int userId, CancellationToken ct);
    Task DeletePlanAsync(int userId, CancellationToken ct);

    Task<IReadOnlyList<PlannerTaskDto>> GetTasksAsync(int userId, DateOnly from, DateOnly to, CancellationToken ct);
    Task<IReadOnlyList<CalendarDayDto>> GetCalendarAsync(int userId, int year, int month, CancellationToken ct);
    Task<PlannerTaskDto> AddTaskAsync(int userId, PlannerTaskRequest request, CancellationToken ct);
    Task<PlannerTaskDto> UpdateTaskAsync(int userId, int taskId, PlannerTaskRequest request, CancellationToken ct);
    Task DeleteTaskAsync(int userId, int taskId, CancellationToken ct);
    Task<TaskCompletionResultDto> SetTaskCompletedAsync(int userId, int taskId, bool completed, CancellationToken ct);
    Task<int> RescheduleOverdueAsync(int userId, CancellationToken ct);

    Task<PlannerProgressDto> GetProgressAsync(int userId, CancellationToken ct);
    Task SetChapterStatusAsync(int userId, int chapterId, string status, CancellationToken ct);
    Task<WeeklyReportDto> GetWeeklyReportAsync(int userId, DateOnly? weekStart, CancellationToken ct);
    Task<WeeklyTargetDto> GetWeeklyTargetAsync(int userId, DateOnly? weekStart, CancellationToken ct);
    Task<WeeklyTargetDto> SaveWeeklyTargetAsync(int userId, WeeklyTargetRequest request, CancellationToken ct);

    /// <summary>Figures for the dashboard. Null when there is no plan or the planner tables cannot be read.</summary>
    Task<PlannerDashboardSummary?> GetDashboardSummaryAsync(int userId, CancellationToken ct);
}

public sealed class PlannerService(PlannerRepository repository, PlannerClock clock, ILogger<PlannerService> logger) : IPlannerService
{
    private const int MaxRangeDays = 62;

    // =====================================================================================  plan

    public async Task<IReadOnlyList<CatalogueChapterDto>> GetCatalogueAsync(CancellationToken ct)
    {
        var catalogue = await repository.GetCatalogueAsync(ct);
        return catalogue.Select(c => new CatalogueChapterDto(c.Id, c.Subject, c.ChapterName, c.ClassLevel, c.EstimatedHours, c.QuestionCount)).ToList();
    }

    public async Task<PlannerOverviewDto> GetOverviewAsync(int userId, CancellationToken ct)
    {
        var today = clock.Today;
        var plan = await repository.GetActivePlanAsync(userId, ct);
        if (plan is null)
            return new PlannerOverviewDto(false, today, null, 0, null, [], [], null, null);

        var chapters = await repository.GetPlanChaptersAsync(plan.Id, ct);
        var chapterStats = await repository.GetChapterStatsAsync(plan.Id, ct);
        var todayTasks = await repository.GetTasksAsync(plan.Id, today, today, ct);
        var stats = await BuildStatsAsync(plan, chapters, chapterStats, today, ct);
        var nextMock = await repository.GetNextTaskAsync(plan.Id, PlannerTaskTypes.MockTest, today, ct);

        return new PlannerOverviewDto(
            true, today, ToPlanDto(plan, chapters), Math.Max(0, plan.TargetDate.DayNumber - today.DayNumber), stats,
            BuildSubjects(chapters, chapterStats), todayTasks.Select(t => ToDto(t, today)).ToList(),
            nextMock is null ? null : ToDto(nextMock, today), null);
    }

    public async Task<PlannerOverviewDto> CreatePlanAsync(int userId, CreatePlanRequest request, CancellationToken ct)
    {
        var today = clock.Today;
        ValidateTargetDate(request.TargetDate!.Value, today);

        var catalogue = await repository.GetCatalogueAsync(ct);
        var wanted = request.ChapterIds.ToHashSet();
        var selected = catalogue.Where(c => wanted.Contains(c.Id)).ToList();
        if (selected.Count == 0)
            throw new PlannerValidationException("None of the chosen chapters were found. Reload the page and choose your chapters again.");

        var plan = new StudyPlan { UserId = userId, StartDate = today, IsActive = true };
        ApplySettings(plan, request);
        var lookup = catalogue.ToDictionary(c => c.Id);

        var (planId, schedule) = await repository.CreatePlanAsync(plan, selected,
            (chapters, stats) => BuildSchedule(plan, today, chapters, stats, lookup, maxScale: 1.5), today, ct);

        logger.LogInformation("Study plan {PlanId} created for UserId {UserId}: {Chapters} chapters, {Tasks} tasks, target {TargetDate}",
            planId, userId, selected.Count, schedule.Tasks.Count, plan.TargetDate);

        var overview = await GetOverviewAsync(userId, ct);
        return overview with { Warning = schedule.Warning };
    }

    public async Task<PlannerOverviewDto> UpdateSettingsAsync(int userId, UpdatePlanSettingsRequest request, CancellationToken ct)
    {
        var today = clock.Today;
        var plan = await RequirePlanAsync(userId, ct);
        ValidateTargetDate(request.TargetDate!.Value, today);
        ApplySettings(plan, request);

        var catalogue = await repository.GetCatalogueAsync(ct);
        var lookup = catalogue.ToDictionary(c => c.Id);
        var existing = await repository.GetPlanChaptersAsync(plan.Id, ct);

        var add = new List<int>();
        var remove = new List<int>();
        if (request.ChapterIds is { } ids)
        {
            var desired = ids.Where(lookup.ContainsKey).ToHashSet();
            if (desired.Count == 0)
                throw new PlannerValidationException("Choose at least one chapter.");
            var current = existing.Select(c => c.SyllabusChapterId).ToHashSet();
            add.AddRange(desired.Where(id => !current.Contains(id)));
            remove.AddRange(existing.Where(c => !desired.Contains(c.SyllabusChapterId)).Select(c => c.Id));
        }

        var regenerate = request.Regenerate || add.Count > 0 || remove.Count > 0;
        var schedule = await repository.UpdatePlanAsync(plan, add, remove, regenerate,
            (chapters, stats) => BuildSchedule(plan, today, chapters, stats, lookup, maxScale: 1.0), today, ct);

        logger.LogInformation("Study plan {PlanId} settings saved by UserId {UserId}: +{Added} / -{Removed} chapters, regenerated {Regenerated}",
            plan.Id, userId, add.Count, remove.Count, regenerate);

        var overview = await GetOverviewAsync(userId, ct);
        return overview with { Warning = schedule?.Warning };
    }

    public async Task<PlannerOverviewDto> RegenerateAsync(int userId, CancellationToken ct)
    {
        var today = clock.Today;
        var plan = await RequirePlanAsync(userId, ct);
        if (plan.TargetDate <= today)
            throw new PlannerValidationException("Your target date has passed. Choose a new target date in Settings.");

        var catalogue = await repository.GetCatalogueAsync(ct);
        var lookup = catalogue.ToDictionary(c => c.Id);
        var schedule = await repository.UpdatePlanAsync(plan, [], [], true,
            (chapters, stats) => BuildSchedule(plan, today, chapters, stats, lookup, maxScale: 1.0), today, ct);

        logger.LogInformation("Study plan {PlanId} schedule regenerated by UserId {UserId}", plan.Id, userId);
        var overview = await GetOverviewAsync(userId, ct);
        return overview with { Warning = schedule?.Warning };
    }

    public async Task DeletePlanAsync(int userId, CancellationToken ct)
    {
        var plan = await RequirePlanAsync(userId, ct);
        await repository.DeletePlanAsync(userId, plan.Id, ct);
        logger.LogInformation("Study plan {PlanId} deleted by UserId {UserId}", plan.Id, userId);
    }

    // =====================================================================================  tasks

    public async Task<IReadOnlyList<PlannerTaskDto>> GetTasksAsync(int userId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from) throw new PlannerValidationException("The end date must be on or after the start date.");
        if (to.DayNumber - from.DayNumber > MaxRangeDays) throw new PlannerValidationException($"Ask for at most {MaxRangeDays} days at a time.");

        var plan = await RequirePlanAsync(userId, ct);
        var today = clock.Today;
        var tasks = await repository.GetTasksAsync(plan.Id, from, to, ct);
        return tasks.Select(t => ToDto(t, today)).ToList();
    }

    public async Task<IReadOnlyList<CalendarDayDto>> GetCalendarAsync(int userId, int year, int month, CancellationToken ct)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12)
            throw new PlannerValidationException("Choose a valid month.");

        var plan = await RequirePlanAsync(userId, ct);
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var tasks = await repository.GetTasksAsync(plan.Id, first, last, ct);
        var byDate = tasks.GroupBy(t => t.TaskDate).ToDictionary(g => g.Key, g => g.ToList());

        var days = new List<CalendarDayDto>();
        for (var d = first; d <= last; d = d.AddDays(1))
        {
            byDate.TryGetValue(d, out var list);
            list ??= [];
            days.Add(new CalendarDayDto(
                d,
                plan.IsStudyDay(d) && d >= plan.StartDate && d < plan.TargetDate,
                list.Count,
                list.Count(t => t.IsCompleted),
                list.Sum(t => t.DurationMinutes),
                list.Any(t => t.TaskType == PlannerTaskTypes.MockTest),
                list.Any(t => t.TaskType == PlannerTaskTypes.Revision),
                list.Where(t => t.Subject is not null).Select(t => t.Subject!).Distinct().ToList()));
        }
        return days;
    }

    public async Task<PlannerTaskDto> AddTaskAsync(int userId, PlannerTaskRequest request, CancellationToken ct)
    {
        var plan = await RequirePlanAsync(userId, ct);
        var task = new StudyPlanTask { StudyPlanId = plan.Id };
        await ApplyTaskRequestAsync(plan, task, request, ct);

        var id = await repository.AddTaskAsync(task, clock.Today, ct);
        logger.LogInformation("Planner task {TaskId} added by UserId {UserId}", id, userId);
        var saved = await repository.GetTaskForUserAsync(userId, id, ct)
            ?? throw new PlannerNotFoundException("The task was not found.");
        return ToDto(saved, clock.Today);
    }

    public async Task<PlannerTaskDto> UpdateTaskAsync(int userId, int taskId, PlannerTaskRequest request, CancellationToken ct)
    {
        var plan = await RequirePlanAsync(userId, ct);
        var task = await repository.GetTaskForUserAsync(userId, taskId, ct)
            ?? throw new PlannerNotFoundException("The task was not found.");

        var previousDate = task.TaskDate;
        await ApplyTaskRequestAsync(plan, task, request, ct);
        if (task.TaskDate != previousDate && task.RescheduledFrom is null)
            task.RescheduledFrom = previousDate;

        await repository.UpdateTaskAsync(task, previousDate, clock.Today, ct);
        logger.LogInformation("Planner task {TaskId} updated by UserId {UserId}", taskId, userId);
        var saved = await repository.GetTaskForUserAsync(userId, taskId, ct)
            ?? throw new PlannerNotFoundException("The task was not found.");
        return ToDto(saved, clock.Today);
    }

    public async Task DeleteTaskAsync(int userId, int taskId, CancellationToken ct)
    {
        var task = await repository.GetTaskForUserAsync(userId, taskId, ct)
            ?? throw new PlannerNotFoundException("The task was not found.");
        await repository.DeleteTaskAsync(task, clock.Today, ct);
        logger.LogInformation("Planner task {TaskId} deleted by UserId {UserId}", taskId, userId);
    }

    public async Task<TaskCompletionResultDto> SetTaskCompletedAsync(int userId, int taskId, bool completed, CancellationToken ct)
    {
        var today = clock.Today;
        var task = await repository.GetTaskForUserAsync(userId, taskId, ct)
            ?? throw new PlannerNotFoundException("The task was not found.");

        string? chapterCompleted = null;
        if (task.IsCompleted != completed)
        {
            var change = await repository.SetTaskCompletedAsync(task, completed, today, ct);
            if (change is { NewStatus: PlannerChapterStatuses.Completed } && change.OldStatus != PlannerChapterStatuses.Completed)
                chapterCompleted = change.ChapterName;
        }

        var plan = await RequirePlanAsync(userId, ct);
        var chapters = await repository.GetPlanChaptersAsync(plan.Id, ct);
        var chapterStats = await repository.GetChapterStatsAsync(plan.Id, ct);
        var stats = await BuildStatsAsync(plan, chapters, chapterStats, today, ct);
        var saved = await repository.GetTaskForUserAsync(userId, taskId, ct)
            ?? throw new PlannerNotFoundException("The task was not found.");

        return new TaskCompletionResultDto(ToDto(saved, today), chapterCompleted, stats, BuildSubjects(chapters, chapterStats));
    }

    /// <summary>
    /// Moves every incomplete task dated before today to the next study days that still have room
    /// (up to 125% of the daily study time), keeping their order. Returns how many tasks moved.
    /// </summary>
    public async Task<int> RescheduleOverdueAsync(int userId, CancellationToken ct)
    {
        var today = clock.Today;
        var plan = await RequirePlanAsync(userId, ct);
        var overdue = await repository.GetOverdueTasksAsync(plan.Id, today, ct);
        if (overdue.Count == 0) return 0;

        var studyDays = new List<DateOnly>();
        for (var d = today; d < plan.TargetDate; d = d.AddDays(1))
            if (plan.IsStudyDay(d)) studyDays.Add(d);
        if (studyDays.Count == 0)
            throw new PlannerValidationException("There are no study days left before your target date. Change the target date or study days in Settings.");

        var load = (await repository.GetDailyProgressAsync(plan.Id, today, plan.TargetDate.AddDays(-1), ct))
            .ToDictionary(p => p.Date, p => p.PlannedMinutes);
        var capacity = (int)Math.Round(plan.DailyStudyMinutes * 1.25);

        var moves = new List<(int TaskId, DateOnly From, DateOnly To)>();
        var startIndex = 0;
        foreach (var task in overdue)
        {
            DateOnly? chosen = null;
            for (var i = startIndex; i < studyDays.Count; i++)
            {
                var current = load.GetValueOrDefault(studyDays[i]);
                if (current + task.DurationMinutes <= capacity)
                {
                    chosen = studyDays[i];
                    startIndex = i;   // keep the original order: later tasks never land before earlier ones
                    break;
                }
            }
            var target = chosen ?? studyDays.Skip(startIndex).MinBy(d => load.GetValueOrDefault(d));
            load[target] = load.GetValueOrDefault(target) + task.DurationMinutes;
            moves.Add((task.Id, task.TaskDate, target));
        }

        await repository.MoveTasksAsync(plan.Id, moves, today, ct);
        logger.LogInformation("Rescheduled {Count} overdue planner tasks for UserId {UserId}", moves.Count, userId);
        return moves.Count;
    }

    // =====================================================================================  progress

    public async Task<PlannerProgressDto> GetProgressAsync(int userId, CancellationToken ct)
    {
        var today = clock.Today;
        var plan = await RequirePlanAsync(userId, ct);
        var chapters = await repository.GetPlanChaptersAsync(plan.Id, ct);
        var chapterStats = await repository.GetChapterStatsAsync(plan.Id, ct);
        var stats = await BuildStatsAsync(plan, chapters, chapterStats, today, ct);

        var dailyFrom = today.AddDays(-13);
        var weeklyFrom = PlannerClock.WeekStart(today).AddDays(-7 * 7);
        var rows = await repository.GetDailyProgressAsync(plan.Id, weeklyFrom, PlannerClock.WeekStart(today).AddDays(6), ct);
        var byDate = rows.ToDictionary(r => r.Date);

        var daily = new List<DailyProgress>();
        for (var d = dailyFrom; d <= today; d = d.AddDays(1))
            daily.Add(byDate.TryGetValue(d, out var row) ? row : new DailyProgress(d, 0, 0, 0, 0));

        var weekly = new List<WeekHoursDto>();
        for (var w = weeklyFrom; w <= PlannerClock.WeekStart(today); w = w.AddDays(7))
        {
            var end = w.AddDays(6);
            var inWeek = rows.Where(r => r.Date >= w && r.Date <= end).ToList();
            weekly.Add(new WeekHoursDto(w, inWeek.Sum(r => r.PlannedMinutes), inWeek.Sum(r => r.CompletedMinutes)));
        }

        var chapterDtos = chapters.Select(c =>
        {
            chapterStats.TryGetValue(c.Id, out var s);
            return new ChapterProgressDto(c.Id, c.SyllabusChapterId, c.Subject, c.ChapterName, c.Status, c.PlannedMinutes,
                s?.CompletedMinutes ?? 0, s?.StudyTasks ?? 0, s?.StudyTasksDone ?? 0, c.CompletedAt);
        }).ToList();

        var activity = await repository.GetActivityAsync(plan.Id, 25, ct);
        return new PlannerProgressDto(stats, BuildSubjects(chapters, chapterStats), chapterDtos, daily, weekly, activity);
    }

    public async Task SetChapterStatusAsync(int userId, int chapterId, string status, CancellationToken ct)
    {
        var normalized = PlannerChapterStatuses.Normalize(status)
            ?? throw new PlannerValidationException("Status must be NotStarted, InProgress or Completed.");
        var plan = await RequirePlanAsync(userId, ct);
        if (!await repository.SetChapterStatusAsync(plan.Id, chapterId, normalized, clock.Today, ct))
            throw new PlannerNotFoundException("The chapter is not part of your plan.");
        logger.LogInformation("Chapter {ChapterId} set to {Status} by UserId {UserId}", chapterId, normalized, userId);
    }

    public async Task<WeeklyReportDto> GetWeeklyReportAsync(int userId, DateOnly? weekStart, CancellationToken ct)
    {
        var today = clock.Today;
        var plan = await RequirePlanAsync(userId, ct);
        var start = PlannerClock.WeekStart(weekStart ?? today);
        var end = start.AddDays(6);

        var rows = (await repository.GetDailyProgressAsync(plan.Id, start, end, ct)).ToDictionary(r => r.Date);
        var days = Enumerable.Range(0, 7).Select(i => start.AddDays(i))
            .Select(d => rows.TryGetValue(d, out var r) ? r : new DailyProgress(d, 0, 0, 0, 0)).ToList();

        var planned = await repository.GetTasksAsync(plan.Id, start, end, ct);
        var completed = await repository.GetTasksCompletedBetweenAsync(plan.Id, start, end, ct);
        var chapters = await repository.GetPlanChaptersAsync(plan.Id, ct);
        var chaptersDone = chapters
            .Where(c => c.Status == PlannerChapterStatuses.Completed && c.CompletedAt is { } at && InRange(clock.ToLocalDate(at), start, end))
            .Select(c => $"{c.ChapterName} ({c.Subject})").ToList();

        var subjectMinutes = PlannerSubjects.All.ToDictionary(s => s, _ => 0);
        foreach (var task in completed)
        {
            var key = task.Subject ?? "Mixed";
            subjectMinutes[key] = subjectMinutes.GetValueOrDefault(key) + task.DurationMinutes;
        }

        var plannedMinutes = days.Sum(d => d.PlannedMinutes);
        var completedMinutes = days.Sum(d => d.CompletedMinutes);
        var tasksPlanned = planned.Count;
        var tasksCompleted = planned.Count(t => t.IsCompleted);
        var percent = tasksPlanned == 0 ? 0 : (int)Math.Round(100.0 * tasksCompleted / tasksPlanned);
        var mocks = completed.Count(t => t.TaskType == PlannerTaskTypes.MockTest);

        var target = await BuildTargetAsync(plan, start, planned, completed, chaptersDone.Count, ct);
        var studyDates = await repository.GetStudyDatesAsync(plan.Id, ct);
        var (streak, _) = Streaks(plan, studyDates, today);
        var pending = planned.Where(t => !t.IsCompleted && t.TaskDate <= today).Select(t => ToDto(t, today)).ToList();

        var highlights = new List<string>
        {
            $"You studied {Hours(completedMinutes)} of the {Hours(plannedMinutes)} planned this week.",
            $"{tasksCompleted} of {tasksPlanned} scheduled tasks completed ({percent}%)."
        };
        var best = days.Where(d => d.CompletedMinutes > 0).OrderByDescending(d => d.CompletedMinutes).FirstOrDefault();
        if (best is not null)
            highlights.Add($"Best day: {best.Date.DayOfWeek} with {Hours(best.CompletedMinutes)} of study.");
        if (chaptersDone.Count > 0)
            highlights.Add($"Chapters completed: {string.Join(", ", chaptersDone)}.");
        if (mocks > 0)
            highlights.Add($"{mocks} mock test(s) taken.");
        var weakest = PlannerSubjects.All.OrderBy(s => subjectMinutes.GetValueOrDefault(s)).First();
        if (completedMinutes > 0)
            highlights.Add($"{weakest} got the least study time this week ({Hours(subjectMinutes.GetValueOrDefault(weakest))}).");
        if (target.TargetMinutes > 0)
            highlights.Add(target.ActualMinutes >= target.TargetMinutes
                ? "Weekly study-hours target reached. Well done!"
                : $"{Hours(target.TargetMinutes - target.ActualMinutes)} short of the weekly study-hours target.");
        if (pending.Count > 0)
            highlights.Add($"{pending.Count} task(s) still pending. Use \"Reschedule missed tasks\" to move them forward.");
        if (streak > 0)
            highlights.Add($"Current study streak: {streak} day(s).");

        return new WeeklyReportDto(start, end, days, plannedMinutes, completedMinutes, tasksPlanned, tasksCompleted, percent,
            chaptersDone, mocks, subjectMinutes, target, streak, highlights, pending);
    }

    public async Task<WeeklyTargetDto> GetWeeklyTargetAsync(int userId, DateOnly? weekStart, CancellationToken ct)
    {
        var plan = await RequirePlanAsync(userId, ct);
        var start = PlannerClock.WeekStart(weekStart ?? clock.Today);
        var end = start.AddDays(6);
        var planned = await repository.GetTasksAsync(plan.Id, start, end, ct);
        var completed = await repository.GetTasksCompletedBetweenAsync(plan.Id, start, end, ct);
        var chapters = await repository.GetPlanChaptersAsync(plan.Id, ct);
        var chaptersDone = chapters.Count(c => c.Status == PlannerChapterStatuses.Completed && c.CompletedAt is { } at && InRange(clock.ToLocalDate(at), start, end));
        return await BuildTargetAsync(plan, start, planned, completed, chaptersDone, ct);
    }

    public async Task<WeeklyTargetDto> SaveWeeklyTargetAsync(int userId, WeeklyTargetRequest request, CancellationToken ct)
    {
        var plan = await RequirePlanAsync(userId, ct);
        var start = PlannerClock.WeekStart(request.WeekStart!.Value);
        var target = new WeeklyTarget(0, start, (int)Math.Round(request.TargetHours * 60), request.TargetChapters,
            request.TargetMockTests, request.TargetTasks, string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim());
        await repository.SaveWeeklyTargetAsync(plan.Id, target, clock.Today, ct);
        logger.LogInformation("Weekly target for {WeekStart} saved by UserId {UserId}", start, userId);
        return await GetWeeklyTargetAsync(userId, start, ct);
    }

    public async Task<PlannerDashboardSummary?> GetDashboardSummaryAsync(int userId, CancellationToken ct)
    {
        try
        {
            var today = clock.Today;
            var plan = await repository.GetActivePlanAsync(userId, ct);
            if (plan is null) return null;

            var chapters = await repository.GetPlanChaptersAsync(plan.Id, ct);
            var chapterStats = await repository.GetChapterStatsAsync(plan.Id, ct);
            var stats = await BuildStatsAsync(plan, chapters, chapterStats, today, ct);
            var tasks = await repository.GetTasksAsync(plan.Id, today, today, ct);
            return new PlannerDashboardSummary(stats, BuildSubjects(chapters, chapterStats), tasks.Select(t => ToDto(t, today)).ToList(),
                Math.Max(0, plan.TargetDate.DayNumber - today.DayNumber), plan.TargetDate, plan.Title);
        }
        catch (SqlException ex)
        {
            // The dashboard must keep working even before 038_study_planner.sql has been run.
            logger.LogWarning(ex, "Planner summary unavailable for UserId {UserId}; run Database\\038_study_planner.sql", userId);
            return null;
        }
    }

    // =====================================================================================  helpers

    private async Task<StudyPlan> RequirePlanAsync(int userId, CancellationToken ct) =>
        await repository.GetActivePlanAsync(userId, ct)
        ?? throw new PlannerNotFoundException("You do not have a study plan yet. Create one on the My Plan tab.");

    private static void ValidateTargetDate(DateOnly target, DateOnly today)
    {
        if (target <= today)
            throw new PlannerValidationException("The target date must be after today.");
        if (target > today.AddYears(3))
            throw new PlannerValidationException("The target date must be within the next three years.");
    }

    private static void ApplySettings(StudyPlan plan, PlanSettingsRequestBase request)
    {
        plan.ExamYear = request.ExamYear;
        plan.TargetDate = request.TargetDate!.Value;
        plan.DailyStudyMinutes = Math.Clamp((int)Math.Round(request.DailyStudyHours * 60 / 5) * 5, 30, 960);
        plan.StudyDaysMask = StudyPlan.MaskFrom(request.StudyDays);
        if (plan.StudyDaysMask == 0) throw new PlannerValidationException("Choose at least one study day.");
        plan.RevisionEveryDays = request.RevisionEveryDays;
        plan.MockTestEveryDays = request.MockTestEveryDays;
        plan.FinalRevisionDays = request.FinalRevisionDays;
        plan.Title = string.IsNullOrWhiteSpace(request.Title) ? $"NEET {request.ExamYear} Study Plan" : request.Title.Trim();
    }

    /// <summary>Copies a task request onto a task, checking the chapter belongs to the member's plan.</summary>
    private async Task ApplyTaskRequestAsync(StudyPlan plan, StudyPlanTask task, PlannerTaskRequest request, CancellationToken ct)
    {
        var date = request.TaskDate!.Value;
        if (date > plan.TargetDate)
            throw new PlannerValidationException("Tasks cannot be scheduled after your target date.");
        if (date < plan.StartDate.AddDays(-30))
            throw new PlannerValidationException("That date is too far before the start of your plan.");

        var subject = PlannerSubjects.Normalize(request.Subject);
        int? chapterId = null;
        if (request.ChapterId is { } id)
        {
            var chapters = await repository.GetPlanChaptersAsync(plan.Id, ct);
            var chapter = chapters.FirstOrDefault(c => c.Id == id)
                ?? throw new PlannerValidationException("The chosen chapter is not part of your plan.");
            chapterId = chapter.Id;
            subject ??= chapter.Subject;
        }

        task.TaskDate = date;
        task.Title = request.Title.Trim();
        task.TaskType = PlannerTaskTypes.Normalize(request.TaskType) ?? PlannerTaskTypes.Custom;
        task.Subject = subject;
        task.DurationMinutes = Math.Clamp(request.DurationMinutes, 5, 600);
        task.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        task.StudyPlanSubjectId = chapterId;
    }

    /// <summary>Turns the plan's unfinished chapters into generator input and builds the schedule from <paramref name="from"/>.</summary>
    private static GeneratedSchedule BuildSchedule(
        StudyPlan plan, DateOnly from, IReadOnlyList<StudyPlanChapter> chapters, IReadOnlyDictionary<int, ChapterTaskStats> stats,
        IReadOnlyDictionary<int, SyllabusChapter> catalogue, double maxScale)
    {
        var pending = new List<ScheduleChapter>();
        foreach (var chapter in chapters)
        {
            if (chapter.Status == PlannerChapterStatuses.Completed) continue;
            var done = stats.TryGetValue(chapter.Id, out var s) ? s.StudyCompletedMinutes : 0;
            var estimate = catalogue.TryGetValue(chapter.SyllabusChapterId, out var c) ? (int)Math.Round(c.EstimatedHours * 60) : 360;
            var planned = chapter.PlannedMinutes > 0 ? chapter.PlannedMinutes : estimate;
            var left = planned - done;
            if (left < 30)
            {
                if (done > 0) continue;   // practically finished: only revision remains
                left = estimate;
            }
            pending.Add(new ScheduleChapter(chapter.Id, chapter.Subject, chapter.ChapterName, left, chapter.SortOrder));
        }

        var pool = chapters.Select(c => new ScheduleChapter(c.Id, c.Subject, c.ChapterName, 0, c.SortOrder)).ToList();
        var settings = new ScheduleSettings(from, plan.TargetDate, plan.DailyStudyMinutes, plan.StudyDaysMask,
            plan.RevisionEveryDays, plan.MockTestEveryDays, plan.FinalRevisionDays, maxScale);
        return PlannerScheduleGenerator.Generate(settings, pending, pool);
    }

    private async Task<PlannerStatsDto> BuildStatsAsync(
        StudyPlan plan, IReadOnlyList<StudyPlanChapter> chapters, IReadOnlyDictionary<int, ChapterTaskStats> chapterStats,
        DateOnly today, CancellationToken ct)
    {
        var totals = await repository.GetTotalsAsync(plan.Id, ct);
        var studyDates = await repository.GetStudyDatesAsync(plan.Id, ct);
        var (current, longest) = Streaks(plan, studyDates, today);

        var weekStart = PlannerClock.WeekStart(today);
        var week = await repository.GetDailyProgressAsync(plan.Id, weekStart, weekStart.AddDays(6), ct);
        var todayRow = week.FirstOrDefault(d => d.Date == today);
        var overdue = await repository.GetOverdueTasksAsync(plan.Id, today, ct);

        var subjects = BuildSubjects(chapters, chapterStats);
        var plannedAll = subjects.Sum(s => s.PlannedMinutes);
        var doneAll = subjects.Sum(s => s.CompletedMinutes);
        var preparation = plannedAll == 0 ? 0 : (int)Math.Round(100.0 * doneAll / plannedAll);

        return new PlannerStatsDto(
            preparation, current, longest,
            todayRow?.CompletedMinutes ?? 0, todayRow?.PlannedMinutes ?? 0,
            week.Sum(d => d.CompletedMinutes), week.Sum(d => d.PlannedMinutes),
            totals.MinutesCompleted, totals.TasksCompleted, totals.TasksTotal,
            chapters.Count(c => c.Status == PlannerChapterStatuses.Completed), chapters.Count,
            overdue.Count);
    }

    /// <summary>
    /// Subject progress: study minutes done against study minutes planned for the subject's chapters
    /// (a chapter marked Completed counts in full).
    /// </summary>
    private static IReadOnlyList<SubjectProgressDto> BuildSubjects(IReadOnlyList<StudyPlanChapter> chapters, IReadOnlyDictionary<int, ChapterTaskStats> stats)
    {
        return PlannerSubjects.All.Select(subject =>
        {
            var list = chapters.Where(c => string.Equals(c.Subject, subject, StringComparison.OrdinalIgnoreCase)).ToList();
            var planned = 0;
            var done = 0;
            foreach (var chapter in list)
            {
                var p = Math.Max(chapter.PlannedMinutes, 1);
                var d = chapter.Status == PlannerChapterStatuses.Completed
                    ? p
                    : Math.Min(p, stats.TryGetValue(chapter.Id, out var s) ? s.StudyCompletedMinutes : 0);
                planned += p;
                done += d;
            }
            var percent = planned == 0 ? 0 : (int)Math.Round(100.0 * done / planned);
            return new SubjectProgressDto(subject, list.Count,
                list.Count(c => c.Status == PlannerChapterStatuses.Completed),
                list.Count(c => c.Status == PlannerChapterStatuses.InProgress),
                percent, planned, done);
        }).ToList();
    }

    private async Task<WeeklyTargetDto> BuildTargetAsync(
        StudyPlan plan, DateOnly start, IReadOnlyList<StudyPlanTask> planned, IReadOnlyList<StudyPlanTask> completed,
        int chaptersDone, CancellationToken ct)
    {
        var end = start.AddDays(6);
        var saved = await repository.GetWeeklyTargetAsync(plan.Id, start, ct);
        int minutes, chapters, mocks, tasks;
        string? notes = null;
        if (saved is not null)
        {
            (minutes, chapters, mocks, tasks, notes) = (saved.TargetMinutes, saved.TargetChapters, saved.TargetMockTests, saved.TargetTasks, saved.Notes);
        }
        else
        {
            // Suggested target: what the schedule itself plans for this week.
            var endDates = await repository.GetChapterEndDatesAsync(plan.Id, ct);
            minutes = planned.Sum(t => t.DurationMinutes);
            chapters = endDates.Count(e => InRange(e.Value, start, end));
            mocks = planned.Count(t => t.TaskType == PlannerTaskTypes.MockTest);
            tasks = planned.Count;
        }

        return new WeeklyTargetDto(start, end, saved is not null, minutes, chapters, mocks, tasks, notes,
            completed.Sum(t => t.DurationMinutes), chaptersDone,
            completed.Count(t => t.TaskType == PlannerTaskTypes.MockTest), completed.Count);
    }

    /// <summary>
    /// Current and longest streak of study days with at least one completed task. Days that are not study days in
    /// the plan neither break nor extend a streak, and today only counts once something is done.
    /// </summary>
    private static (int Current, int Longest) Streaks(StudyPlan plan, IReadOnlyList<DateOnly> studyDates, DateOnly today)
    {
        if (studyDates.Count == 0) return (0, 0);
        var set = studyDates.ToHashSet();
        var earliest = studyDates.Min();
        var first = earliest < plan.StartDate ? earliest : plan.StartDate;

        var current = 0;
        var day = set.Contains(today) ? today : today.AddDays(-1);
        for (; day >= first; day = day.AddDays(-1))
        {
            if (set.Contains(day)) current++;
            else if (plan.IsStudyDay(day)) break;
        }

        var longest = 0;
        var run = 0;
        for (var d = first; d <= today; d = d.AddDays(1))
        {
            if (set.Contains(d)) longest = Math.Max(longest, ++run);
            else if (plan.IsStudyDay(d) && d != today) run = 0;
        }
        return (current, Math.Max(longest, current));
    }

    private static PlanDto ToPlanDto(StudyPlan plan, IReadOnlyList<StudyPlanChapter> chapters) => new(
        plan.Id, plan.Title, plan.ExamYear, plan.StartDate, plan.TargetDate, plan.DailyStudyMinutes, plan.StudyDays,
        plan.RevisionEveryDays, plan.MockTestEveryDays, plan.FinalRevisionDays,
        chapters.Select(c => c.SyllabusChapterId).ToList());

    /// <summary>Task for the browser, with a link to the NEET BEE module that helps with it.</summary>
    private static PlannerTaskDto ToDto(StudyPlanTask task, DateOnly today)
    {
        var subjectQuery = task.Subject is null ? string.Empty : "?subject=" + Uri.EscapeDataString(task.Subject);
        (string? link, string? label) = task.TaskType switch
        {
            PlannerTaskTypes.Study => (task.Subject is null ? "/Study/Courses" : "/Study/RevisionNotes" + subjectQuery, "Open notes"),
            PlannerTaskTypes.Practice => ("/Study/QuestionBank" + subjectQuery, "Question Bank"),
            PlannerTaskTypes.Revision => ("/Study/RevisionNotes" + subjectQuery, "Revision notes"),
            PlannerTaskTypes.MockTest => ("/Study/MockTests", "Practice Tests"),
            PlannerTaskTypes.Audio => ("/Study/AudioLearning", "Audio Lessons"),
            _ => ((string?)null, (string?)null)
        };

        return new PlannerTaskDto(task.Id, task.TaskDate, task.Subject, task.Title, task.TaskType, task.DurationMinutes,
            task.IsCompleted, task.CompletedOn, task.Notes, task.IsAutoGenerated, task.RescheduledFrom, task.StudyPlanSubjectId,
            task.ChapterName, link, label, !task.IsCompleted && task.TaskDate < today);
    }

    private static bool InRange(DateOnly date, DateOnly start, DateOnly end) => date >= start && date <= end;

    private static string Hours(int minutes)
    {
        var h = minutes / 60;
        var m = minutes % 60;
        return h == 0 ? $"{m} min" : m == 0 ? $"{h} h" : $"{h} h {m} min";
    }
}
