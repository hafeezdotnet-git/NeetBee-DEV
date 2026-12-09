namespace iTutor.Web.Models;

/// <summary>The NEET exam pattern: questions per subject, marks per answer and the time allowed.</summary>
public static class NeetPattern
{
    public const int CorrectMarks = 4;
    public const int WrongMarks = -1;
    public const int DurationMinutes = 200;

    /// <summary>Subjects in the order the paper is taken, with the number of questions in each.</summary>
    public static readonly IReadOnlyList<(string Subject, int Questions)> Sections =
    [
        ("Physics", 45),
        ("Chemistry", 45),
        ("Biology", 90),
    ];

    public static int TotalQuestions => Sections.Sum(s => s.Questions);
    public static int TotalMarks => TotalQuestions * CorrectMarks;

    /// <summary>Performance test: five questions from each subject.</summary>
    public static readonly IReadOnlyList<(string Subject, int Questions)> PerformanceSections =
    [
        ("Physics", 5),
        ("Chemistry", 5),
        ("Biology", 5),
    ];

    public const int PerformanceMinutes = 15;
    public static int PerformanceTotalQuestions => PerformanceSections.Sum(s => s.Questions);
    public static int PerformanceTotalMarks => PerformanceTotalQuestions * CorrectMarks;
}

/// <summary>Setup page for a mock test: the years that can be chosen and any load problem.</summary>
public sealed record MockTestSetup(IReadOnlyList<int> Years, string? LoadError = null, TestHistory? History = null);

/// <summary>One question in a generated test. The answer is included so the results can be marked in the browser.</summary>
public sealed record MockTestQuestion(
    int Number,
    int Id,
    string Subject,
    string? Topic,
    int Year,
    string Text,
    IReadOnlyList<string> Options,
    int CorrectIndex,
    string Explanation);

/// <summary>A generated test: its questions, the years they came from and any shortfall warnings.</summary>
public sealed record MockTestRun(
    IReadOnlyList<MockTestQuestion> Questions,
    string Scope,
    IReadOnlyList<string> Warnings,
    string Title = "NEET Mock Test",
    int Minutes = NeetPattern.DurationMinutes,
    string SetupAction = "MockTests");
