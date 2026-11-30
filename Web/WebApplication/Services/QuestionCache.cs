using Microsoft.Extensions.Caching.Memory;
using iTutor.Web.Models;

namespace iTutor.Web.Services;

/// <summary>
/// Keeps every question in memory, so the Question Bank and mock tests read from memory instead of calling the
/// tutorial service on each click. Sign-in starts the load on a background thread. The copy is refreshed after six hours.
/// </summary>
public sealed class QuestionCache(IMemoryCache cache, IServiceScopeFactory scopes, ILogger<QuestionCache> logger)
{
    private const string Key = "questions:catalog";
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(6);
    private readonly SemaphoreSlim gate = new(1, 1);

    public sealed record Catalog(IReadOnlyList<string> Subjects, IReadOnlyList<int> Years, IReadOnlyList<VoiceQuestion> Questions);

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
        var started = DateTime.UtcNow;
        using var scope = scopes.CreateScope();
        var tutorial = scope.ServiceProvider.GetRequiredService<TutorialClient>();

        var meta = await tutorial.GetMetaAsync(accessToken, ct);
        var years = await tutorial.GetYearsAsync(accessToken, ct);

        var all = new List<VoiceQuestion>();
        var seen = new HashSet<int>();
        foreach (var subject in meta.Subjects)
        {
            // A null page size returns every question for the subject.
            var page = await tutorial.GetQuestionsAsync(accessToken, new VoiceQaFilter(subject, null, false), 1, null, ct);
            foreach (var question in page.Questions)
            {
                if (seen.Add(question.Id)) all.Add(question);
            }
        }

        logger.LogInformation("Question cache loaded {Count} questions in {Ms} ms", all.Count, (DateTime.UtcNow - started).TotalMilliseconds);
        return new Catalog(meta.Subjects, years, all);
    }
}
