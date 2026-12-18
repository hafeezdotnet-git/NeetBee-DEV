using Microsoft.Extensions.Caching.Memory;
using iTutor.Common.Caching;
using iTutor.Common.Questions;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>
/// Keeps every question in memory, so the Question Bank and mock tests read from memory instead of calling the
/// tutorial service on each click. The questions come from the shared question bank in Redis (loaded from SQL Server
/// when the app starts, see <see cref="QuestionCatalogProvider"/>), so they are ready before anyone signs in.
/// If that is unavailable, the tutorial service is asked instead, with the signed-in user's access token.
/// </summary>
public sealed class QuestionCache(
    IMemoryCache cache,
    IServiceScopeFactory scopes,
    QuestionCatalogProvider catalogProvider,
    ILogger<QuestionCache> logger) : ICacheWarmer
{
    private const string Key = "questions:catalog";
    private const int CatalogPageSize = 500;
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);
    private readonly SemaphoreSlim gate = new(1, 1);

    public sealed record Catalog(IReadOnlyList<string> Subjects, IReadOnlyList<int> Years, IReadOnlyList<VoiceQuestion> Questions);

    /// <summary>Start-up load (runs after the shared question bank has been loaded into Redis).</summary>
    public string Name => "Question bank (web pages)";

    public async Task WarmAsync(CancellationToken cancellationToken)
    {
        cache.Remove(Key);
        var catalog = await GetCatalogAsync(string.Empty, cancellationToken);
        logger.LogInformation("Web question cache ready: {Count} questions", catalog.Questions.Count);
    }

    /// <summary>Starts the load on a background thread and returns at once. Does nothing when the copy is already in memory.</summary>
    public void WarmInBackground(string accessToken)
    {
        if (cache.TryGetValue(Key, out _)) return;

        _ = Task.Run(async () =>
        {
            try
            {
                await GetCatalogAsync(accessToken, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Question cache warm-up failed. The next page load will try again.");
            }
        });
    }

    /// <summary>The whole catalog. Loads it when it is not in memory yet; a load already running is waited for.</summary>
    public async Task<Catalog> GetCatalogAsync(string accessToken, CancellationToken ct)
    {
        if (cache.TryGetValue(Key, out Catalog? hit) && hit is not null) return hit;

        await gate.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(Key, out hit) && hit is not null) return hit;

            var loaded = await LoadAsync(accessToken, ct);
            cache.Set(Key, loaded, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = Lifetime });
            return loaded;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>One page of matching questions, answered from memory. The page number is clamped to the list.</summary>
    public static (IReadOnlyList<VoiceQuestion> Items, int Total, int ShownPage) Page(Catalog catalog, VoiceQaFilter filter, int page)
    {
        var matches = Filter(catalog, filter);
        var totalPages = Math.Max(1, (int)Math.Ceiling(matches.Count / (double)filter.Size));
        var shown = Math.Clamp(page, 1, totalPages);
        var items = matches.Skip((shown - 1) * filter.Size).Take(filter.Size).ToList();
        return (items, matches.Count, shown);
    }

    /// <summary>Every question that matches the subject and year filter (null means all).</summary>
    public static IReadOnlyList<VoiceQuestion> Filter(Catalog catalog, VoiceQaFilter filter) =>
        catalog.Questions
            .Where(q => filter.Subject is null || string.Equals(q.Subject, filter.Subject, StringComparison.OrdinalIgnoreCase))
            .Where(q => filter.Year is null || q.Year == filter.Year.Value)
            .ToList();

    private async Task<Catalog> LoadAsync(string accessToken, CancellationToken ct)
    {
        try
        {
            var shared = await catalogProvider.GetAsync(ct);
            return FromShared(shared);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !string.IsNullOrEmpty(accessToken))
        {
            logger.LogWarning(ex, "Shared question bank unavailable; loading questions from the tutorial service instead.");
            return await LoadFromTutorialServiceAsync(accessToken, ct);
        }
    }

    /// <summary>
    /// Same shape as the tutorial service returns: subjects in filter order, and within each subject the questions in
    /// page order, numbered from 1.
    /// </summary>
    private static Catalog FromShared(QuestionCatalog shared)
    {
        var all = new List<VoiceQuestion>(shared.Questions.Count);
        foreach (var subject in QuestionCatalog.Subjects)
        {
            var number = 0;
            foreach (var q in shared.Filter(subject, null))
            {
                all.Add(new VoiceQuestion(q.Id, ++number, q.Subject, q.ExamYear, q.Topic, q.Text, q.Options, q.CorrectIndex, q.Explanation));
            }
        }
        return new Catalog(QuestionCatalog.Subjects, shared.Years, all);
    }

    private async Task<Catalog> LoadFromTutorialServiceAsync(string accessToken, CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        using var scope = scopes.CreateScope();
        var tutorial = scope.ServiceProvider.GetRequiredService<ITutorialClient>();

        var meta = await tutorial.GetMetaAsync(accessToken, ct);
        var years = await tutorial.GetYearsAsync(accessToken, ct);

        var all = new List<VoiceQuestion>();
        var seen = new HashSet<int>();
        foreach (var subject in meta.Subjects)
        {
            // Fetched in pages. One request for a whole subject took longer than the 20 second client timeout.
            var filter = new VoiceQaFilter(subject, null, false);
            var fetched = 0;
            for (var page = 1; ; page++)
            {
                var result = await tutorial.GetQuestionsAsync(accessToken, filter, page, CatalogPageSize, ct);
                foreach (var question in result.Questions)
                {
                    if (seen.Add(question.Id)) all.Add(question);
                }

                fetched += result.Questions.Count;
                if (result.Questions.Count == 0 || fetched >= result.Total) break;
            }
        }

        logger.LogInformation("Question cache loaded {Count} questions from the tutorial service in {Ms} ms", all.Count, (DateTime.UtcNow - started).TotalMilliseconds);
        return new Catalog(meta.Subjects, years, all);
    }
}
