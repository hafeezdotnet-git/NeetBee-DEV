using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>A chapter to schedule: its dbo.StudyPlanSubjects.Id and the study minutes still to place.</summary>
public sealed record ScheduleChapter(int PlanSubjectId, string Subject, string Name, int Minutes, int SortOrder);

/// <summary>Inputs for one schedule build.</summary>
/// <param name="From">First day to schedule (normally the member's today).</param>
/// <param name="TargetDate">Exam date. Nothing is scheduled on or after it.</param>
/// <param name="MaxScale">How far chapter estimates may be stretched to fill spare time (1 = never stretch).</param>
public sealed record ScheduleSettings(
    DateOnly From, DateOnly TargetDate, int DailyMinutes, byte StudyDaysMask,
    int RevisionEveryDays, int MockTestEveryDays, int FinalRevisionDays, double MaxScale);

/// <summary>The built schedule. ChapterMinutes holds the study minutes placed for each chapter.</summary>
public sealed record GeneratedSchedule(
    IReadOnlyList<StudyPlanTask> Tasks, IReadOnlyDictionary<int, int> ChapterMinutes,
    int StudyDays, int UnscheduledChapters, string? Warning);

/// <summary>
/// Builds a day-by-day NEET schedule. Pure and deterministic (no database, no clock), so it can be unit tested.
/// <list type="number">
/// <item>Study days are the days of the week the member chose, from <c>From</c> up to the day before the exam.</item>
/// <item>The last <c>FinalRevisionDays</c> days are kept for full-syllabus revision and mock tests
///       (at least 60% of the study days stay for learning).</item>
/// <item>In the learning phase every N-th study day is a mock test day, every M-th a revision day
///       (revising what was studied since the last revision), the rest are learning days.</item>
/// <item>A learning day has one or two study sessions from different subjects (the subject with the most
///       work left goes first, so the three subjects finish together) and a Question Bank practice session.</item>
/// <item>Chapter estimates are scaled to the time available. If time runs short, learning continues into the
///       final phase, and anything that still does not fit is reported in <see cref="GeneratedSchedule.Warning"/>.</item>
/// </list>
/// </summary>
public static class PlannerScheduleGenerator
{
    public const int MockTestMinutes = 180;
    private const int MinChapterMinutes = 45;
    private const int MaxTaskMinutes = 600;

    private enum DayKind { Learn, Revision, Mock }

    public static GeneratedSchedule Generate(
        ScheduleSettings settings, IReadOnlyList<ScheduleChapter> chapters, IReadOnlyList<ScheduleChapter>? revisionPool = null)
    {
        var days = new List<DateOnly>();
        for (var d = settings.From; d < settings.TargetDate; d = d.AddDays(1))
        {
            if (StudyPlan.IsStudyDay(settings.StudyDaysMask, d)) days.Add(d);
        }
        if (days.Count == 0)
            throw new PlannerValidationException("There are no study days between today and the target date. Choose more study days or a later target date.");

        var builder = new Builder(settings, chapters, revisionPool ?? chapters);
        return builder.Build(days);
    }

    private sealed class Builder
    {
        private readonly ScheduleSettings settings;
        private readonly IReadOnlyList<ScheduleChapter> pool;
        private readonly int daily;
        private readonly int practiceMinutes;
        private readonly int studyMinutes;

        private readonly List<StudyPlanTask> tasks = [];
        private readonly Dictionary<string, Queue<ScheduleChapter>> queues = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, int> remaining = new();
        private readonly Dictionary<int, int> scheduled = new();
        private readonly List<ScheduleChapter> studiedSinceRevision = [];
        private readonly Dictionary<string, int> finalPointer = new(StringComparer.OrdinalIgnoreCase);
        private readonly IReadOnlyList<ScheduleChapter> chapters;
        private int finalRotation;

        public Builder(ScheduleSettings settings, IReadOnlyList<ScheduleChapter> chapters, IReadOnlyList<ScheduleChapter> pool)
        {
            this.settings = settings;
            this.chapters = chapters;
            this.pool = pool;
            daily = Math.Clamp(settings.DailyMinutes, 30, 960);
            practiceMinutes = daily >= 60 ? Math.Max(15, Round5(daily * 0.2)) : 0;
            studyMinutes = daily - practiceMinutes;
        }

