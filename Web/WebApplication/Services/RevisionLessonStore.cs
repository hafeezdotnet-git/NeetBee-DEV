using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>
/// Lessons for the Revision Notes page (dbo.RevisionLessons, scripts 022, 023 and 025) and the Notes page
/// (dbo.StudyNotes, scripts 024 and 025). Both tables have the same columns.
/// </summary>
public sealed class RevisionLessonStore(IConfiguration configuration)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    /// <summary>The enabled revision lessons for one subject, year and academic year, in display order.</summary>
    public Task<IReadOnlyList<RevisionLesson>> GetRevisionAsync(string subject, int year, string academicYear, CancellationToken ct) =>
        QueryAsync("dbo.RevisionLessons", subject, year, academicYear, ct);

    /// <summary>The enabled complete notes for one subject, year and academic year, in display order.</summary>
    public Task<IReadOnlyList<RevisionLesson>> GetNotesAsync(string subject, int year, string academicYear, CancellationToken ct) =>
        QueryAsync("dbo.StudyNotes", subject, year, academicYear, ct);

    // The table name is always one of the constants above, never user input.
    private async Task<IReadOnlyList<RevisionLesson>> QueryAsync(string table, string subject, int year, string academicYear, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            $"SELECT Id, Year, Subject, Lesson, Content, UpdatedAt, AcademicYear FROM {table} WHERE IsEnabled = 1 AND Subject = @Subject AND Year = @Year AND AcademicYear = @AcademicYear ORDER BY SortOrder, Id;",
            connection);
        command.Parameters.Add("@Subject", SqlDbType.NVarChar, 40).Value = subject;
        command.Parameters.Add("@Year", SqlDbType.Int).Value = year;
        command.Parameters.Add("@AcademicYear", SqlDbType.NVarChar, 10).Value = academicYear;

        var lessons = new List<RevisionLesson>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var updated = reader.IsDBNull(5) ? (DateTime?)null : reader.GetDateTime(5);
            lessons.Add(new RevisionLesson(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), updated, reader.GetString(6)));
        }
        return lessons;
    }
}
