using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Tests;

/// <summary>Records the schedule rules as they are today, so moving the generator cannot change them.</summary>
public sealed class PlannerScheduleGeneratorTests
{
    private const byte EveryDay = 127;
    private static readonly DateOnly Monday = new(2027, 1, 4);

    private static ScheduleSettings Settings(int days, int dailyMinutes, byte mask = EveryDay, int revisionEvery = 0, int mockEvery = 0, int finalDays = 0) =>
        new(Monday, Monday.AddDays(days), dailyMinutes, mask, revisionEvery, mockEvery, finalDays, MaxScale: 1);

    private static ScheduleChapter Chapter(int id, string subject, int minutes) => new(id, subject, $"Chapter {id}", minutes, id);

    [Fact]
    public void One_learning_day_has_two_study_sessions_and_practice()
    {
        var result = PlannerScheduleGenerator.Generate(Settings(days: 1, dailyMinutes: 120), [Chapter(1, PlannerSubjects.Physics, 100)]);

        Assert.Equal(
            new[] { "Study: Chapter 1 (Part 1/2)", "Study: Chapter 1 (Part 2/2)", "Practice MCQs: Chapter 1" },
            result.Tasks.Select(t => t.Title).ToArray());
        Assert.Equal(new[] { 50, 45, 25 }, result.Tasks.Select(t => t.DurationMinutes).ToArray());
        Assert.Equal(95, result.ChapterMinutes[1]);
        Assert.Null(result.Warning);
    }

    [Fact]
    public void Every_nth_study_day_is_a_mock_test_with_review()
    {
        var result = PlannerScheduleGenerator.Generate(
            Settings(days: 2, dailyMinutes: 240, mockEvery: 2), [Chapter(1, PlannerSubjects.Biology, 600)]);

        var second = result.Tasks.Where(t => t.TaskDate == Monday.AddDays(1)).OrderBy(t => t.SortOrder).ToList();
        Assert.Equal(new[] { PlannerTaskTypes.MockTest, PlannerTaskTypes.Revision }, second.Select(t => t.TaskType).ToArray());
        Assert.Equal(new[] { 180, 60 }, second.Select(t => t.DurationMinutes).ToArray());
    }

    [Fact]
    public void Too_little_time_is_reported()
    {
        var result = PlannerScheduleGenerator.Generate(
            Settings(days: 1, dailyMinutes: 30),
            [Chapter(1, PlannerSubjects.Physics, 600), Chapter(2, PlannerSubjects.Biology, 600)]);

        Assert.Equal(1, result.UnscheduledChapters);
        Assert.StartsWith("2 chapter(s)", result.Warning);
    }

    [Fact]
    public void No_study_days_is_rejected() =>
        Assert.Throws<PlannerValidationException>(() =>
            PlannerScheduleGenerator.Generate(Settings(days: 7, dailyMinutes: 120, mask: 0), [Chapter(1, PlannerSubjects.Physics, 100)]));

    [Fact]
    public void Tasks_stay_on_chosen_days_before_the_exam_and_are_repeatable()
    {
        var mask = StudyPlan.MaskFrom([1, 3, 5]);
        var settings = Settings(days: 60, dailyMinutes: 300, mask, revisionEvery: 4, mockEvery: 7, finalDays: 10);
        ScheduleChapter[] chapters =
        [
            Chapter(1, PlannerSubjects.Physics, 900), Chapter(2, PlannerSubjects.Chemistry, 700), Chapter(3, PlannerSubjects.Biology, 1200)
        ];

        var first = PlannerScheduleGenerator.Generate(settings, chapters);
        var second = PlannerScheduleGenerator.Generate(settings, chapters);

        Assert.NotEmpty(first.Tasks);
        Assert.All(first.Tasks, t =>
        {
            Assert.InRange(t.TaskDate, settings.From, settings.TargetDate.AddDays(-1));
            Assert.True(StudyPlan.IsStudyDay(mask, t.TaskDate));
        });
        Assert.Equal(
            first.Tasks.Select(t => (t.TaskDate, t.Title, t.DurationMinutes)),
            second.Tasks.Select(t => (t.TaskDate, t.Title, t.DurationMinutes)));
    }
}