        public GeneratedSchedule Build(List<DateOnly> days)
        {
            // ---- split into learning phase and final revision phase
            var finalStart = settings.TargetDate.AddDays(-Math.Max(0, settings.FinalRevisionDays));
            var mainCount = days.Count(d => d < finalStart);
            if (chapters.Count == 0)
                mainCount = 0;
            else
                mainCount = Math.Max(mainCount, (int)Math.Ceiling(days.Count * 0.6));
            mainCount = Math.Min(mainCount, days.Count);

            var mainDays = days.Take(mainCount).ToList();
            var finalDays = days.Skip(mainCount).ToList();

            var kinds = new DayKind[mainDays.Count];
            for (var i = 0; i < kinds.Length; i++)
            {
                var n = i + 1;
                kinds[i] = settings.MockTestEveryDays > 0 && n % settings.MockTestEveryDays == 0 ? DayKind.Mock
                    : settings.RevisionEveryDays > 0 && n % settings.RevisionEveryDays == 0 ? DayKind.Revision
                    : DayKind.Learn;
            }

            // ---- size each chapter to the learning time available
            var learnDays = kinds.Count(k => k == DayKind.Learn);
            var capacity = (double)learnDays * studyMinutes;
            var total = chapters.Sum(c => (double)Math.Max(c.Minutes, 1));
            var scale = total > 0 && capacity > 0 ? Math.Min(settings.MaxScale, capacity / total) : 1.0;

            foreach (var chapter in chapters.OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
            {
                var minutes = Math.Max(MinChapterMinutes, Round5(chapter.Minutes * scale));
                remaining[chapter.PlanSubjectId] = minutes;
                scheduled[chapter.PlanSubjectId] = 0;
                if (!queues.TryGetValue(chapter.Subject, out var queue))
                {
                    queue = new Queue<ScheduleChapter>();
                    queues[chapter.Subject] = queue;
                }
                queue.Enqueue(chapter);
            }

            // ---- learning phase
            for (var i = 0; i < mainDays.Count; i++)
            {
                var day = mainDays[i];
                switch (kinds[i])
                {
                    case DayKind.Mock:
                        AddMockDay(day);
                        break;
                    case DayKind.Revision when studiedSinceRevision.Count > 0:
                        AddRevisionDay(day);
                        break;
                    default:
                        if (!AddLearningDay(day)) AddFinalRevisionDay(day);
                        break;
                }
            }

            // ---- final phase: finish any spill-over learning, then revision and mock tests
            var mockEvery = settings.MockTestEveryDays > 0 ? 3 : 0;
            var finalIndex = 0;
            foreach (var day in finalDays)
            {
                if (HasPending && AddLearningDay(day)) continue;

                finalIndex++;
                if (mockEvery > 0 && finalIndex % mockEvery == 0) AddMockDay(day);
                else AddFinalRevisionDay(day);
            }

            NamePartTasks();

            var unscheduled = remaining.Count(r => r.Value > 0 && scheduled[r.Key] == 0);
            var shortChapters = remaining.Count(r => r.Value > 0);
            string? warning = shortChapters == 0 ? null
                : $"{shortChapters} chapter(s) could not be fully scheduled before the target date. Increase daily study hours, add study days or choose fewer chapters.";

            return new GeneratedSchedule(tasks, scheduled, days.Count, unscheduled, warning);
        }

        private bool HasPending => queues.Values.Any(q => q.Count > 0);

        /// <summary>One or two study sessions and a practice session. False when no chapter is left to study.</summary>
        private bool AddLearningDay(DateOnly day)
        {
            if (!HasPending) return false;

            var sessions = studyMinutes >= 90 ? 2 : 1;
            var perSession = Math.Max(15, Round5(studyMinutes / (double)sessions));
            var usedSubjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ScheduleChapter? first = null;
            var order = 0;

            for (var s = 0; s < sessions; s++)
            {
                var subject = NextSubject(usedSubjects);
                if (subject is null) break;
                usedSubjects.Add(subject);

                var queue = queues[subject];
                var left = perSession;
                while (left >= 15 && queue.Count > 0)
                {
                    var chapter = queue.Peek();
                    var rem = remaining[chapter.PlanSubjectId];
                    var take = Math.Min(rem, left);
                    if (rem - take is > 0 and < 15) take = rem;   // avoid a tiny leftover session

                    tasks.Add(NewTask(day, chapter.Subject, $"Study: {chapter.Name}", PlannerTaskTypes.Study, take, order++, chapter.PlanSubjectId));
                    scheduled[chapter.PlanSubjectId] += take;
                    remaining[chapter.PlanSubjectId] = rem - take;
                    left -= take;
                    first ??= chapter;
                    if (!studiedSinceRevision.Any(c => c.PlanSubjectId == chapter.PlanSubjectId))
                        studiedSinceRevision.Add(chapter);
                    if (remaining[chapter.PlanSubjectId] <= 0) queue.Dequeue();
                }
            }

            if (first is null) return false;
            if (practiceMinutes > 0)
                tasks.Add(NewTask(day, first.Subject, $"Practice MCQs: {first.Name}", PlannerTaskTypes.Practice, practiceMinutes, order, first.PlanSubjectId));
            return true;
        }

        /// <summary>The subject with the most study minutes left, preferring one not studied yet today.</summary>
        private string? NextSubject(HashSet<string> used)
        {
            var candidates = queues
                .Where(q => q.Value.Count > 0)
                .Select(q => (Subject: q.Key, Minutes: q.Value.Sum(c => remaining[c.PlanSubjectId])))
                .OrderByDescending(c => c.Minutes)
                .ThenBy(c => SubjectIndex(c.Subject))
                .ToList();
            if (candidates.Count == 0) return null;
            foreach (var candidate in candidates)
            {
                if (!used.Contains(candidate.Subject)) return candidate.Subject;
            }
            return candidates[0].Subject;   // only one subject left: a second session of it
        }

        /// <summary>Revise what was studied since the last revision day, by subject, plus an audio lesson.</summary>
        private void AddRevisionDay(DateOnly day)
        {
            var audio = daily >= 120 ? 30 : 0;
            var groups = studiedSinceRevision.GroupBy(c => c.Subject, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => SubjectIndex(g.Key)).ToList();
            var each = Math.Max(15, Round5((daily - audio) / (double)groups.Count));
            var order = 0;
            foreach (var group in groups)
            {
                var list = group.ToList();
                var title = $"Revise {group.Key}: {string.Join(", ", list.Select(c => c.Name))}";
                tasks.Add(NewTask(day, group.Key, title, PlannerTaskTypes.Revision, each, order++,
                    list.Count == 1 ? list[0].PlanSubjectId : null));
            }
            if (audio > 0)
                tasks.Add(NewTask(day, groups[0].Key, $"Audio lesson: {groups[0].Key} revision", PlannerTaskTypes.Audio, audio, order, null));
            studiedSinceRevision.Clear();
        }

        /// <summary>A full NEET-pattern mock test and, when time allows, an error review.</summary>
        private void AddMockDay(DateOnly day)
        {
            var mock = Math.Min(MockTestMinutes, daily);
            tasks.Add(NewTask(day, null, "Full-length NEET mock test", PlannerTaskTypes.MockTest, mock, 0, null));
            var rest = daily - mock;
            if (rest >= 30)
                tasks.Add(NewTask(day, null, "Mock test analysis and error review", PlannerTaskTypes.Revision, Math.Min(rest, 120), 1, null));
        }

        /// <summary>Full-syllabus revision of one subject (rotating) plus previous-year questions.</summary>
        private void AddFinalRevisionDay(DateOnly day)
        {
            var subjects = PlannerSubjects.All
                .Where(s => pool.Any(c => string.Equals(c.Subject, s, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (subjects.Count == 0)
            {
                tasks.Add(NewTask(day, null, "Full syllabus revision", PlannerTaskTypes.Revision, daily, 0, null));
                return;
            }

            var subject = subjects[finalRotation++ % subjects.Count];
            var revision = Round5(daily * 0.7);
            var pyq = daily - revision;
            var list = pool.Where(c => string.Equals(c.Subject, subject, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var take = Math.Clamp((int)Math.Round(revision / 60.0), 1, 4);
            finalPointer.TryGetValue(subject, out var start);
            var picked = Enumerable.Range(0, Math.Min(take, list.Count)).Select(i => list[(start + i) % list.Count]).ToList();
            finalPointer[subject] = (start + picked.Count) % list.Count;

            tasks.Add(NewTask(day, subject, $"Final revision — {subject}: {string.Join(", ", picked.Select(c => c.Name))}",
                PlannerTaskTypes.Revision, revision, 0, picked.Count == 1 ? picked[0].PlanSubjectId : null));
            if (pyq >= 15)
                tasks.Add(NewTask(day, subject, $"Previous-year questions — {subject}", PlannerTaskTypes.Practice, pyq, 1, null));
        }

        /// <summary>Chapters split across several sessions get "(Part k/n)" titles.</summary>
        private void NamePartTasks()
        {
            var parts = tasks.Where(t => t.TaskType == PlannerTaskTypes.Study && t.StudyPlanSubjectId is not null)
                .GroupBy(t => t.StudyPlanSubjectId!.Value)
                .Where(g => g.Count() > 1);
            foreach (var group in parts)
            {
                var list = group.OrderBy(t => t.TaskDate).ThenBy(t => t.SortOrder).ToList();
                for (var i = 0; i < list.Count; i++)
                    list[i].Title = Trim($"{list[i].Title} (Part {i + 1}/{list.Count})");
            }
        }

        private static StudyPlanTask NewTask(DateOnly day, string? subject, string title, string type, int minutes, int order, int? chapterId) => new()
        {
            TaskDate = day,
            Subject = subject,
            Title = Trim(title),
            TaskType = type,
            DurationMinutes = Math.Clamp(minutes, 5, MaxTaskMinutes),
            SortOrder = order,
            StudyPlanSubjectId = chapterId,
            IsAutoGenerated = true
        };
    }

    private static int SubjectIndex(string subject)
    {
        for (var i = 0; i < PlannerSubjects.All.Count; i++)
            if (string.Equals(PlannerSubjects.All[i], subject, StringComparison.OrdinalIgnoreCase)) return i;
        return PlannerSubjects.All.Count;
    }

    private static string Trim(string value) => value.Length <= 200 ? value : value[..197] + "...";

    private static int Round5(double minutes) => Math.Max(5, (int)Math.Round(minutes / 5.0) * 5);
}
