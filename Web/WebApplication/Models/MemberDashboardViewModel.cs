namespace iTutor.Web.Models;

/// <summary>The member dashboard: learning progress plus the Study Planner summary.</summary>
public sealed class MemberDashboardViewModel
{
    public string UserName { get; set; } = string.Empty;

    /// <summary>Learning progress for the signed-in student (from IStudentProgressService).</summary>
    public StudentProgress Progress { get; set; } = StudentProgress.Empty;

    /// <summary>Planner figures (from IPlannerService). Null until the member creates a study plan.</summary>
    public PlannerDashboardSummary? Planner { get; set; }

    /// <summary>Physics, Chemistry and Biology percentages: from the study plan when there is one, otherwise from Progress.</summary>
    public IReadOnlyList<(string Subject, int Percent, string Detail)> SubjectProgress
    {
        get
        {
            var list = new List<(string Subject, int Percent, string Detail)>();
            if (Planner is { } planner)
            {
                foreach (var s in planner.Subjects)
                    list.Add((s.Subject, s.Percent, $"{s.CompletedChapters}/{s.TotalChapters} chapters"));
            }
            else
            {
                list.Add((PlannerSubjects.Physics, Progress.PhysicsPercent, "Course progress"));
                list.Add((PlannerSubjects.Chemistry, Progress.ChemistryPercent, "Course progress"));
                list.Add((PlannerSubjects.Biology, Progress.BiologyPercent, "Course progress"));
            }
            return list;
        }
    }

    /// <summary>Overall preparation: the study plan's figure, otherwise the average of the three subjects.</summary>
    public int PreparationPercent =>
        Planner?.Stats.PreparationPercent
        ?? (int)Math.Round((Progress.PhysicsPercent + Progress.ChemistryPercent + Progress.BiologyPercent) / 3.0);

    /// <summary>Study streak: the planner's streak, or the existing learning streak, whichever is larger.</summary>
    public int StreakDays => Math.Max(Planner?.Stats.CurrentStreak ?? 0, Progress.StreakDays);
}
