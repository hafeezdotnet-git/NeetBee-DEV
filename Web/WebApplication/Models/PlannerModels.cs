using System.ComponentModel.DataAnnotations;

namespace iTutor.Web.Models;

// ============================================================================
// Study Planner: constants, database rows, request DTOs (with validation) and response DTOs.
// Tables are created by Database\038_study_planner.sql.
// ============================================================================

/// <summary>The three NEET subjects, in display order.</summary>
public static class PlannerSubjects
{
    public const string Physics = "Physics";
    public const string Chemistry = "Chemistry";
    public const string Biology = "Biology";

    public static readonly IReadOnlyList<string> All = [Physics, Chemistry, Biology];

    /// <summary>The canonical subject name, or null when the value is not a NEET subject.</summary>
    public static string? Normalize(string? value) =>
        All.FirstOrDefault(s => string.Equals(s, value?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>Task kinds stored in dbo.StudyPlanTasks.TaskType.</summary>
public static class PlannerTaskTypes
{
    public const string Study = "Study";
    public const string Practice = "Practice";
    public const string Revision = "Revision";
    public const string MockTest = "MockTest";
    public const string Audio = "Audio";
    public const string Custom = "Custom";

    public static readonly IReadOnlyList<string> All = [Study, Practice, Revision, MockTest, Audio, Custom];

    public static string? Normalize(string? value) =>
        All.FirstOrDefault(t => string.Equals(t, value?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>Chapter states stored in dbo.StudyPlanSubjects.Status.</summary>
public static class PlannerChapterStatuses
{
    public const string NotStarted = "NotStarted";
    public const string InProgress = "InProgress";
    public const string Completed = "Completed";

    public static readonly IReadOnlyList<string> All = [NotStarted, InProgress, Completed];

    public static string? Normalize(string? value) =>
        All.FirstOrDefault(s => string.Equals(s, value?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>A request the planner cannot carry out because of the member's input (returned as 400).</summary>
public sealed class PlannerValidationException(string message) : Exception(message);

/// <summary>The plan, task or chapter does not exist for this member (returned as 404).</summary>
public sealed class PlannerNotFoundException(string message) : Exception(message);

// ---------------------------------------------------------------- database rows

/// <summary>One chapter of the catalogue (dbo.SyllabusChapters), with how many Question Bank questions it has.</summary>
public sealed record SyllabusChapter(int Id, string Subject, string ChapterName, int? ClassLevel, decimal EstimatedHours, int SortOrder, int QuestionCount);

/// <summary>dbo.StudyPlans row.</summary>
public sealed class StudyPlan
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int ExamYear { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly TargetDate { get; set; }
    public int DailyStudyMinutes { get; set; }
    public byte StudyDaysMask { get; set; }
    public int RevisionEveryDays { get; set; }
    public int MockTestEveryDays { get; set; }
    public int FinalRevisionDays { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>True when the plan has study on this day of the week.</summary>
    public bool IsStudyDay(DateOnly date) => IsStudyDay(StudyDaysMask, date);

    public static bool IsStudyDay(byte mask, DateOnly date) => (mask & (1 << (int)date.DayOfWeek)) != 0;

    /// <summary>Days of the week as numbers (0 = Sunday ... 6 = Saturday).</summary>
    public IReadOnlyList<int> StudyDays => Enumerable.Range(0, 7).Where(d => (StudyDaysMask & (1 << d)) != 0).ToList();

    public static byte MaskFrom(IEnumerable<int> days) =>
        (byte)days.Where(d => d is >= 0 and <= 6).Distinct().Aggregate(0, (mask, d) => mask | (1 << d));
}

/// <summary>dbo.StudyPlanSubjects row: one chapter chosen for a plan.</summary>
public sealed record StudyPlanChapter(
    int Id, int StudyPlanId, int SyllabusChapterId, string Subject, string ChapterName,
    int PlannedMinutes, string Status, DateTime? CompletedAt, int SortOrder);

/// <summary>dbo.StudyPlanTasks row.</summary>
public sealed class StudyPlanTask
{
    public int Id { get; set; }
    public int StudyPlanId { get; set; }
    public int? StudyPlanSubjectId { get; set; }
    public DateOnly TaskDate { get; set; }
    public string? Subject { get; set; }
    public string Title { get; set; } = string.Empty;
    public string TaskType { get; set; } = PlannerTaskTypes.Custom;
    public int DurationMinutes { get; set; }
    public bool IsCompleted { get; set; }
    public DateOnly? CompletedOn { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? Notes { get; set; }
    public bool IsAutoGenerated { get; set; }
    public DateOnly? RescheduledFrom { get; set; }
    public int SortOrder { get; set; }

    /// <summary>Chapter name, filled when the task is read with its chapter.</summary>
    public string? ChapterName { get; set; }
}

/// <summary>dbo.StudyPlanProgress row: one day's planned and completed totals.</summary>
public sealed record DailyProgress(DateOnly Date, int PlannedMinutes, int CompletedMinutes, int TasksPlanned, int TasksCompleted);

/// <summary>dbo.StudyPlanWeeklyTargets row.</summary>
public sealed record WeeklyTarget(int Id, DateOnly WeekStart, int TargetMinutes, int TargetChapters, int TargetMockTests, int TargetTasks, string? Notes);

/// <summary>dbo.StudyPlanActivityHistory row.</summary>
public sealed record PlanActivity(long Id, int? TaskId, string ActivityType, string Description, DateOnly ActivityDate, DateTime CreatedAt);

// ---------------------------------------------------------------- requests

/// <summary>Settings shared by "create plan" and "update settings".</summary>
public abstract class PlanSettingsRequestBase : IValidatableObject
{
    [Range(2000, 2100, ErrorMessage = "Choose a valid NEET examination year.")]
    public int ExamYear { get; set; }

    [Required(ErrorMessage = "Choose your target (exam) date.")]
    public DateOnly? TargetDate { get; set; }

    [Range(0.5, 16, ErrorMessage = "Daily study hours must be between 0.5 and 16.")]
    public decimal DailyStudyHours { get; set; }

    [Required, MinLength(1, ErrorMessage = "Choose at least one study day.")]
    public List<int> StudyDays { get; set; } = [];

    [Range(0, 30, ErrorMessage = "Revision frequency must be between 0 (none) and 30 study days.")]
    public int RevisionEveryDays { get; set; } = 6;

    [Range(0, 60, ErrorMessage = "Mock test frequency must be between 0 (none) and 60 study days.")]
    public int MockTestEveryDays { get; set; } = 14;

    [Range(0, 180, ErrorMessage = "Final revision period must be between 0 and 180 days.")]
    public int FinalRevisionDays { get; set; } = 30;

    [StringLength(120)]
    public string? Title { get; set; }

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StudyDays.Any(d => d is < 0 or > 6))
            yield return new ValidationResult("Study days must be 0 (Sunday) to 6 (Saturday).", [nameof(StudyDays)]);
        if (TargetDate is { } date && date.Year != ExamYear && date.Year != ExamYear - 1)
            yield return new ValidationResult("The target date should fall in (or just before) the examination year.", [nameof(TargetDate)]);
    }
}

/// <summary>POST api/planner/plan.</summary>
public sealed class CreatePlanRequest : PlanSettingsRequestBase
{
    [Required, MinLength(1, ErrorMessage = "Choose at least one chapter.")]
    public List<int> ChapterIds { get; set; } = [];
}

/// <summary>PUT api/planner/plan/settings. ChapterIds null keeps the chosen chapters.</summary>
public sealed class UpdatePlanSettingsRequest : PlanSettingsRequestBase
{
    public List<int>? ChapterIds { get; set; }

    /// <summary>Rebuild the pending schedule from today with the new settings.</summary>
    public bool Regenerate { get; set; } = true;
}

/// <summary>POST api/planner/tasks and PUT api/planner/tasks/{id}.</summary>
public sealed class PlannerTaskRequest : IValidatableObject
{
    [Required(ErrorMessage = "Choose a date for the task.")]
    public DateOnly? TaskDate { get; set; }

    [Required(ErrorMessage = "Enter a title."), StringLength(200, MinimumLength = 2, ErrorMessage = "The title must be 2 to 200 characters.")]
    public string Title { get; set; } = string.Empty;

    [Required]
    public string TaskType { get; set; } = PlannerTaskTypes.Custom;

    public string? Subject { get; set; }

    [Range(5, 600, ErrorMessage = "Duration must be between 5 and 600 minutes.")]
    public int DurationMinutes { get; set; } = 60;

    [StringLength(500)]
    public string? Notes { get; set; }

    /// <summary>dbo.StudyPlanSubjects.Id of the linked chapter, if any.</summary>
    public int? ChapterId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (PlannerTaskTypes.Normalize(TaskType) is null)
            yield return new ValidationResult("Unknown task type.", [nameof(TaskType)]);
        if (!string.IsNullOrWhiteSpace(Subject) && PlannerSubjects.Normalize(Subject) is null)
            yield return new ValidationResult("Subject must be Physics, Chemistry or Biology.", [nameof(Subject)]);
    }
}

/// <summary>POST api/planner/tasks/{id}/complete.</summary>
public sealed class TaskCompletionRequest
{
    public bool IsCompleted { get; set; }
}

/// <summary>PUT api/planner/chapters/{id}/status.</summary>
public sealed class ChapterStatusRequest
{
    [Required]
    public string Status { get; set; } = PlannerChapterStatuses.NotStarted;
}

/// <summary>PUT api/planner/targets.</summary>
public sealed class WeeklyTargetRequest
{
    [Required]
    public DateOnly? WeekStart { get; set; }

    [Range(0, 112, ErrorMessage = "Target hours must be between 0 and 112.")]
    public decimal TargetHours { get; set; }

    [Range(0, 100)]
    public int TargetChapters { get; set; }

    [Range(0, 14)]
    public int TargetMockTests { get; set; }

    [Range(0, 300)]
    public int TargetTasks { get; set; }

    [StringLength(300)]
    public string? Notes { get; set; }
}

// ---------------------------------------------------------------- responses

public sealed record PlanDto(
    int Id, string Title, int ExamYear, DateOnly StartDate, DateOnly TargetDate, int DailyStudyMinutes,
    IReadOnlyList<int> StudyDays, int RevisionEveryDays, int MockTestEveryDays, int FinalRevisionDays,
    IReadOnlyList<int> ChapterIds);

public sealed record PlannerTaskDto(
    int Id, DateOnly Date, string? Subject, string Title, string Type, int DurationMinutes, bool IsCompleted,
    DateOnly? CompletedOn, string? Notes, bool IsAutoGenerated, DateOnly? RescheduledFrom, int? ChapterId,
    string? ChapterName, string? Link, string? LinkLabel, bool IsOverdue);

public sealed record SubjectProgressDto(
    string Subject, int TotalChapters, int CompletedChapters, int InProgressChapters, int Percent,
    int PlannedMinutes, int CompletedMinutes);

public sealed record ChapterProgressDto(
    int Id, int SyllabusChapterId, string Subject, string Name, string Status, int PlannedMinutes,
    int CompletedMinutes, int StudyTasks, int StudyTasksDone, DateTime? CompletedAt);

public sealed record PlannerStatsDto(
    int PreparationPercent, int CurrentStreak, int LongestStreak,
    int TodayMinutes, int TodayPlannedMinutes, int WeekMinutes, int WeekPlannedMinutes,
    int TotalCompletedMinutes, int TasksCompleted, int TasksTotal, int ChaptersCompleted, int ChaptersTotal,
    int OverdueTasks);

public sealed record PlannerOverviewDto(
    bool HasPlan, DateOnly Today, PlanDto? Plan, int DaysToExam, PlannerStatsDto? Stats,
    IReadOnlyList<SubjectProgressDto> Subjects, IReadOnlyList<PlannerTaskDto> TodayTasks,
    PlannerTaskDto? NextMockTest, string? Warning);

public sealed record CalendarDayDto(
    DateOnly Date, bool IsStudyDay, int Tasks, int Completed, int PlannedMinutes,
    bool HasMockTest, bool HasRevision, IReadOnlyList<string> Subjects);

public sealed record CatalogueChapterDto(int Id, string Subject, string Name, int? ClassLevel, decimal EstimatedHours, int QuestionCount);

public sealed record WeekHoursDto(DateOnly WeekStart, int PlannedMinutes, int CompletedMinutes);

public sealed record PlannerProgressDto(
    PlannerStatsDto Stats, IReadOnlyList<SubjectProgressDto> Subjects, IReadOnlyList<ChapterProgressDto> Chapters,
    IReadOnlyList<DailyProgress> Daily, IReadOnlyList<WeekHoursDto> Weekly, IReadOnlyList<PlanActivity> Activity);

public sealed record WeeklyTargetDto(
    DateOnly WeekStart, DateOnly WeekEnd, bool IsSaved, int TargetMinutes, int TargetChapters, int TargetMockTests,
    int TargetTasks, string? Notes, int ActualMinutes, int ActualChapters, int ActualMockTests, int ActualTasks);

public sealed record WeeklyReportDto(
    DateOnly WeekStart, DateOnly WeekEnd, IReadOnlyList<DailyProgress> Days,
    int PlannedMinutes, int CompletedMinutes, int TasksPlanned, int TasksCompleted, int CompletionPercent,
    IReadOnlyList<string> ChaptersCompleted, int MockTestsCompleted,
    IReadOnlyDictionary<string, int> SubjectMinutes, WeeklyTargetDto Target, int CurrentStreak,
    IReadOnlyList<string> Highlights, IReadOnlyList<PlannerTaskDto> PendingTasks);

/// <summary>Planner figures shown on the member dashboard. Null when the member has no plan yet.</summary>
public sealed record PlannerDashboardSummary(
    PlannerStatsDto Stats, IReadOnlyList<SubjectProgressDto> Subjects, IReadOnlyList<PlannerTaskDto> TodayTasks,
    int DaysToExam, DateOnly TargetDate, string PlanTitle = "");

/// <summary>Result of ticking or unticking a task: the task plus refreshed figures for the page.</summary>
public sealed record TaskCompletionResultDto(
    PlannerTaskDto Task, string? ChapterCompleted, PlannerStatsDto Stats, IReadOnlyList<SubjectProgressDto> Subjects);
