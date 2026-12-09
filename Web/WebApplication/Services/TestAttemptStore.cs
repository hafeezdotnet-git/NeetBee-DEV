using System.Data;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>
/// Test history (dbo.TestAttempts and dbo.TestAttemptAnswers, script 040). Every read is limited to the
/// signed-in member's own attempts.
/// </summary>
public sealed class TestAttemptStore(IConfiguration configuration)
{
    private string ConnectionString => configuration.GetConnectionString("NeetBee")
        ?? throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured.");

    /// <summary>Saves a marked attempt with its answers. Returns the new attempt id.</summary>
    public async Task<int> SaveAsync(int userId, string testType, string scope, int durationSeconds,
        IReadOnlyList<TestAttemptAnswer> answers, CancellationToken ct)
    {
        var attempted = answers.Count(a => a.ChosenIndex is not null);
        var correct = answers.Count(a => a.IsCorrect);
        var wrong = attempted - correct;
        var score = correct * NeetPattern.CorrectMarks + wrong * NeetPattern.WrongMarks;

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            int attemptId;
            await using (var insert = new SqlCommand("""
                INSERT INTO dbo.TestAttempts (UserId, TestType, Scope, TotalQuestions, Attempted, Correct, Wrong, Score, MaxScore, DurationSeconds)
                OUTPUT INSERTED.Id
                VALUES (@UserId, @Type, @Scope, @Total, @Attempted, @Correct, @Wrong, @Score, @Max, @Duration);
                """, connection, tx))
            {
                insert.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
                insert.Parameters.Add("@Type", SqlDbType.VarChar, 20).Value = testType;
                insert.Parameters.Add("@Scope", SqlDbType.NVarChar, 60).Value = scope;
                insert.Parameters.Add("@Total", SqlDbType.SmallInt).Value = (short)answers.Count;
                insert.Parameters.Add("@Attempted", SqlDbType.SmallInt).Value = (short)attempted;
                insert.Parameters.Add("@Correct", SqlDbType.SmallInt).Value = (short)correct;
                insert.Parameters.Add("@Wrong", SqlDbType.SmallInt).Value = (short)wrong;
                insert.Parameters.Add("@Score", SqlDbType.Int).Value = score;
                insert.Parameters.Add("@Max", SqlDbType.Int).Value = answers.Count * NeetPattern.CorrectMarks;
                insert.Parameters.Add("@Duration", SqlDbType.Int).Value = durationSeconds;
                attemptId = (int)(await insert.ExecuteScalarAsync(ct))!;
            }

            await using (var row = new SqlCommand("""
                INSERT INTO dbo.TestAttemptAnswers (TestAttemptId, QuestionNumber, QuestionId, Subject, ChosenIndex, CorrectIndex, IsCorrect)
                VALUES (@AttemptId, @Number, @QuestionId, @Subject, @Chosen, @CorrectIndex, @IsCorrect);
                """, connection, tx))
            {
                row.Parameters.Add("@AttemptId", SqlDbType.Int).Value = attemptId;
                var number = row.Parameters.Add("@Number", SqlDbType.SmallInt);
                var questionId = row.Parameters.Add("@QuestionId", SqlDbType.Int);
                var subject = row.Parameters.Add("@Subject", SqlDbType.NVarChar, 20);
                var chosen = row.Parameters.Add("@Chosen", SqlDbType.TinyInt);
                var correctIndex = row.Parameters.Add("@CorrectIndex", SqlDbType.TinyInt);
                var isCorrect = row.Parameters.Add("@IsCorrect", SqlDbType.Bit);
                foreach (var answer in answers)
                {
                    number.Value = (short)answer.QuestionNumber;
                    questionId.Value = answer.QuestionId;
                    subject.Value = answer.Subject;
                    chosen.Value = answer.ChosenIndex is { } c ? (object)(byte)c : DBNull.Value;
                    correctIndex.Value = (byte)answer.CorrectIndex;
                    isCorrect.Value = answer.IsCorrect;
                    await row.ExecuteNonQueryAsync(ct);
                }
            }

            await tx.CommitAsync(ct);
            return attemptId;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>The member's latest attempts of one test type, newest first, with marks by subject.</summary>
    public async Task<IReadOnlyList<TestAttemptSummary>> GetHistoryAsync(int userId, string testType, int take, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            SELECT TOP (@Take) Id, TestType, Scope, TotalQuestions, Attempted, Correct, Wrong, Score, MaxScore, DurationSeconds, SubmittedAt
            FROM dbo.TestAttempts
            WHERE UserId = @UserId AND TestType = @Type
            ORDER BY SubmittedAt DESC, Id DESC;

            SELECT a.TestAttemptId, a.Subject, COUNT(*),
                   COUNT(a.ChosenIndex),
                   COUNT(CASE WHEN a.IsCorrect = 1 THEN 1 END),
                   COUNT(CASE WHEN a.ChosenIndex IS NOT NULL AND a.IsCorrect = 0 THEN 1 END)
            FROM dbo.TestAttemptAnswers a
            WHERE a.TestAttemptId IN (
                SELECT TOP (@Take) Id FROM dbo.TestAttempts
                WHERE UserId = @UserId AND TestType = @Type
                ORDER BY SubmittedAt DESC, Id DESC)
            GROUP BY a.TestAttemptId, a.Subject;
            """, connection);
        command.Parameters.Add("@Take", SqlDbType.Int).Value = take;
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;
        command.Parameters.Add("@Type", SqlDbType.VarChar, 20).Value = testType;

        var rows = new List<(int Id, Func<IReadOnlyList<TestSubjectResult>, TestAttemptSummary> Build)>();
        var subjects = new Dictionary<int, List<TestSubjectResult>>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var summary = ReadSummary(reader);
            rows.Add((summary.Id, list => summary with { Subjects = list }));
        }
        await reader.NextResultAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var id = reader.GetInt32(0);
            if (!subjects.TryGetValue(id, out var list)) subjects[id] = list = [];
            list.Add(new TestSubjectResult(reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetInt32(4), reader.GetInt32(5)));
        }

        return rows.Select(r => r.Build(OrderSubjects(subjects.GetValueOrDefault(r.Id) ?? []))).ToList();
    }

    /// <summary>One attempt of the member with every answer, or null when it is not the member's.</summary>
    public async Task<(TestAttemptSummary Attempt, IReadOnlyList<TestAttemptAnswer> Answers)?> GetAttemptAsync(int userId, int attemptId, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand("""
            SELECT Id, TestType, Scope, TotalQuestions, Attempted, Correct, Wrong, Score, MaxScore, DurationSeconds, SubmittedAt
            FROM dbo.TestAttempts WHERE Id = @Id AND UserId = @UserId;

            SELECT a.QuestionNumber, a.QuestionId, a.Subject, a.ChosenIndex, a.CorrectIndex, a.IsCorrect
            FROM dbo.TestAttemptAnswers a
            JOIN dbo.TestAttempts t ON t.Id = a.TestAttemptId
            WHERE a.TestAttemptId = @Id AND t.UserId = @UserId
            ORDER BY a.QuestionNumber;
            """, connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = attemptId;
        command.Parameters.Add("@UserId", SqlDbType.Int).Value = userId;

        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var summary = ReadSummary(reader);

        await reader.NextResultAsync(ct);
        var answers = new List<TestAttemptAnswer>();
        while (await reader.ReadAsync(ct))
        {
            answers.Add(new TestAttemptAnswer(reader.GetInt16(0), reader.GetInt32(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : (int?)reader.GetByte(3), reader.GetByte(4), reader.GetBoolean(5)));
        }

        var subjects = answers.GroupBy(a => a.Subject)
            .Select(g => new TestSubjectResult(g.Key, g.Count(), g.Count(a => a.ChosenIndex is not null),
                g.Count(a => a.IsCorrect), g.Count(a => a.ChosenIndex is not null && !a.IsCorrect)))
            .ToList();
        return (summary with { Subjects = OrderSubjects(subjects) }, answers);
    }

    private static TestAttemptSummary ReadSummary(SqlDataReader reader) => new(
        reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetInt16(3), reader.GetInt16(4),
        reader.GetInt16(5), reader.GetInt16(6), reader.GetInt32(7), reader.GetInt32(8), reader.GetInt32(9),
        DateTime.SpecifyKind(reader.GetDateTime(10), DateTimeKind.Utc), []);

    /// <summary>Physics, Chemistry, Biology first (paper order), then anything else.</summary>
    private static IReadOnlyList<TestSubjectResult> OrderSubjects(IEnumerable<TestSubjectResult> subjects)
    {
        static int Rank(string s) => s switch { "Physics" => 0, "Chemistry" => 1, "Biology" => 2, _ => 3 };
        return subjects.OrderBy(s => Rank(s.Subject)).ThenBy(s => s.Subject).ToList();
    }
}
