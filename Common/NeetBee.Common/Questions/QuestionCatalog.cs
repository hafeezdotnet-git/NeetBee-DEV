using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using iTutor.Common.Caching;

namespace iTutor.Common.Questions;

/// <summary>One active question from dbo.Questions, with its answer and explanation.</summary>
public sealed record CatalogQuestion(
    int Id,
    int ExamYear,
    string Subject,
    string? Lesson,
    string? Topic,
    int SourceRow,
    string Text,
    IReadOnlyList<string> Options,
    int CorrectIndex,
    string Explanation);

/// <summary>
/// The whole question bank, in the order every page uses (newest exam year first, then source row),
/// plus the exam years that can be chosen (newest first, at most ten).
/// </summary>
public sealed record QuestionCatalog(IReadOnlyList<CatalogQuestion> Questions, IReadOnlyList<int> Years, DateTime LoadedUtc)
{
    /// <summary>Subjects offered in the filters, in display order.</summary>
    public static IReadOnlyList<string> Subjects { get; } = ["Biology", "Chemistry", "Physics"];

    /// <summary>Questions matching a subject and year (null = all), keeping the catalog order.</summary>
    public IEnumerable<CatalogQuestion> Filter(string? subject, int? year) =>
        Questions
            .Where(q => subject is null || string.Equals(q.Subject, subject, StringComparison.OrdinalIgnoreCase))
            .Where(q => year is null || q.ExamYear == year.Value);
}

/// <summary>
/// Shared question bank for the web app and the TutorialService API. Loaded from SQL Server when the application
/// starts (<see cref="QuestionCatalogWarmer"/>) and kept in Redis, so every server reads the same copy.
/// Re-run a seed script, then restart the apps (or wait 12 hours) to pick up new questions.
/// </summary>
public sealed class QuestionCatalogProvider(INeetBeeCache cache, IConfiguration configuration, ILogger<QuestionCatalogProvider> logger)
{
    public const string CacheKey = "questions:catalog:v1";
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    /// <summary>The cached question bank (loaded from SQL Server when it is not cached).</summary>
    public Task<QuestionCatalog> GetAsync(CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync<QuestionCatalog>(CacheKey, LoadFromDatabaseAsync, Lifetime, cancellationToken);

    /// <summary>Reloads the question bank from SQL Server and replaces the cached copy.</summary>
    public async Task<QuestionCatalog> RefreshAsync(CancellationToken cancellationToken)
    {
        var catalog = await LoadFromDatabaseAsync(cancellationToken);
        await cache.SetAsync(CacheKey, catalog, Lifetime, cancellationToken);
        return catalog;
    }

    private async Task<QuestionCatalog> LoadFromDatabaseAsync(CancellationToken cancellationToken)
    {
        var connectionString = configuration.GetConnectionString("NeetBee");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("ConnectionStrings:NeetBee is not configured, so the question bank cannot be loaded.");

        const string sql = """
            SELECT Id, ExamYear, Subject, Lesson, Topic, SourceRow, QuestionText,
                   OptionA, OptionB, OptionC, OptionD, CorrectOption, Explanation
            FROM dbo.Questions
            WHERE IsActive = 1
            ORDER BY ExamYear DESC, SourceRow, Id;
            """;

        var questions = new List<CatalogQuestion>();
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 120 };
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetInt32(0);
            var year = (int)reader.GetInt16(1);
            var subject = reader.GetString(2);
            var lesson = reader.IsDBNull(3) ? null : reader.GetString(3);
            var topic = reader.IsDBNull(4) ? null : reader.GetString(4);
            var sourceRow = reader.GetInt32(5);
            var text = reader.GetString(6);
            string[] options = [reader.GetString(7), reader.GetString(8), reader.GetString(9), reader.GetString(10)];
            var correct = reader.GetString(11);
            var explanation = reader.IsDBNull(12) ? string.Empty : reader.GetString(12);
            questions.Add(new CatalogQuestion(id, year, subject, lesson, topic, sourceRow, text, options,
                string.IsNullOrEmpty(correct) ? 0 : char.ToUpperInvariant(correct[0]) - 'A', explanation));
        }

        var years = questions.Select(q => q.ExamYear).Distinct().OrderByDescending(y => y).Take(10).ToList();
        logger.LogInformation("Question bank loaded from SQL Server: {Count} questions, years {Years}", questions.Count, string.Join(", ", years));
        return new QuestionCatalog(questions, years, DateTime.UtcNow);
    }
}

/// <summary>Loads the question bank from SQL Server into the cache when the application starts.</summary>
public sealed class QuestionCatalogWarmer(QuestionCatalogProvider provider) : ICacheWarmer
{
    public string Name => "Question bank";

    public Task WarmAsync(CancellationToken cancellationToken) => provider.RefreshAsync(cancellationToken);
}
