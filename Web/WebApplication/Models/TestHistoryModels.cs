using System.ComponentModel.DataAnnotations;

namespace iTutor.Web.Models;

/// <summary>Test kinds stored in dbo.TestAttempts.TestType.</summary>
public static class TestTypes
{
    public const string Performance = "Performance";
    public const string Mock = "Mock";

    public static string? Normalize(string? value) =>
        string.Equals(value, Performance, StringComparison.OrdinalIgnoreCase) ? Performance
        : string.Equals(value, Mock, StringComparison.OrdinalIgnoreCase) ? Mock
        : null;
}

/// <summary>One answer sent by the test page: the question and the option chosen (null when not attempted).</summary>
public sealed class TestAnswerRequest
{
    [Range(1, int.MaxValue)]
    public int QuestionId { get; set; }

    [Range(0, 9)]
    public int? ChosenIndex { get; set; }
}

/// <summary>POST Study/SaveTestAttempt: sent by mock-test.js when a test is submitted. Marks are worked out on the server.</summary>
public sealed class SaveTestAttemptRequest
{
    [Required]
    public string TestType { get; set; } = TestTypes.Performance;

    [Required, StringLength(60)]
    public string Scope { get; set; } = string.Empty;

    [Range(0, 6 * 60 * 60)]
    public int DurationSeconds { get; set; }

    [Required, MinLength(1), MaxLength(200)]
    public List<TestAnswerRequest> Answers { get; set; } = [];
}

/// <summary>One answer, marked, ready to be stored.</summary>
public sealed record TestAttemptAnswer(int QuestionNumber, int QuestionId, string Subject, int? ChosenIndex, int CorrectIndex, bool IsCorrect);

/// <summary>Marks for one subject in an attempt.</summary>
public sealed record TestSubjectResult(string Subject, int Questions, int Attempted, int Correct, int Wrong)
{
    public int Marks => Correct * NeetPattern.CorrectMarks + Wrong * NeetPattern.WrongMarks;
    public int MaxMarks => Questions * NeetPattern.CorrectMarks;
}

/// <summary>One row of the test history.</summary>
public sealed record TestAttemptSummary(
    int Id, string TestType, string Scope, int TotalQuestions, int Attempted, int Correct, int Wrong,
    int Score, int MaxScore, int DurationSeconds, DateTime SubmittedAtUtc, IReadOnlyList<TestSubjectResult> Subjects)
{
    public int NotAttempted => TotalQuestions - Attempted;
    public double AccuracyPercent => Attempted == 0 ? 0 : Math.Round(100.0 * Correct / Attempted, 1);
    public double ScorePercent => MaxScore == 0 ? 0 : Math.Round(100.0 * Score / MaxScore, 1);

    public TestSubjectResult? Subject(string name) =>
        Subjects.FirstOrDefault(s => string.Equals(s.Subject, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>History shown on the Performance Test page, with simple totals.</summary>
public sealed record TestHistory(IReadOnlyList<TestAttemptSummary> Attempts, string? LoadError = null)
{
    public static TestHistory Empty { get; } = new([]);

    public int Count => Attempts.Count;
    public TestAttemptSummary? Best => Attempts.OrderByDescending(a => a.ScorePercent).ThenByDescending(a => a.SubmittedAtUtc).FirstOrDefault();
    public TestAttemptSummary? Latest => Attempts.OrderByDescending(a => a.SubmittedAtUtc).FirstOrDefault();
    public double AverageAccuracy => Attempts.Count == 0 ? 0 : Math.Round(Attempts.Average(a => a.AccuracyPercent), 1);
}

/// <summary>One question in the attempt review page.</summary>
public sealed record TestAttemptReviewItem(TestAttemptAnswer Answer, VoiceQuestion? Question);

/// <summary>The attempt review page.</summary>
public sealed record TestAttemptDetail(TestAttemptSummary Attempt, IReadOnlyList<TestAttemptReviewItem> Items, string? Notice = null);
