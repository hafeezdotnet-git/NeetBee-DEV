namespace iTutor.Web.Models;

/// <summary>One lesson (dbo.RevisionLessons or dbo.StudyNotes): its year, academic year and subject, name, notes and last update date.</summary>
public sealed record RevisionLesson(int Id, int Year, string Subject, string Lesson, string Content, DateTime? UpdatedAt, string AcademicYear);

/// <summary>
/// Revision Notes and Notes pages: the subject, academic year and year choices, the lessons for those choices (for the Lesson list),
/// the lessons on this page of the table, the selected lesson (null when not chosen) and the paging numbers.
/// </summary>
public sealed record RevisionNotesPage(
    IReadOnlyList<string> Subjects,
    IReadOnlyList<int> Years,
    string? Subject,
    int? Year,
    string? AcademicYear,
    RevisionLesson? Selected,
    IReadOnlyList<RevisionLesson> Lessons,
    IReadOnlyList<RevisionLesson> Rows,
    int Page,
    int PageSize,
    int TotalLessons,
    int TotalPages,
    string? LoadError = null);
