using System.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using iTutor.Common.Questions;

namespace iTutor.Common.Caching;

/// <summary>Something loaded into the cache when the application starts (questions, settings tables).</summary>
public interface ICacheWarmer
{
    /// <summary>Shown in the log, e.g. "Question bank".</summary>
    string Name { get; }

    Task WarmAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Runs every <see cref="ICacheWarmer"/> once when the application starts. It runs in the background, so the site
/// starts serving straight away; a request that arrives before a load finishes waits for that same load.
/// A failed load is retried three times (10 s, 30 s, 60 s), then left to load on first use.
/// </summary>
public sealed class CacheWarmupService(IServiceScopeFactory scopes, ILogger<CacheWarmupService> logger) : BackgroundService
{
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();   // let the host finish starting first
        using var scope = scopes.CreateScope();
        var warmers = scope.ServiceProvider.GetServices<ICacheWarmer>().ToList();
        logger.LogInformation("Cache warm-up started: {Warmers}", string.Join(", ", warmers.Select(w => w.Name)));

        var total = Stopwatch.StartNew();
        foreach (var warmer in warmers)
        {
            for (var attempt = 0; ; attempt++)
            {
                var watch = Stopwatch.StartNew();
                try
                {
                    await warmer.WarmAsync(stoppingToken);
                    logger.LogInformation("Cache warm-up: {Name} loaded in {Ms} ms", warmer.Name, watch.ElapsedMilliseconds);
                    break;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex) when (attempt < RetryDelays.Length)
                {
                    logger.LogWarning(ex, "Cache warm-up: {Name} failed (attempt {Attempt}); retrying in {Delay} s",
                        warmer.Name, attempt + 1, RetryDelays[attempt].TotalSeconds);
                    try { await Task.Delay(RetryDelays[attempt], stoppingToken); }
                    catch (OperationCanceledException) { return; }
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Cache warm-up: {Name} could not be loaded; it will load on first use instead.", warmer.Name);
                    break;
                }
            }
        }

        logger.LogInformation("Cache warm-up finished in {Ms} ms", total.ElapsedMilliseconds);
    }
}

public static class CachingServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="INeetBeeCache"/> (Redis from the "Redis" configuration section, with memory fallback)
    /// and the start-up warm-up service. Safe to call more than once.
    /// </summary>
    public static IServiceCollection AddNeetBeeCache(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMemoryCache();
        services.Configure<NeetBeeCacheOptions>(configuration.GetSection(NeetBeeCacheOptions.SectionName));
        services.TryAddSingleton<INeetBeeCache, NeetBeeCache>();
        if (!services.Any(d => d.ImplementationType == typeof(CacheWarmupService)))
            services.AddHostedService<CacheWarmupService>();
        return services;
    }

    /// <summary>Loads <typeparamref name="TWarmer"/> into the cache when the application starts.</summary>
    public static IServiceCollection AddCacheWarmer<TWarmer>(this IServiceCollection services) where TWarmer : class, ICacheWarmer
    {
        services.AddScoped<ICacheWarmer, TWarmer>();
        return services;
    }

    /// <summary>
    /// The shared question bank (every active question with its answer and explanation, from dbo.Questions),
    /// cached in Redis and loaded when the application starts.
    /// </summary>
    public static IServiceCollection AddQuestionCatalog(this IServiceCollection services)
    {
        services.TryAddSingleton<QuestionCatalogProvider>();
        services.AddCacheWarmer<QuestionCatalogWarmer>();
        return services;
    }
}
