using System.ComponentModel.DataAnnotations;

namespace iTutor.Web.Models;

/// <summary>The choices and limits on the Feedback page.</summary>
public static class FeedbackOptions
{
    public const int MaxCommentLength = 1000;

    public static readonly string[] Categories =
        ["General", "Courses & Notes", "Practice Tests", "Question Bank", "Audio & Voice", "Planner", "Website & App"];

    /// <summary>What 1 to 5 stars mean, in order.</summary>
    public static readonly string[] RatingLabels = ["Poor", "Fair", "Good", "Very good", "Excellent"];
}

/// <summary>The form a member fills in on the Feedback page.</summary>
public sealed class FeedbackForm
{
    [Range(1, 5, ErrorMessage = "Choose a rating from 1 to 5 stars.")]
    public int Rating { get; set; }

    [Required(ErrorMessage = "Choose what your feedback is about.")]
    public string Category { get; set; } = FeedbackOptions.Categories[0];

    public string? Comment { get; set; }
}

/// <summary>One feedback entry on the admin page.</summary>
public sealed record FeedbackRow(int Id, string UserName, string Email, int Rating, string Category, string? Comment, DateTime CreatedUtc);

/// <summary>The User Feedback page: one page of entries, the filters, and the totals for all feedback.</summary>
public sealed class FeedbackListView
{
    public IReadOnlyList<FeedbackRow> Items { get; init; } = [];

    /// <summary>All feedback per star: index 0 is 1 star, index 4 is 5 stars. Filters do not change it.</summary>
    public IReadOnlyList<int> StarCounts { get; init; } = [0, 0, 0, 0, 0];

    public int FilteredCount { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string Query { get; init; } = string.Empty;
    public int? Rating { get; init; }
    public string? Error { get; init; }

    public int Total => StarCounts.Sum();
    public double Average => Total == 0 ? 0 : StarCounts.Select((count, i) => count * (i + 1)).Sum() / (double)Total;
    public int PageCount => Math.Max(1, (int)Math.Ceiling(FilteredCount / (double)PageSize));
    public bool HasFilter => Query.Length > 0 || Rating is not null;
}
